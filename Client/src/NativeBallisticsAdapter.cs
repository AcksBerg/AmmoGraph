using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.GameRandoms;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal interface IContactAdapter
    {
        BallisticCapability Capabilities { get; }
        IBallisticsRun Open(HitZone zone, IReadOnlyList<EquipmentSpec> equipment, int seed);
    }

    internal interface IBallisticsRun : IDisposable
    {
        bool Alive { get; }
        bool OwnsArmor { get; }
        float Health(EBodyPart part);
        bool Destroyed(EBodyPart part);
        ShotObservation Fire(string template);
    }

    internal sealed class HitZone
    {
        internal readonly EBodyPart Part;
        internal readonly EBodyPartColliderType Collider;
        internal readonly EArmorPlateCollider Plate;

        internal HitZone(EBodyPart part, EBodyPartColliderType collider, EArmorPlateCollider plate = 0)
        {
            Part = part;
            Collider = collider;
            Plate = plate;
        }
    }

    public sealed partial class NativeBallisticsAdapter : IContactAdapter, IBallisticsAdapter
    {
        internal static readonly EBodyPart[] Parts = Enum.GetValues(typeof(EBodyPart)).Cast<EBodyPart>()
            .Where(part => part != EBodyPart.Common).ToArray();

        internal readonly EftBindings Bindings;
        readonly ItemFactory factory;
        readonly GlobalConfiguration.HealthSettings.PlayerHealthFactorsSettings healthSettings;

        internal NativeBallisticsAdapter(EftBindings bindings)
        {
            Bindings = bindings;
            factory = Singleton<ItemFactory>.Instance ?? throw new InvalidOperationException("Loaded item factory is unavailable");
            healthSettings = Singleton<GlobalConfiguration>.Instance?.Health?.ProfileHealthSettings
                ?? throw new InvalidOperationException("Loaded profile health settings are unavailable");
        }

        internal const string EquipmentTemplateId = "55d7217a4bdc2d86028b456d";

        internal Item Create(string template) => CreateDetached(factory, template);

        internal static Item CreateDetached(ItemFactory factory, string template)
        {
            Item item;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ItemFactory))
                item = factory.CreateItem(FreshId(), template, null);
            if (item == null || item.Owner != null || item.CurrentAddress != null)
                throw new InvalidOperationException("Item factory returned a non-detached item for " + template);
            return item;
        }

        internal UnparsedData ReadItemDiff(Item item)
        {
            return factory.GetDiff(item);
        }

        internal static string FreshId()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 24);
        }

        internal Profile CreateProfile()
        {
            string equipmentId = FreshId();

            var descriptor = new JObject
            {
                ["_id"] = FreshId(),
                ["Info"] = new JObject { ["Nickname"] = "AmmoGraph diagnostic", ["Side"] = (int)EPlayerSide.Usec },
                ["Inventory"] = new JObject
                {
                    ["equipment"] = equipmentId,
                    ["items"] = new JArray(new JObject { ["_id"] = equipmentId, ["_tpl"] = EquipmentTemplateId })
                }
            }.ToObject<ProfileDescriptor>();

            var health = descriptor.Health;
            foreach (var part in Parts)
            {
                if (!healthSettings.BodyPartsSettings.TryGetValue(part, out var settings))
                    throw new NotSupportedException("Missing loaded health settings for " + part);
                Profile.HealthInfo.ValueInfo value = settings.ValueInfo;
                value.Current = value.Maximum;
                health.BodyParts.Add(part, new Profile.HealthInfo.BodyPartInfo { Health = value });
            }

            var factors = healthSettings.HealthFactorsSettings;
            health.Energy = factors[EHealthFactorType.Energy].ValueInfo;
            health.Hydration = factors[EHealthFactorType.Hydration].ValueInfo;
            health.Poison = factors[EHealthFactorType.Poisoning].ValueInfo;
            return new Profile(descriptor);
        }

        BallisticCapability IContactAdapter.Capabilities => BallisticCapability.DirectContact;

        IBallisticsRun IContactAdapter.Open(HitZone zone, IReadOnlyList<EquipmentSpec> equipment, int seed)
        {
            return new NativeRun(this, zone, equipment, seed);
        }
    }

    // Only the native inventory/health accessors are used on this permanently inactive object.
    public sealed class DiagnosticTarget : Player
    {
        internal InventoryController LocalInventory;
        public override InventoryController InventoryController => LocalInventory;
        public override EPointOfView PointOfView { get => EPointOfView.ThirdPerson; set { } }
        internal void SetHealth(ActiveHealthController health) => _healthController = health;
        internal void SetNonAi() => AIData = new StubAIData();
        internal void ProcessArmor(ref DamageInfo damage, HitZone zone) =>
            ProceedDamageThroughArmor(ref damage, zone.Collider, zone.Plate, true);
        public override void ExecuteSkill(Action action) { }
        public override void ExecuteSkill(Action<float> action) { }
        public override void ApplyDamageInfo(DamageInfo damage, EBodyPart part, EBodyPartColliderType collider, float absorbed)
        {
            var flight = FlightScope.Current;
            if (flight == null || !ReferenceEquals(flight.Target, this))
                throw new InvalidOperationException("Diagnostic contact is outside its owning flight scope");
            if (!_healthController.IsAlive) return;
            if (flight.AppliedBlunt.HasValue && flight.AppliedBlunt.Value != damage.Blunt)
                throw new InvalidOperationException("Native contact supplied conflicting damage classifications");
            flight.AppliedBlunt = damage.Blunt;
            flight.DamageLayout.ApplyContact(this, (ActiveHealthController)_healthController, part, damage);
        }

        public override void ShotReactions(DamageInfo damage, EBodyPart part) { }
        public override void OnDestroy() { }
    }

    internal sealed class ContactShot : Shot
    {
        public override Vector3 HitNormal => -Direction;
    }

    internal sealed class NativeRun : IBallisticsRun
    {
        static readonly Vector3 ShotDirection = Vector3.forward;
        readonly NativeBallisticsAdapter adapter;
        readonly HitZone zone;
        readonly System.Random seedSource;
        readonly PrecalculatedRandoms randoms;
        readonly List<ArmorComponent> armor;
        readonly string[] armorPaths;
        readonly DiagnosticTarget target;
        readonly GameObject root;
        readonly BodyPartCollider collider;
        readonly ActiveHealthController health;
        int shotNumber;
        bool disposed;

        internal DiagnosticTarget Target => target;
        internal void MoveToScene(UnityEngine.SceneManagement.Scene scene) =>
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        internal IReadOnlyList<ArmorComponent> Armor => armor;
        internal ArmorObservation ObserveArmor(int index, float before, int? contactOrder = null) =>
            ArmorState.Read(armor[index], armorPaths[index], before, contactOrder);

        public bool Alive => health.IsAlive;
        public float Health(EBodyPart part) => health.GetBodyPartHealth(part, false).Current;
        public bool Destroyed(EBodyPart part) => health.IsBodyPartDestroyed(part);
        public bool OwnsArmor => armor.All(component => ReferenceEquals(component.Item.Owner, target.LocalInventory));

        internal EquipmentSpec CaptureEquipment(EquipmentSlot slot)
        {
            return VirtualEquipmentBuilder.Capture(slot.ToString(), target.Profile.Inventory.Equipment.GetSlot(slot).ContainedItem);
        }

        internal bool SharesEquipmentWith(NativeRun other)
        {
            return ReferenceEquals(target.Profile.Inventory.Equipment, other.target.Profile.Inventory.Equipment) ||
                ReferenceEquals(target.LocalInventory, other.target.LocalInventory) ||
                armor.Any(component => other.armor.Any(source => component.Item.Id == source.Item.Id ||
                    ReferenceEquals(component.Repairable, source.Repairable)));
        }

        internal NativeRun(NativeBallisticsAdapter adapter, HitZone zone, IReadOnlyList<EquipmentSpec> equipment, int seed,
            bool requireCompleteEquipment = false)
        {
            this.adapter = adapter;
            this.zone = zone;
            var bindings = adapter.Bindings;
            seedSource = new System.Random(seed);
            randoms = new PrecalculatedRandoms(512, seed);
            root = new GameObject("AmmoGraph diagnostic target");
            root.SetActive(false);
            try
            {
                target = root.AddComponent<DiagnosticTarget>();
                Profile profile = adapter.CreateProfile();
                bindings.SetTargetProfile.Invoke(target, new object[] { profile });
                target.SetNonAi();
                if (target.AIData.IsAI)
                    throw new InvalidOperationException("Diagnostic target must use the non-AI damage branch");

                target.LocalInventory = new InventoryController(profile, true);
                new VirtualEquipmentBuilder(adapter, requireCompleteEquipment).Build(profile.Inventory.Equipment, target.LocalInventory, equipment);
                armor = profile.Inventory.GetPutOnArmors().ToList();
                armorPaths = armor.Select(piece => ArmorState.SlotPath(piece.Item)).ToArray();
                health = new PlayerHealthController(profile.Health, target, target.LocalInventory, profile.Skills, true);
                target.SetHealth(health);
                if (requireCompleteEquipment)
                    EffectiveNativeLayout.InitializeArmor(target, armor);
                if (zone != null)
                {
                    collider = zone.Plate == 0 ? root.AddComponent<BodyPartCollider>() : root.AddComponent<ArmorPlateCollider>();
                    collider.BodyPartType = zone.Part;
                    collider.BodyPartColliderType = zone.Collider;
                    if (collider is ArmorPlateCollider plate)
                        plate.ArmorPlateColliderType = zone.Plate;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public ShotObservation Fire(string template)
        {
            if (disposed || !Alive)
                throw new InvalidOperationException("A shot requires a live diagnostic target");

            var damageLayout = EffectiveNativeLayout.RequireHealth(target);
            var ammo = adapter.Create(template) as Ammo
                ?? throw new NotSupportedException("Not a loaded cartridge template " + template);
            if (ammo.ProjectileCount != 1)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory | BallisticCapability.MultipleProjectiles,
                    "Contact fixture requires one projectile. Loaded count is " + ammo.ProjectileCount);

            var armorBefore = armor.Select(component => component.Repairable.Durability).ToArray();
            var matching = armor.Where(component => component.ShotMatches(zone.Collider, zone.Plate))
                .Select(component => component.Item.StringTemplateId).ToArray();
            if (zone.Plate != 0 && matching.Length == 0)
                throw new NotSupportedException("No equipped component covers the requested plate collider");

            int seed = seedSource.Next(512);
            int initialDamage = ammo.Damage;
            float pen = BallisticsCalculator.GetAmmoPenetrationPower(ammo, seed, randoms);
            var shot = new ContactShot
            {
                Ammo = ammo,
                Randoms = randoms,
                RandomSeed = seed,
                Damage = initialDamage,
                PenetrationPower = pen,
                ArmorDamage = ammo.ArmorDamagePortion,
                HittedBallisticCollider = collider,
                Direction = ShotDirection,
                IsForwardHit = true,
                FireIndex = ++shotNumber
            };
            target.SetShotStatus(collider, shot, Vector3.zero, shot.HitNormal, shot.Direction);
            var damage = new DamageInfo(EDamageType.Bullet, shot) { BodyPartColliderType = zone.Collider };
            bool stopped = damage.BlockedBy.HasValue || damage.DeflectedBy.HasValue;
            if (zone.Plate != 0 && !stopped)
                throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory | BallisticCapability.CrossColliderContinuation,
                    "Projectile passed the plate. Native continuation and underlying body contact are required");
            target.ProcessArmor(ref damage, zone);

            float applied = damageLayout.ApplyContact(target, health, zone.Part, damage);
            return new ShotObservation(initialDamage, pen, damage.Damage, applied, stopped, Alive, matching,
                armor.Select((component, index) => ObserveArmor(index, armorBefore[index])).ToArray(),
                NativeBallisticsAdapter.Parts.Select(Health).ToArray(), NativeBallisticsAdapter.Parts.Where(Destroyed).ToArray());
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            try
            {
                if (target != null)
                {
                    target.SetHealth(null);
                    target.LocalInventory = null;
                    target.Profile?.Skills.Terminate();
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
            }
        }
    }

    internal static class ArmorState
    {
        internal static string SlotPath(Item item)
        {
            var slots = new Stack<string>();
            var visited = new HashSet<Item>();
            // EFT's root addresses may refer back to the equipment owner. Follow actual slot
            // addresses only, and fail closed on a malformed attachment chain.
            for (var current = item; current?.CurrentAddress?.Container is Slot slot; current = slot.ParentItem)
            {
                if (!visited.Add(current))
                    throw new InvalidOperationException("Cycle in virtual armor slot path");
                slots.Push(slot.ID);
            }
            return string.Join("/", slots);
        }

        internal static ArmorObservation Read(ArmorComponent component, string slotPath, float before, int? contactOrder = null) =>
            new ArmorObservation(slotPath, component.Item.StringTemplateId, component.ArmorClass,
                before, component.Repairable.Durability, component.Repairable.MaxDurability, component.Repairable.TemplateDurability,
                contactOrder);
    }

    internal sealed class ShotObservation
    {
        internal readonly int AmmoDamage;
        internal readonly float Penetration, ContactDamage, HealthLoss;
        internal readonly bool Stopped, Alive;
        internal readonly string[] Matching;
        internal readonly ArmorObservation[] Armor;
        internal readonly float[] BodyHealth;
        internal readonly EBodyPart[] Destroyed;

        internal ShotObservation(int ammoDamage, float penetration, float contactDamage, float healthLoss, bool stopped, bool alive,
            string[] matching, ArmorObservation[] armor, float[] bodyHealth, EBodyPart[] destroyed)
        {
            AmmoDamage = ammoDamage;
            Penetration = penetration;
            ContactDamage = contactDamage;
            HealthLoss = healthLoss;
            Stopped = stopped;
            Alive = alive;
            Matching = matching;
            Armor = armor;
            BodyHealth = bodyHealth;
            Destroyed = destroyed;
        }
    }
}
