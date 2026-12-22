using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AmmoGraph.Client
{
    internal sealed class OwnedProjectile : Shot
    {
        internal FlightScope Owner;
        internal int Sequence;
        internal int RootSequence;
    }

    internal readonly struct LaunchRecord
    {
        internal readonly int Id, Parent, Root;
        internal readonly bool Fragment;

        internal LaunchRecord(int id, int parent, int root, bool fragment)
        {
            Id = id;
            Parent = parent;
            Root = root;
            Fragment = fragment;
        }
    }

    internal sealed class FlightScope : IDisposable
    {
        [ThreadStatic] internal static FlightScope Current;

        internal readonly DiagnosticTarget Target;
        internal readonly GameObject Root;
        internal BallisticsCalculator Calculator;
        internal readonly PhysicsScene PhysicsScene;
        internal readonly BallisticCollider Fallback;
        internal readonly RaycastHit[] RayHits = new RaycastHit[32];
        internal readonly HashSet<BodyPartCollider> Colliders = new HashSet<BodyPartCollider>();
        internal readonly HashSet<Collider> Shapes = new HashSet<Collider>();
        PlayerBones bones;
        internal int DamageMaskRefreshes;
        internal readonly HashSet<string> ArmorIds;
        readonly Dictionary<string, ArmorComponent> armorById;
        readonly List<ArmorComponent> armorContacts = new List<ArmorComponent>();
        internal bool ObservingArmor;
        internal readonly List<ArmorPlateCollider> Plates = new List<ArmorPlateCollider>();
        internal readonly HashSet<OwnedProjectile> Active = new HashSet<OwnedProjectile>();
        readonly List<OwnedProjectile> pendingReturns = new List<OwnedProjectile>();
        readonly HashSet<TrajectoryInfo[]> activeHistories = new HashSet<TrajectoryInfo[]>();
        internal readonly ObjectPool<TrajectoryCalculator> Calculators;
        internal readonly ObjectPool<TrajectoryInfo[]> Histories;
        readonly Stack<OwnedProjectile> projectiles = new Stack<OwnedProjectile>();

        internal Item Ammo;
        internal VerifiedDamageLayout DamageLayout;
        internal bool? AppliedBlunt;
        internal int Roots, Children, FragmentedChildren, Released, HighWater, SuppressedEvents, LocalQueries;
        internal bool Spawning;
        internal int SpawnRootSequence;
        internal int SpawnParentSequence;
        internal bool SpawnIsFragment;
        internal Exception NativeFailure;
        internal readonly List<LaunchRecord> Launches = new List<LaunchRecord>();
        bool disposed;

        internal FlightScope(NativeRun target, GameObject root, PhysicsScene scene, BallisticCollider fallback)
        {
            Target = target.Target;
            Root = root;
            armorById = target.Armor.ToDictionary(component => component.Item.Id, StringComparer.Ordinal);
            ArmorIds = new HashSet<string>(armorById.Keys);
            PhysicsScene = scene;
            Fallback = fallback;
            Calculators = new ObjectPool<TrajectoryCalculator>(0, () => new TrajectoryCalculator(),
                trajectory => trajectory.ClearClass(), null);
            Histories = new ObjectPool<TrajectoryInfo[]>(0, () => new TrajectoryInfo[1300], null, null);
        }

        internal void BeginArmorObservation()
        {
            armorContacts.Clear();
            ObservingArmor = true;
        }

        internal void RecordArmorContact(ArmorComponent component)
        {
            if (ObservingArmor && armorById.TryGetValue(component.Item.Id, out var owned) &&
                ReferenceEquals(component, owned) && ReferenceEquals(component.Item.Owner, Target.LocalInventory) &&
                !armorContacts.Contains(component))
                armorContacts.Add(component);
        }

        internal void IncludeNativeStop(MongoID? id)
        {
            if (id.HasValue && armorById.TryGetValue(id.Value.ToString(), out var component))
                RecordArmorContact(component);
        }

        internal int? ArmorContactOrder(ArmorComponent piece)
        {
            int index = armorContacts.IndexOf(piece);
            return index < 0 ? (int?)null : index + 1;
        }

        internal void Enter(Action action)
        {
            if (disposed || Current != null)
                throw new InvalidOperationException("A projectile service lease cannot be nested or reused after disposal");
            Current = this;
            try { action(); }
            finally
            {
                try
                {
                    if (Active.Count == 0)
                        FlushReturns();
                }
                finally
                {
                    Spawning = false;
                    SpawnRootSequence = 0;
                    SpawnParentSequence = 0;
                    SpawnIsFragment = false;
                    Current = null;
                }
            }
        }

        internal Shot Take()
        {
            if (Active.Count + pendingReturns.Count >= 128)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory, "Exceeded the diagnostic projectile lease limit");
            if (SpawnRootSequence == 0)
                Roots++;
            else
            {
                Children++;
                if (SpawnIsFragment)
                    FragmentedChildren++;
            }
            var shot = projectiles.Count == 0 ? new OwnedProjectile() : projectiles.Pop();
            shot.Owner = this;
            shot.Sequence = Roots + Children;
            shot.RootSequence = SpawnRootSequence == 0 ? shot.Sequence : SpawnRootSequence;
            Launches.Add(new LaunchRecord(shot.Sequence, SpawnParentSequence, shot.RootSequence, SpawnIsFragment));
            Active.Add(shot);
            HighWater = Math.Max(HighWater, Active.Count + pendingReturns.Count);
            return shot;
        }

        internal void DeferReturn(OwnedProjectile shot)
        {
            if (!ReferenceEquals(shot.Owner, this) || !Active.Remove(shot))
                throw new InvalidOperationException("Projectile release does not match an active lease");
            // EFT can check descendants after releasing child entries. Retain their finished
            // state until the whole cartridge has drained, including descendants on later ticks.
            pendingReturns.Add(shot);
        }

        void FlushReturns()
        {
            foreach (var shot in pendingReturns)
            {
                if (shot.TrajectoryInfo != null)
                    Calculators.Return(shot.TrajectoryInfo);
                shot.TrajectoryInfo = null;
                shot.PrepareToPool();
                shot.Owner = null;
                projectiles.Push(shot);
                Released++;
            }
            pendingReturns.Clear();
        }

        internal TrajectoryInfo[] BorrowHistory()
        {
            var history = Histories.Withdraw();
            if (!activeHistories.Add(history))
                throw new InvalidOperationException("History already has an outstanding lease");
            return history;
        }

        internal bool ReturnHistory(TrajectoryInfo[] history)
        {
            if (!activeHistories.Remove(history))
                return false;
            Histories.Return(history);
            return true;
        }

        internal void RefreshPlateMask(bool afterDamage = false)
        {
            EArmorPlateCollider mask = SurvivingPlateMask(Target.InventoryController.Inventory.GetPutOnArmors());
            if (bones == null)
            {
                bones = Target.gameObject.AddComponent<PlayerBones>();
                bones.ArmorPlateColliders = Plates.ToArray();
                foreach (var shape in Shapes)
                    if (shape != null && NativeHitZoneCatalog.ResolveBody(shape) is BodyPartCollider owner && Colliders.Contains(owner))
                        bones.BodyPartCollidersHashSet.Add(shape);
            }
            bones.SetArmorPlateCollidersState(mask);
            if (afterDamage) DamageMaskRefreshes++;
        }

        internal static EArmorPlateCollider SurvivingPlateMask(IEnumerable<ArmorComponent> pieces)
        {
            EArmorPlateCollider mask = 0;
            foreach (var armor in pieces)
                if (armor.Repairable.Durability > Mathf.Epsilon)
                    mask |= armor.ArmorPlateCollidersMask;
            return mask;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            try
            {
                Enter(() =>
                {
                    foreach (var shot in Active.ToArray())
                        Shot.Release(shot);
                });
            }
            finally
            {
                disposed = true;
            }
            if (activeHistories.Count != 0)
                throw new InvalidOperationException("Scoped trajectory history leases remain after projectile cleanup");
        }
    }

    internal sealed class FlightHooks : IDisposable
    {
        internal const string Id = "com.acksberg.ammograph.client.phase11.flight";
        static int held;
        bool ownsLease;
        const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly MethodInfo PhysicsRaycast = Method(typeof(Physics), nameof(Physics.RaycastNonAlloc),
            typeof(Ray), typeof(RaycastHit[]), typeof(float), typeof(int));
        // HarmonyX's Mono build exposes Label through mscorlib. Inspect the count via the
        // non-generic interface so the netstandard SDK can also compile the call-site guard.
        static readonly FieldInfo InstructionLabels = typeof(CodeInstruction).GetField("labels", Methods);
        static readonly MethodInfo LogNativeException = Method(typeof(UnityEngine.Debug), nameof(UnityEngine.Debug.LogException), typeof(Exception));
        static readonly MethodInfo DefaultNative = Method(typeof(BallisticsCalculator), "get_DefaultHitBody");
        static readonly MethodInfo TakeNative = Method(typeof(Shot), "GetShotFromPool");
        static readonly MethodInfo RecalculateMethod = Method(typeof(Player), "RecalculateEquipmentParams");
        static readonly Action<Player> NativeRecalculate =
            (Action<Player>)Delegate.CreateDelegate(typeof(Action<Player>), RecalculateMethod);
        static readonly MethodInfo NativeLinecast = Method(typeof(Shot), "LinecastInBothSides", typeof(Vector3),
            typeof(Vector3), typeof(RaycastHit).MakeByRefType(), typeof(bool).MakeByRefType(),
            typeof(LayerMask), typeof(LayerMask), typeof(Func<RaycastHit, bool>));
        readonly Harmony harmony = new Harmony(Id);

        internal FlightHooks()
        {
            EffectiveNativeLayout.RequireCompatible();
            if (Interlocked.CompareExchange(ref held, 1, 0) != 0)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                    "Another execution owns the native flight hooks");
            ownsLease = true;
            try
            {
                Setup(Method(typeof(BallisticsCalculator), "Create", typeof(GameObject), typeof(int), typeof(ShotDelegate), typeof(bool)),
                    transpiler: nameof(UseDefaultAtCreation));
                Setup(Method(typeof(BallisticsCalculator), "CreateShot", typeof(Ammo), typeof(Vector3), typeof(Vector3), typeof(int),
                    typeof(string), typeof(Item), typeof(float), typeof(int)), transpiler: nameof(UseDefaultAtShot));
                Setup(typeof(Shot).GetMethods(Methods).Single(method => method.Name == "Create"),
                    nameof(BeginSpawn), nameof(UseOwnedShot), nameof(EndSpawn));
                Setup(Method(typeof(Shot), nameof(Shot.FormTrajectory), typeof(Vector3), typeof(Vector3),
                    typeof(float), typeof(float), typeof(float), typeof(TrajectoryCalculator).MakeByRefType()),
                    transpiler: nameof(UseTrajectoryPool));
                Setup(Method(typeof(TrajectoryCalculatorHistory), "get_Withdraw"), prefix: nameof(TakeHistory));
                Setup(Method(typeof(TrajectoryCalculatorHistory), "Return", typeof(TrajectoryInfo[])), prefix: nameof(ReturnHistory));
                Setup(Method(typeof(Shot), nameof(Shot.Release), typeof(Shot)), prefix: nameof(Release));
                Setup(Method(typeof(Shot), "CheckCollision", typeof(Vector3), typeof(Vector3), typeof(LayerMask),
                    typeof(LayerMask), typeof(Func<RaycastHit, bool>)), transpiler: nameof(UseOwnedHitBuffer));
                Setup(Method(typeof(BallisticsCalculator), "UpdateShots", typeof(float)), transpiler: nameof(ObserveNativeFailure));
                Setup(Method(typeof(Shot), "CheckCollisionForSpirit", typeof(Vector3), typeof(Vector3)), prefix: nameof(SkipSpiritLookup));
                Setup(Method(typeof(PhysicsExtensions), "Linecast", typeof(Vector3), typeof(Vector3), typeof(RaycastHit).MakeByRefType(),
                    typeof(LayerMask), typeof(bool), typeof(RaycastHit[]), typeof(Func<RaycastHit, bool>)),
                    transpiler: nameof(UseScopedRaycast));
                Setup(Method(typeof(Player), "ProceedArmorDamaged", typeof(List<ArmorComponent>)),
                    transpiler: nameof(UseOwnedPlateRefresh));
                Setup(Method(typeof(ArmorComponent), "ApplyDurabilityDamage", typeof(float), typeof(List<ArmorComponent>)),
                    transpiler: nameof(UseScopedDurabilityEvent), allowPostfixes: true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void Setup(MethodInfo original, string prefix = null, string transpiler = null, string finalizer = null,
            bool allowPostfixes = false)
        {
            RequireCompatiblePatches(original, allowPostfixes);
            harmony.Patch(original,
                prefix == null ? null : new HarmonyMethod(Method(typeof(FlightHooks), prefix)),
                transpiler: transpiler == null ? null : new HarmonyMethod(Method(typeof(FlightHooks), transpiler)),
                finalizer: finalizer == null ? null : new HarmonyMethod(Method(typeof(FlightHooks), finalizer)));
        }

        static void RequireCompatiblePatches(MethodInfo original, bool allowPostfixes)
        {
            var patches = Harmony.GetPatchInfo(original);
            if (patches == null) return;
            // ApplyDurabilityDamage is a void method. Its native multicast call is
            // redirected inside the body, while external postfixes can observe its
            // completed calculation. Other resource hooks have separate contracts.
            bool conflict = allowPostfixes
                ? patches.Prefixes.Concat(patches.Transpilers).Concat(patches.Finalizers).Concat(patches.ILManipulators)
                    .Any(patch => patch.owner != Id)
                : patches.Owners.Any(owner => owner != Id);
            if (conflict)
                throw EffectiveNativeLayout.Unsupported(original,
                    "Installed patches conflict with a required private flight resource hook");
        }

        static MethodInfo Method(Type type, string name, params Type[] parameters)
        {
            if (type == typeof(FlightHooks))
                return type.GetMethod(name, Methods) ?? throw new MissingMethodException(type.FullName, name);
            return type.GetMethod(name, Methods, null, parameters, null) ?? throw new MissingMethodException(type.FullName, name);
        }

        static IEnumerable<CodeInstruction> UseDefaultAtCreation(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceDefault(instructions, nameof(DefaultForRoot));
        }

        static IEnumerable<CodeInstruction> UseDefaultAtShot(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceDefault(instructions, nameof(DefaultForCalculator));
        }

        static IEnumerable<CodeInstruction> ReplaceDefault(IEnumerable<CodeInstruction> instructions, string replacement)
        {
            var body = instructions.ToList();
            int index = body.FindIndex(instruction => Equals(instruction.operand, DefaultNative));
            if (index < 0 || body.Count(instruction => Equals(instruction.operand, DefaultNative)) != 1)
                throw new InvalidOperationException("Unexpected fallback-collider call site");
            body[index].opcode = OpCodes.Ldarg_0;
            body[index].operand = null;
            body.Insert(index + 1, new CodeInstruction(OpCodes.Call, Method(typeof(FlightHooks), replacement)));
            return body;
        }

        static BallisticCollider DefaultForRoot(GameObject root)
        {
            var scope = FlightScope.Current;
            return scope != null && ReferenceEquals(root, scope.Root) ? scope.Fallback : BallisticsCalculator.DefaultHitBody;
        }

        static BallisticCollider DefaultForCalculator(BallisticsCalculator calculator)
        {
            var scope = FlightScope.Current;
            return scope != null && ReferenceEquals(calculator, scope.Calculator) ? scope.Fallback : BallisticsCalculator.DefaultHitBody;
        }

        static void BeginSpawn(object[] __args, out SpawnState __state)
        {
            var scope = FlightScope.Current;
            __state = new SpawnState(scope);
            if (scope == null)
                return;
            var parent = (Shot)__args[23];
            scope.Spawning = ReferenceEquals(__args[0], scope.Ammo) && scope.Ammo != null;
            if (!scope.Spawning)
                return;
            if (__args[20] != null || __args[21] != null ||
                (parent != null && !(parent is OwnedProjectile owned && ReferenceEquals(owned.Owner, scope))))
                throw new InvalidOperationException("Owned projectile requested a foreign player, weapon or parent");
            scope.SpawnRootSequence = (parent as OwnedProjectile)?.RootSequence ?? 0;
            scope.SpawnParentSequence = (parent as OwnedProjectile)?.Sequence ?? 0;
            scope.SpawnIsFragment = parent?.BulletState == Shot.EBulletState.FragmentationHit;
        }

        static void EndSpawn(SpawnState __state)
        {
            var scope = FlightScope.Current;
            if (scope != null)
            {
                scope.Spawning = __state.Active;
                scope.SpawnRootSequence = __state.Root;
                scope.SpawnParentSequence = __state.Parent;
                scope.SpawnIsFragment = __state.Fragment;
            }
        }

        readonly struct SpawnState
        {
            internal readonly bool Active, Fragment;
            internal readonly int Root;
            internal readonly int Parent;

            internal SpawnState(FlightScope scope)
            {
                Active = scope?.Spawning == true;
                Fragment = scope?.SpawnIsFragment == true;
                Root = scope?.SpawnRootSequence ?? 0;
                Parent = scope?.SpawnParentSequence ?? 0;
            }
        }

        static IEnumerable<CodeInstruction> UseOwnedShot(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceOne(instructions, instruction => Equals(instruction.operand, TakeNative), nameof(TakeShot));
        }

        static Shot TakeShot()
        {
            if (FlightScope.Current?.Spawning == true)
                return FlightScope.Current.Take();
            return Shot.GetShotFromPool();
        }

        static IEnumerable<CodeInstruction> UseTrajectoryPool(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToList();
            int index = body.FindIndex(instruction => instruction.operand is FieldInfo field &&
                field.DeclaringType == typeof(GameWorld) && field.Name == "TrajectoryCalculatorPool");
            if (index < 1 || !(body[index - 1].operand is MethodInfo getter) ||
                getter.DeclaringType != typeof(Singleton<GameWorld>) || getter.Name != "get_Instance" ||
                !(InstructionLabels?.GetValue(body[index]) is System.Collections.ICollection labels) ||
                labels.Count != 0 || body[index].blocks.Count != 0)
                throw new InvalidOperationException("Unexpected trajectory pool binding");
            body[index - 1].opcode = OpCodes.Call;
            body[index - 1].operand = Method(typeof(FlightHooks), nameof(TrajectoryPool));
            body[index].opcode = OpCodes.Nop;
            body[index].operand = null;
            return body;
        }

        static ObjectPool<TrajectoryCalculator> TrajectoryPool()
        {
            if (FlightScope.Current?.Spawning == true)
                return FlightScope.Current.Calculators;
            return Singleton<GameWorld>.Instance.TrajectoryCalculatorPool;
        }

        static bool TakeHistory(ref TrajectoryInfo[] __result)
        {
            if (FlightScope.Current?.Spawning != true)
                return true;
            __result = FlightScope.Current.BorrowHistory();
            return false;
        }

        static bool ReturnHistory(TrajectoryInfo[] __0)
        {
            var scope = FlightScope.Current;
            return scope == null || !scope.ReturnHistory(__0);
        }

        static bool Release(Shot __0)
        {
            if (!(__0 is OwnedProjectile shot))
                return true;
            if (FlightScope.Current == null || !ReferenceEquals(shot.Owner, FlightScope.Current))
                throw new InvalidOperationException("Owned projectile release outside its flight scope");
            shot.Owner.DeferReturn(shot);
            return false;
        }

        static bool SkipSpiritLookup(Shot __instance, ref bool __result)
        {
            if (FlightScope.Current == null || !(__instance is OwnedProjectile owned) ||
                !ReferenceEquals(owned.Owner, FlightScope.Current))
                return true;
            __result = false;
            return false;
        }

        static IEnumerable<CodeInstruction> UseOwnedHitBuffer(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToList();
            var original = body.Single(instruction => instruction.opcode == OpCodes.Call && Equals(instruction.operand, NativeLinecast));
            int index = body.IndexOf(original);
            original.opcode = OpCodes.Ldarg_0;
            original.operand = null;
            body.Insert(index + 1, new CodeInstruction(OpCodes.Call, Method(typeof(FlightHooks), nameof(LinecastForShot))));
            return body;
        }

        static bool LinecastForShot(Vector3 from, Vector3 to, ref RaycastHit hit, ref bool forward,
            LayerMask forwardMask, LayerMask backwardMask, Func<RaycastHit, bool> ignore, Shot shot)
        {
            var scope = FlightScope.Current;
            if (scope != null && shot is OwnedProjectile owned && ReferenceEquals(owned.Owner, scope) &&
                scope.Active.Contains(owned))
                return PhysicsExtensions.LinecastInBothSides(from, to, out hit, out forward, forwardMask, backwardMask,
                    scope.RayHits, ignore);
            return Shot.LinecastInBothSides(from, to, out hit, out forward, forwardMask, backwardMask, ignore);
        }

        static IEnumerable<CodeInstruction> ObserveNativeFailure(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToList();
            var original = body.Single(instruction => Equals(instruction.operand, LogNativeException));
            int index = body.IndexOf(original);
            original.opcode = OpCodes.Ldarg_0;
            original.operand = null;
            body.Insert(index + 1, new CodeInstruction(OpCodes.Call, Method(typeof(FlightHooks), nameof(ReportNativeException))));
            return body;
        }

        static void ReportNativeException(Exception error, BallisticsCalculator calculator)
        {
            if (FlightScope.Current != null && ReferenceEquals(calculator, FlightScope.Current.Calculator))
                FlightScope.Current.NativeFailure = error;
            else
                UnityEngine.Debug.LogException(error);
        }

        static IEnumerable<CodeInstruction> UseScopedRaycast(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceOne(instructions, instruction => Equals(instruction.operand, PhysicsRaycast), nameof(Raycast));
        }

        static int Raycast(Ray ray, RaycastHit[] hits, float distance, int layerMask)
        {
            var scope = FlightScope.Current;
            if (scope == null || !ReferenceEquals(hits, scope.RayHits))
                return Physics.RaycastNonAlloc(ray, hits, distance, layerMask);
            scope.LocalQueries++;
            int count = scope.PhysicsScene.Raycast(ray.origin, ray.direction, hits, distance, layerMask, QueryTriggerInteraction.UseGlobal);
            if (count == hits.Length)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory, "Owned scene exhausted the native ray hit buffer");
            for (int i = 0; i < count; i++)
                if (!scope.Shapes.Contains(hits[i].collider))
                    throw new InvalidOperationException("Foreign collider entered the isolated physics scene");
            return count;
        }

        static IEnumerable<CodeInstruction> UseOwnedPlateRefresh(IEnumerable<CodeInstruction> instructions)
        {
            return ReplaceOne(instructions, instruction => instruction.opcode == OpCodes.Call &&
                Equals(instruction.operand, RecalculateMethod), nameof(RefreshAfterArmorDamage));
        }

        static void RefreshAfterArmorDamage(Player player)
        {
            var scope = FlightScope.Current;
            if (scope != null && ReferenceEquals(scope.Target, player))
                scope.RefreshPlateMask(afterDamage: true);
            else
                NativeRecalculate(player);
        }

        static IEnumerable<CodeInstruction> UseScopedDurabilityEvent(IEnumerable<CodeInstruction> instructions)
        {
            // Observe entry independently of subscriber presence or measurable float loss.
            // The same lease still suppresses only the owned global durability event.
            var body = ReplaceOne(instructions, instruction => instruction.operand is MethodInfo method &&
                method.DeclaringType == typeof(Action<string, float, List<ArmorComponent>>) &&
                method.Name == "Invoke", nameof(DispatchDurability));
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call, Method(typeof(FlightHooks), nameof(ObserveArmorDurability)));
            foreach (var instruction in body) yield return instruction;
        }

        static void ObserveArmorDurability(ArmorComponent component) =>
            FlightScope.Current?.RecordArmorContact(component);

        static void DispatchDurability(Action<string, float, List<ArmorComponent>> handlers, string id, float value,
            List<ArmorComponent> components)
        {
            var scope = FlightScope.Current;
            if (scope != null && scope.ArmorIds.Contains(id))
            {
                scope.SuppressedEvents++;
                return;
            }
            handlers(id, value, components);
        }

        static IEnumerable<CodeInstruction> ReplaceOne(IEnumerable<CodeInstruction> instructions, Func<CodeInstruction, bool> predicate,
            string replacement)
        {
            var body = instructions.ToList();
            var matches = body.Where(predicate).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("Unexpected EFT call site count for " + replacement + ": " + matches.Length);
            matches[0].opcode = OpCodes.Call;
            matches[0].operand = Method(typeof(FlightHooks), replacement);
            return body;
        }

        public void Dispose()
        {
            if (!ownsLease)
                return;
            harmony.UnpatchSelf();
            ownsLease = false;
            Volatile.Write(ref held, 0);
        }
    }
}
