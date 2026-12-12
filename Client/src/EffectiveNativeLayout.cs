using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    // Flight contracts for EFT 40743 and the verified foreign runtime layouts.
    // These are preflight checks. No foreign patch is ever installed or removed here.
    internal static class EffectiveNativeLayout
    {
        const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string FikaOwner = "com.fika.core";
        const string RevivalOwner = "ClientHealthController_Kill_Patch";
        const string FikaDigest = "5E62BC9C0ADEBD26E738DC9FD429AE24E8ECDF6F8B4AD65A2AD4EE323246395A";
        static readonly Guid FikaModule = new Guid("0abfaddb-eac4-4afd-8bdc-b488fa218726");
        static readonly Type ArmorList = typeof(List<ArmorComponent>);
        static readonly Type DamageRef = typeof(DamageInfo).MakeByRefType();
        static readonly Type[] TranspilerArgs = { typeof(IEnumerable<CodeInstruction>) };
        static readonly FieldInfo ArmorCache = typeof(Player).GetField("_preAllocatedArmorComponents", Methods);

        static readonly Contract[] FikaArmor =
        {
            ArmorTranspiler("RecalculateEquipmentParams", typeof(void)),
            ArmorTranspiler("CheckArmorHitByDirection", typeof(bool), typeof(BodyPartCollider)),
            ArmorTranspiler("IsBleedingBlockedByLightArmor", typeof(bool), typeof(EBodyPartColliderType)),
            ArmorTranspiler("IsShotDeflectedByHeavyArmor", typeof(bool), typeof(EBodyPartColliderType),
                typeof(EArmorPlateCollider), typeof(int)),
            ArmorTranspiler("TryGetArmorResistData", typeof(bool), typeof(BodyPartCollider), typeof(float),
                typeof(ArmorResistanceData).MakeByRefType()),
            new Contract(typeof(Player), "ProceedDamageThroughArmor", ArmorList,
                new[] { DamageRef, typeof(EBodyPartColliderType), typeof(EArmorPlateCollider), typeof(bool) },
                "ArmorSystem.Player_ProceedDamageThroughArmor_Patch", FikaOwner, true, DamageRef,
                typeof(EBodyPartColliderType), typeof(EArmorPlateCollider), ArmorList, ArmorList.MakeByRefType(),
                typeof(Player), typeof(bool)),
            new Contract(typeof(BodyPartCollider), "SetUpPlayer", typeof(void), new[] { typeof(IPlayer) },
                "PlayerPatches.BodyPartCollider_SetUpPlayer_Patch", FikaOwner, true, typeof(BodyPartCollider),
                typeof(IPlayer))
        };
        static readonly Contract Revival = new Contract(typeof(ActiveHealthController), "Kill", typeof(void),
            new[] { typeof(EDamageType) }, "Revival.ClientHealthController_Kill_Patch", RevivalOwner, true);
        static readonly Contract[] Plain =
        {
            Original(typeof(Shot), "LinecastInBothSides", typeof(bool), typeof(Vector3), typeof(Vector3),
                typeof(RaycastHit).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(LayerMask), typeof(LayerMask),
                typeof(Func<RaycastHit, bool>)),
            Original(typeof(PhysicsExtensions), "LinecastInBothSides", typeof(bool), typeof(Vector3), typeof(Vector3),
                typeof(RaycastHit).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(LayerMask), typeof(LayerMask),
                typeof(RaycastHit[]), typeof(Func<RaycastHit, bool>)),
            Original(typeof(BallisticsCalculator), "CreateMultiProjectileShot", typeof(void), typeof(Ammo), typeof(Vector3),
                typeof(Vector3), typeof(float), typeof(List<Shot>), typeof(string), typeof(Item)),
            Original(typeof(Player), "SetShotStatus", typeof(bool), typeof(BodyPartCollider), typeof(Shot), typeof(Vector3),
                typeof(Vector3), typeof(Vector3)),
            Original(typeof(Player), "OnArmorDamaged", typeof(void), typeof(float), typeof(ArmorComponent)),
            Original(typeof(Player), "OnArmorPointsChanged", typeof(void), typeof(ArmorComponent), typeof(bool)),
            Original(typeof(ArmorComponent), "ApplyDamage", typeof(float), DamageRef, typeof(EBodyPartColliderType),
                typeof(EArmorPlateCollider), typeof(bool), ArmorList, typeof(SkillManager.FloatBuff), typeof(SkillManager.FloatBuff)),
            Original(typeof(ArmorComponent), "Deflects", typeof(bool), typeof(Vector3), typeof(Vector3), typeof(Shot)),
            Original(typeof(BodyPartCollider), "ApplyHit", typeof(PlayerHitInfo), typeof(DamageInfo), typeof(ShotId)),
            Original(typeof(ArmorPlateCollider), "ApplyHit", typeof(PlayerHitInfo), typeof(DamageInfo), typeof(ShotId)),
            Original(typeof(Inventory), "GetPutOnArmorsNonAlloc", typeof(void), ArmorList),
            Original(typeof(PlayerBones), "SetArmorPlateCollidersState", typeof(void), typeof(EArmorPlateCollider))
        };
        static Assembly verifiedFikaAssembly;

        static bool RequireCompatible(out VerifiedDamageLayout damage)
        {
            // Look at the actual patch descriptions on bounded admission/cartridge boundaries.
            // Requiring the complete cache-dependent layout avoids accepting partial installs.
            bool fika = FikaArmor.Any(contract => contract.HasForeignPatch);
            foreach (var contract in FikaArmor)
                contract.Verify(fika);
            foreach (var contract in Plain)
            {
                if (contract.Method.DeclaringType == typeof(ArmorPlateCollider) &&
                    PlateOverhaulLayout.VerifiedIdleDiagnostic(contract.Method, "PlateApplyHitPatch", false)) continue;
                if (contract.Method.DeclaringType == typeof(ArmorComponent) && contract.Method.Name == "ApplyDamage" &&
                    PlateOverhaulLayout.VerifiedIdleDiagnostic(contract.Method, "ArmorApplyDamagePatch", true)) continue;
                contract.Verify(false);
            }
            damage = VerifiedDamageLayout.Read(fika, Revival.Match);
            return fika;
        }

        internal static void RequireCompatible() => RequireCompatible(out _);

        internal static VerifiedDamageLayout RequireHealth(DiagnosticTarget target)
        {
            var damage = VerifiedDamageLayout.Read(FikaArmor.Any(contract => contract.HasForeignPatch), Revival.Match);
            damage.VerifyTarget(target);
            return damage;
        }

        internal static void InitializeArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected)
        {
            bool fika = RequireCompatible(out _);
            if (target.IsYourPlayer || target.GetType() != typeof(DiagnosticTarget) ||
                target.HealthController.GetType() != typeof(PlayerHealthController) || target.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The private native target must remain inactive and non-local");
            if (!fika) return;
            if (ArmorCache?.FieldType != ArmorList || !(ArmorCache.GetValue(target) is List<ArmorComponent> cache) ||
                cache.Count != 0)
                throw new InvalidOperationException("Detached target armor cache is missing or already in use");
            target.LocalInventory.Inventory.GetPutOnArmorsNonAlloc(cache);
            VerifyOwnedArmor(target, expected, cache);
        }

        internal static VerifiedDamageLayout VerifyArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected)
        {
            if (RequireCompatible(out var damage))
                VerifyOwnedArmor(target, expected, (List<ArmorComponent>)ArmorCache.GetValue(target));
            damage.VerifyTarget(target);
            return damage;
        }

        static void VerifyOwnedArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected, List<ArmorComponent> cache)
        {
            if (!cache.SequenceEqual(expected) || cache.Any(piece => !ReferenceEquals(piece.Item.Owner, target.LocalInventory)))
                throw new InvalidOperationException("The native armor cache does not match the owned inventory and component order");
        }

        static Contract ArmorTranspiler(string name, Type returns, params Type[] args) =>
            new Contract(typeof(Player), name, returns, args, "ArmorSystem.Player_" + name + "_Transpiler",
                FikaOwner, false, TranspilerArgs);

        static Contract Original(Type type, string name, Type returns, params Type[] args) =>
            new Contract(type, name, returns, args, null, null, false);

        internal static UnsupportedBallisticsException Unsupported(MethodInfo method, string reason = null)
        {
            var layout = Harmony.GetPatchInfo(method);
            NativePatchDiagnostics.Rejected("flight", method, layout);
            string owners = layout == null ? "" : string.Join(", ", layout.Owners.OrderBy(value => value).Take(8));
            return new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                "Flight requires verification with the installed patches on " + method.DeclaringType.Name + "." + method.Name +
                (owners.Length == 0 ? "" : " [" + owners + "]") + (reason == null ? "" : ". " + reason));
        }

        static bool VerifiedAssembly(Assembly assembly)
        {
            return VerifiedAssembly(assembly, "Fika.Core", FikaModule, FikaDigest, ref verifiedFikaAssembly);
        }

        internal static bool VerifiedAssembly(Assembly assembly, string name, Guid module, string digest, ref Assembly cached)
        {
            if (ReferenceEquals(assembly, cached)) return true;
            if (assembly.GetName().Name != name || assembly.ManifestModule.ModuleVersionId != module ||
                string.IsNullOrEmpty(assembly.Location)) return false;
            try
            {
                using (var stream = File.OpenRead(assembly.Location))
                using (var sha = SHA256.Create())
                {
                    if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") != digest) return false;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            cached = assembly;
            return true;
        }

        sealed class Contract
        {
            internal readonly MethodInfo Method;
            readonly string patchType, owner;
            readonly bool prefix;
            readonly Type[] arguments;

            internal Contract(Type type, string name, Type returns, Type[] args, string patchType, string owner,
                bool prefix, params Type[] arguments)
            {
                Method = type.GetMethod(name, Methods | BindingFlags.DeclaredOnly, null, args, null);
                if (Method == null || Method.ReturnType != returns || Method.Module.ModuleVersionId != EftBindings.VerifiedModule)
                    throw new NotSupportedException("Unverified named EFT signature " + type.FullName + "." + name);
                this.patchType = patchType;
                this.owner = owner;
                this.prefix = prefix;
                this.arguments = arguments;
            }

            internal bool HasForeignPatch => Harmony.GetPatchInfo(Method)?.Owners.Count > 0;

            internal void Verify(bool expected)
            {
                var layout = Harmony.GetPatchInfo(Method);
                if (!expected)
                {
                    if (layout?.Owners.Count > 0) throw Unsupported(Method);
                    return;
                }
                if (layout == null || layout.Postfixes.Count != 0 || layout.Finalizers.Count != 0 ||
                    (prefix ? layout.Transpilers.Count : layout.Prefixes.Count) != 0)
                    throw Unsupported(Method);
                var patches = prefix ? layout.Prefixes : layout.Transpilers;
                if (patches.Count != 1 || !Match(patches[0])) throw Unsupported(Method);
            }

            internal bool Match(Patch patch)
            {
                var body = patch.PatchMethod;
                if (patch.owner != owner || patch.priority != Priority.Normal || patch.before.Length != 0 || patch.after.Length != 0 ||
                    body.DeclaringType.FullName != "Fika.Core.Main.Patches." + patchType ||
                    body.Name != (prefix ? "Prefix" : "Transpile") || !body.IsStatic ||
                    body.ReturnType != (prefix ? typeof(bool) : typeof(IEnumerable<CodeInstruction>)) ||
                    !VerifiedAssembly(body.Module.Assembly))
                    return false;
                var actual = body.GetParameters().Select(parameter => parameter.ParameterType);
                if (owner == RevivalOwner)
                {
                    var receiver = body.Module.Assembly.GetType("Fika.Core.Main.ClientClasses.ClientHealthController", false);
                    return receiver != null && actual.SequenceEqual(new[] { receiver, typeof(EDamageType) }) &&
                        typeof(ActiveHealthController).IsAssignableFrom(receiver) &&
                        receiver.GetMethod("Kill", new[] { typeof(EDamageType) }) == Method;
                }
                return actual.SequenceEqual(arguments);
            }
        }
    }
}
