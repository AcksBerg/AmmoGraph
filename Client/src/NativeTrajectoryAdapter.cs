using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class FlightContact
    {
        internal readonly int Projectile, Parent, Root;
        internal readonly EBodyPartColliderType Zone;
        internal readonly EArmorPlateCollider Plate;
        internal readonly float Penetration, IncomingDamage, HealthLoss;
        internal readonly bool Stopped, Applied, Forward, AvoidAdditionalDamage, Blunt, AfterDeath;
        internal readonly EBodyPart Part;
        internal readonly ArmorObservation[] Armor;

        internal FlightContact(OwnedProjectile shot, BodyPartCollider body, float healthLoss, bool applied, bool blunt,
            bool afterDeath, ArmorObservation[] armor)
        {
            Projectile = shot.Sequence;
            Parent = (shot.Parent as OwnedProjectile)?.Sequence ?? 0;
            Root = shot.RootSequence;
            Part = body == null ? EBodyPart.Common : body.BodyPartType;
            Zone = body == null ? EBodyPartColliderType.None : body.BodyPartColliderType;
            Plate = (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0;
            Penetration = shot.PenetrationPower;
            IncomingDamage = shot.Damage;
            HealthLoss = healthLoss;
            Stopped = shot.BlockedBy.HasValue || shot.DeflectedBy.HasValue;
            Applied = applied;
            AfterDeath = afterDeath;
            Blunt = blunt;
            Forward = shot.IsForwardHit;
            AvoidAdditionalDamage = shot.AvoidAdditionalDamage;
            Armor = armor;
        }
    }

    internal sealed class FlightCartridge
    {
        internal readonly float Before, After;
        internal readonly bool Alive;
        internal readonly int Roots, Children, FragmentedChildren, Released, LoadedDamage;
        internal readonly BallisticCapability Required;
        internal readonly FlightContact[] Contacts;

        internal FlightCartridge(float before, float after, bool alive, int roots, int children, int fragmentedChildren,
            int released, int loadedDamage, BallisticCapability required, FlightContact[] contacts)
        {
            Before = before;
            After = after;
            Alive = alive;
            Roots = roots;
            Children = children;
            FragmentedChildren = fragmentedChildren;
            Released = released;
            LoadedDamage = loadedDamage;
            Required = required;
            Contacts = contacts;
        }
    }

    internal sealed class FlightMagazine : IDisposable
    {
        const float TickDuration = 1f / 60;
        const int TickLimit = 1024;
        internal static readonly Vector3 Origin = new Vector3(2400, 100, 2400);
        readonly NativeBallisticsAdapter adapter;
        readonly NativeRun target;
        readonly Scene scene;
        readonly GameObject root;
        BallisticsCalculator calculator;
        readonly FlightScope scope;
        readonly Action<AsyncOperation> trackUnload;
        readonly bool crossCollider, prefabGeometry, fragmentationFixture;
        readonly double pelletPercent;
        readonly System.Random pelletRandom;
        readonly HashSet<int> unselected = new HashSet<int>();
        readonly HashSet<BallisticCollider> fixtureSurfaces = new HashSet<BallisticCollider>();
        readonly Dictionary<Collider, string> shapeIdentities = new Dictionary<Collider, string>();
        readonly List<FlightContact> contacts = new List<FlightContact>();

        GameObject geometryRoot;
        Vector3 launchOrigin = Origin;
        Vector3 launchDirection = Vector3.forward;
        Exception callbackFailure;
        float before;
        float[] startingArmor;
        int magazineIndex, rootsBefore, childrenBefore, fragmentedBefore, releasedBefore, ticks;
        bool disposed;

        internal bool Alive => target.Alive;
        internal int DamageMaskRefreshes => scope?.DamageMaskRefreshes ?? 0;
        internal bool InFlight => scope.Ammo != null;
        internal int Active => scope.Active.Count;
        internal int ProjectileHighWater => scope.HighWater;
        internal int Queries => scope.LocalQueries;
        internal int SuppressedEvents => scope.SuppressedEvents;
        internal int Leased => scope.Roots + scope.Children;
        internal int Released => scope.Released;
        internal object InitialProtection => target.Armor.Select(piece => new
        {
            piece.Item.StringTemplateId, piece.ArmorClass, piece.Material, piece.BluntThroughput,
            piece.ArmorPlateCollidersMask, Zones = piece.ArmorColliders.OrderBy(zone => zone).ToArray(),
            piece.Repairable.TemplateDurability
        }).ToArray();

        internal FlightMagazine(NativeBallisticsAdapter adapter, IReadOnlyList<EquipmentSpec> equipment, int seed,
            Action<AsyncOperation> trackUnload, Action<FlightMagazine> build, Action<FlightMagazine> selectLine,
            bool crossCollider, bool prefabGeometry, bool fragmentationFixture = false, double pelletPercent = 100,
            bool requireCompleteEquipment = false)
        {
            this.adapter = adapter;
            this.crossCollider = crossCollider;
            this.prefabGeometry = prefabGeometry;
            this.fragmentationFixture = fragmentationFixture;
            this.pelletPercent = pelletPercent;
            pelletRandom = new System.Random(unchecked(seed ^ 0x62FCAF31));
            this.trackUnload = trackUnload;
            try
            {
                scene = SceneManager.CreateScene("AmmoGraph Flight " + NativeBallisticsAdapter.FreshId(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                root = new GameObject("AmmoGraph owned trajectory scene");
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, scene);
                geometryRoot = new GameObject("Owned collision geometry");
                geometryRoot.transform.SetParent(root.transform, false);

                target = new NativeRun(adapter, null, equipment, seed, requireCompleteEquipment);
                target.MoveToScene(scene);
                var fallback = root.AddComponent<BallisticCollider>();
                var local = scene.GetPhysicsScene();
                if (!local.IsValid() || local.Equals(Physics.defaultPhysicsScene) || !target.OwnsArmor)
                    throw new InvalidOperationException("Flight requires a separate valid physics scene and owned equipment");
                scope = new FlightScope(target, root, local, fallback);
                scope.Enter(() => calculator = BallisticsCalculator.Create(root, seed, OnNativeImpact, false));
                scope.Calculator = calculator;

                build(this);
                root.SetActive(true);
                scope.RefreshPlateMask();
                local.Simulate(TickDuration);
                selectLine?.Invoke(this);
                VerifyPrivateFlight();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal Transform GeometryRoot => geometryRoot.transform;
        internal PhysicsScene PhysicsScene => scope.PhysicsScene;
        internal IReadOnlyDictionary<Collider, string> ShapeIdentities => shapeIdentities;
        internal IEnumerable<BodyPartCollider> Colliders => scope.Colliders;
        internal IEnumerable<ArmorPlateCollider> Plates => scope.Plates;

        internal void Aim(Vector3 position, Vector3 direction)
        {
            launchOrigin = position;
            launchDirection = direction;
        }

        internal void AimPrecise(NativeHitZoneCatalog catalog, SimulationRequest request)
        {
            var line = catalog.ResolvePrecise(PhysicsScene, ShapeIdentities, request);
            Aim(line.Origin, line.Direction);
        }

        void VerifyPrivateFlight()
        {
            if (target.Target.gameObject.scene != scene || root.scene != scene || target.Target.gameObject.activeInHierarchy ||
                root.GetComponentsInChildren<Collider>(true).Any(shape => shape.gameObject.scene != scene || !scope.Shapes.Contains(shape)) ||
                scope.Shapes.Any(shape => shape == null || shape.gameObject.scene != scene || !shape.transform.IsChildOf(root.transform)))
                throw new InvalidOperationException("Native flight objects do not belong exclusively to the private physics scene");

            var probe = new GameObject("AmmoGraph private flight probe");
            probe.SetActive(false);
            try
            {
                SceneManager.MoveGameObjectToScene(probe, scene);
                var location = Origin + Vector3.up * 12;
                probe.transform.position = location;
                var collider = probe.AddComponent<BoxCollider>();
                scope.Shapes.Add(collider);
                probe.SetActive(true);
                scope.PhysicsScene.Simulate(TickDuration);
                int queries = scope.LocalQueries;
                scope.Enter(() =>
                {
                    if (!PhysicsExtensions.LinecastInBothSides(location - Vector3.forward * 2, location + Vector3.forward * 2,
                        out var hit, out _, 1 << probe.layer, 1 << probe.layer, scope.RayHits, null) ||
                        hit.collider != collider || scope.LocalQueries <= queries)
                        throw new InvalidOperationException("The verified native linecast did not resolve its private ownership probe");
                });
            }
            finally
            {
                probe.SetActive(false);
                scope.Shapes.Remove(probe.GetComponent<Collider>());
                Object.Destroy(probe);
            }
        }

        internal void RegisterShape(BodyPartCollider body, string identity) => shapeIdentities.Add(body.Collider, identity);

        internal void RegisterSubshape(Collider collider, BodyPartCollider body, string identity)
        {
            if (!scope.Colliders.Contains(body) || !ReferenceEquals(NativeHitZoneCatalog.ResolveBody(collider), body) ||
                collider.gameObject.scene != body.gameObject.scene || !scope.Shapes.Add(collider))
                throw new InvalidOperationException("The effective hit shape is outside its owned native parent");
            shapeIdentities.Add(collider, identity);
        }

        internal void AddSurface(BallisticCollider surface)
        {
            fixtureSurfaces.Add(surface);
            scope.Shapes.Add(surface.GetComponent<Collider>());
        }

        internal BodyPartCollider AddBody(Collider shape, HitZone zone)
        {
            var body = zone.Plate == 0 ? shape.gameObject.AddComponent<BodyPartCollider>() : shape.gameObject.AddComponent<ArmorPlateCollider>();
            body.BodyPartType = zone.Part;
            body.BodyPartColliderType = zone.Collider;
            body.Collider = shape;
            if (body is ArmorPlateCollider plate)
            {
                plate.ArmorPlateColliderType = zone.Plate;
                scope.Plates.Add(plate);
            }
            body.SetUpPlayer(target.Target);
            scope.Colliders.Add(body);
            scope.Shapes.Add(shape);
            return body;
        }

        internal void BeginCartridge(string template)
        {
            if (disposed || InFlight || !target.Alive)
                throw new InvalidOperationException("A native cartridge requires a live idle magazine target");
            scope.DamageLayout = EffectiveNativeLayout.VerifyArmor(target.Target, target.Armor);
            var ammo = adapter.Create(template) as Ammo;
            if (ammo == null || ammo.ProjectileCount < 1 || ammo.ProjectileCount > 32 ||
                ammo.GetItemComponent<ExplosiveAmmoComponent>() != null)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                    "The native fixture requires a non-explosive loaded cartridge with 1 to 32 projectiles");

            before = target.Target.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Current;
            rootsBefore = scope.Roots;
            childrenBefore = scope.Children;
            fragmentedBefore = scope.FragmentedChildren;
            releasedBefore = scope.Released;
            ticks = 0;
            contacts.Clear();
            scope.Launches.Clear();
            unselected.Clear();
            startingArmor = target.Armor.Select(piece => piece.Repairable.Durability).ToArray();
            scope.Ammo = ammo;
            magazineIndex++;
            scope.Enter(() =>
            {
                if (ammo.ProjectileCount == 1)
                    calculator.Shots.Add(calculator.CreateShot(ammo, launchOrigin, launchDirection, magazineIndex, null, null, 1, 0));
                else
                    calculator.CreateMultiProjectileShot(ammo, launchOrigin, launchDirection, 1, calculator.Shots, null, null);

                var nativeRoots = calculator.Shots.Cast<OwnedProjectile>().ToArray();
                int count = PelletHitPolicy.Count(nativeRoots.Length, pelletPercent, pelletRandom);
                if (count < nativeRoots.Length)
                {
                    var shuffled = nativeRoots.OrderBy(shot => pelletRandom.Next()).ToArray();
                    // The guaranteed selection first prefers a root whose unchanged native
                    // direction intersects the private geometry at close range.
                    var guaranteed = shuffled.FirstOrDefault(shot => scope.PhysicsScene.Raycast(launchOrigin, shot.Direction,
                        1.3f, BallisticsCalculatorConstants.HitMask)) ?? shuffled[0];
                    var selected = shuffled.Where(shot => !ReferenceEquals(shot, guaranteed)).Take(count - 1)
                        .Concat(new[] { guaranteed }).ToArray();
                    foreach (var shot in nativeRoots.Except(selected))
                    {
                        calculator.Shots.Remove(shot);
                        unselected.Add(shot.Sequence);
                        Shot.Release(shot);
                    }
                }
            });
        }

        internal FlightCartridge Advance()
        {
            if (!InFlight)
                throw new InvalidOperationException("No outstanding cartridge");
            scope.Enter(() => calculator.ManualUpdate(TickDuration));
            if (callbackFailure is UnsupportedBallisticsException unsupported)
                throw unsupported;
            if (callbackFailure != null || scope.NativeFailure != null)
                throw new InvalidOperationException("Scoped native flight failed", callbackFailure ?? scope.NativeFailure);
            if (scope.Active.Count != 0)
            {
                if (++ticks >= TickLimit)
                    throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                        "Native projectile lifetime exceeded the diagnostic tick limit. Active " + scope.Active.Count +
                        ", scheduled " + calculator.Shots.Count );
                return null;
            }

            var ammo = (Ammo)scope.Ammo;
            scope.Ammo = null;
            int roots = scope.Roots - rootsBefore;
            int children = scope.Children - childrenBefore;
            int released = scope.Released - releasedBefore;
            if (roots + children != released || calculator.Shots.Count != 0)
                throw new InvalidOperationException("Native scheduler did not finish releasing the cartridge");
            float after = target.Target.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Current;
            var fragments = scope.FragmentedChildren - fragmentedBefore;
            var required = BallisticRequirements.ForTrajectory(crossCollider, ammo.ProjectileCount, fragmentationFixture || fragments > 0,
                prefabGeometry);
            return new FlightCartridge(before, after, target.Alive, roots, children, fragments, released, ammo.Damage,
                required, contacts.ToArray());
        }

        internal CartridgeResult Snapshot(string template, FlightCartridge cartridge)
        {
            var health = NativeBallisticsAdapter.Parts.Select(part =>
                new BodyHealth(part.ToString(), target.Health(part), target.Destroyed(part)));
            var armor = target.Armor.Select((piece, index) => target.ObserveArmor(index, startingArmor[index]));
            var byProjectile = cartridge.Contacts.ToLookup(hit => hit.Projectile);
            var projectiles = scope.Launches.Select(launch =>
            {
                var disposition = unselected.Contains(launch.Id) ? ProjectileDisposition.Unselected :
                    byProjectile[launch.Id].Any(hit => !hit.AfterDeath) ? ProjectileDisposition.Contact :
                    byProjectile.Contains(launch.Id) ? ProjectileDisposition.TargetAlreadyDead : ProjectileDisposition.Miss;
                return new ProjectileObservation(launch.Id, launch.Parent, launch.Root, launch.Fragment, disposition);
            });
            var impacts = cartridge.Contacts.Select(hit => new ImpactObservation(hit.Projectile, hit.Parent, hit.Root,
                hit.Part.ToString(), hit.Zone.ToString(), hit.Plate == 0 ? null : hit.Plate.ToString(), hit.Penetration,
                hit.IncomingDamage, hit.HealthLoss, hit.Applied, hit.Forward, hit.Stopped, hit.Blunt, hit.Armor));
            return new CartridgeResult(magazineIndex, template, cartridge.LoadedDamage, cartridge.Before, cartridge.After,
                cartridge.Alive, cartridge.Released, cartridge.Children, cartridge.FragmentedChildren, health, armor,
                projectiles, impacts);
        }

        void OnNativeImpact(Shot shot)
        {
            try
            {
                if (!(shot is OwnedProjectile owned) || !ReferenceEquals(owned.Owner, scope) ||
                    !ReferenceEquals(shot.Ammo, scope.Ammo))
                    throw new InvalidOperationException("Foreign projectile entered the diagnostic impact callback");
                if (shot.IsFlyingOutOfTime)
                    return;
                var body = shot.HittedBallisticCollider as BodyPartCollider;
                if (body == null && !fixtureSurfaces.Contains(shot.HittedBallisticCollider))
                    throw new InvalidOperationException("Unowned surface returned by scoped physics");
                if (body != null && !scope.Colliders.Contains(body))
                    throw new InvalidOperationException("Unowned body collider returned by scoped physics");

                scope.AppliedBlunt = null;
                var armorBefore = target.Armor.Select(piece => piece.Repairable.Durability).ToArray();
                bool afterDeath = !target.Alive;
                bool applied = body != null && shot.IsForwardHit && !shot.AvoidAdditionalDamage && target.Alive;
                float healthLoss = 0;
                if (applied)
                {
                    float beforeHit = target.Health(EBodyPart.Common);
                    var damage = new DamageInfo(EDamageType.Bullet, shot);
                    scope.BeginArmorObservation();
                    try
                    {
                        body.ApplyHit(damage, new ShotId(shot.Ammo.Id, shot.FragmentIndex));
                        scope.IncludeNativeStop(shot.BlockedBy);
                        scope.IncludeNativeStop(shot.DeflectedBy);
                    }
                    finally { scope.ObservingArmor = false; }
                    healthLoss = beforeHit - target.Health(EBodyPart.Common);
                    if (healthLoss != 0 && !scope.AppliedBlunt.HasValue)
                        throw new InvalidOperationException("Native contact changed health outside the observed damage application");
                }
                contacts.Add(new FlightContact(owned, body, healthLoss, applied, scope.AppliedBlunt == true, afterDeath,
                    target.Armor.Select((piece, index) => target.ObserveArmor(index, armorBefore[index],
                        applied ? scope.ArmorContactOrder(piece) : null)).ToArray()));
            }
            catch (Exception error)
            {
                callbackFailure = callbackFailure ?? error;
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            try
            {
                if (scope != null && calculator != null)
                    scope.Enter(calculator.ClearShots);
            }
            finally
            {
                try { scope?.Dispose(); }
                finally
                {
                    try { target?.Dispose(); }
                    finally
                    {
                        if (root != null)
                            Object.Destroy(root);
                        if (scene.IsValid() && scene.isLoaded)
                            trackUnload(OwnedPhysicsSceneRelease.Release(scene));
                    }
                }
            }
        }
    }
}
