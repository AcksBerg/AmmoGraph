using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;

namespace AmmoGraph.Client
{
    public enum LocalTemplateStatus { Unavailable, Missing, Compatible, Different }

    public sealed class LocalAmmoObservation
    {
        public LocalTemplateStatus Status { get; }
        public string ClientProvenance { get; }
        public string ReferenceRevision { get; }
        public string Caliber { get; }
        public int? ProjectileCount { get; }
        public double? DamagePerProjectile { get; }
        public double? Penetration { get; }
        public double? InitialSpeed { get; }
        public double? ArmorDamage { get; }
        public IReadOnlyList<string> DifferingFields { get; }

        internal LocalAmmoObservation(LocalTemplateStatus status, string revision, AmmoTemplate ammo = null,
            IEnumerable<string> differences = null)
        {
            Status = status;
            ReferenceRevision = revision;
            ClientProvenance = "Effective client ItemFactory.ItemTemplates, EFT " + typeof(ItemFactory).Module.ModuleVersionId;
            Caliber = ammo?.Caliber;
            ProjectileCount = ammo?.ProjectileCount;
            DamagePerProjectile = ammo?.Damage;
            Penetration = ammo?.PenetrationPower;
            InitialSpeed = ammo?.InitialSpeed;
            ArmorDamage = ammo?.ArmorDamage;
            DifferingFields = SimulationRequest.Freeze(differences ?? Array.Empty<string>());
        }
    }

    public static class LocalTemplateData
    {
        static ItemTemplate Find(string template)
        {
            NativeMenuContext.RequireMainThread();
            if (template == null || template.Length != 24 || !System.Linq.Enumerable.All(template, Uri.IsHexDigit) ||
                !Singleton<ItemFactory>.Instantiated)
                return null;
            return Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(new MongoID(template), out var item) ? item : null;
        }

        public static bool Exists(string template) => Find(template) != null;

        public static LocalAmmoObservation Observe(ReferenceCatalog catalog, string template)
        {
            NativeMenuContext.RequireMainThread();
            string revision = catalog?.Data.Revision;
            if (!Singleton<ItemFactory>.Instantiated || !NativeSupported)
                return new LocalAmmoObservation(LocalTemplateStatus.Unavailable, revision);
            if (!(Find(template) is AmmoTemplate ammo))
                return new LocalAmmoObservation(LocalTemplateStatus.Missing, revision);
            var reference = catalog?.FindCartridge(template);
            if (reference == null)
                return new LocalAmmoObservation(LocalTemplateStatus.Unavailable, revision, ammo);

            var differences = ReferenceCatalog.DifferingAmmoFields(reference, ammo.Caliber, ammo.ProjectileCount,
                ammo.Damage, ammo.PenetrationPower, ammo.InitialSpeed, ammo.ArmorDamage);
            return new LocalAmmoObservation(differences.Count == 0 ? LocalTemplateStatus.Compatible : LocalTemplateStatus.Different,
                revision, ammo, differences);
        }

        internal static bool NativeSupported => typeof(Player).Module.ModuleVersionId == EftBindings.VerifiedModule;
    }
}
