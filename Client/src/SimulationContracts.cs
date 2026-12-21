using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace AmmoGraph.Client
{
    public enum ImpactApproach { Front, Rear, Left, Right, Above }
    public enum TargetSelectionKind { Legacy, Precise }
    public enum SimulationStatus { Completed, Unsupported, Failed, Cancelled, ContextLost }
    public enum ProjectileDisposition { Unselected, Miss, Contact, TargetAlreadyDead }

    public readonly struct TargetPoint
    {
        [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public float X { get; }
        [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public float Y { get; }
        [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public float Z { get; }

        [Newtonsoft.Json.JsonConstructor]
        public TargetPoint(float x, float y, float z) { X = x; Y = y; Z = z; }

        internal bool Finite => IsFinite(X) && IsFinite(Y) && IsFinite(Z);
        internal double LengthSquared => (double)X * X + (double)Y * Y + (double)Z * Z;
        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public sealed class PreciseTargetSelection
    {
        public const int CurrentVersion = 1;

        public int Version { get; }
        public string Pose { get; }
        public string GeometryDigest { get; }
        public TargetPoint RayOrigin { get; }
        public TargetPoint RayDirection { get; }
        public string FirstBodyShape { get; }
        public TargetPoint BodyLocalPoint { get; }
        public TargetPoint MarkerAnchor { get; }
        public string EquipmentRevision { get; }

        [Newtonsoft.Json.JsonConstructor]
        public PreciseTargetSelection(int version, string pose, string geometryDigest,
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] TargetPoint rayOrigin,
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] TargetPoint rayDirection,
            string firstBodyShape,
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] TargetPoint bodyLocalPoint,
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] TargetPoint markerAnchor,
            string equipmentRevision)
        {
            Version = version;
            Pose = pose;
            GeometryDigest = geometryDigest;
            RayOrigin = rayOrigin;
            RayDirection = rayDirection;
            FirstBodyShape = firstBodyShape;
            BodyLocalPoint = bodyLocalPoint;
            MarkerAnchor = markerAnchor;
            EquipmentRevision = equipmentRevision;
        }

        internal bool WellFormed => Version == CurrentVersion && !string.IsNullOrWhiteSpace(Pose) && Pose.Length <= 256 &&
            IsDigest(GeometryDigest) && IsDigest(EquipmentRevision) && !string.IsNullOrWhiteSpace(FirstBodyShape) &&
            FirstBodyShape.Length <= 2048 && RayOrigin.Finite && RayOrigin.LengthSquared <= 625 && RayDirection.Finite &&
            Math.Abs(RayDirection.LengthSquared - 1) <= 0.0001 && BodyLocalPoint.Finite && MarkerAnchor.Finite;

        static bool IsDigest(string value) => value != null && value.Length == 64 &&
            value.All(character => character >= '0' && character <= '9' || character >= 'a' && character <= 'f');

        internal static string VisualRevision(IEnumerable<EquipmentSpec> equipment) => Digest(string.Concat(
            equipment.OrderBy(item => item.Slot, StringComparer.Ordinal).Select(item => item.VisualKey)));

        internal static string Digest(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }
    }

    public sealed class SimulationRequest
    {
        public const int MagazineRuns = 10; // Default for existing requests and diagnostic fixtures.
        public const int MinimumMagazineRuns = 10;
        public const int MaximumMagazineRuns = 100;
        public IReadOnlyList<string> FiringOrder { get; }
        public IReadOnlyList<EquipmentSpec> Equipment { get; }
        public string HitZone { get; }
        public ImpactApproach Approach { get; }
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public TargetSelectionKind TargetKind { get; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public PreciseTargetSelection PreciseTarget { get; }
        public double PelletHitPercent { get; }
        public int Seed { get; }
        public string MagazineTemplate { get; }
        public MagazinePattern EditorPattern { get; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public NativeMagazinePattern NativePattern { get; }
        public int? ImportedMagazineCapacity { get; }
        public int RunCount { get; }

        public SimulationRequest(IEnumerable<string> firingOrder, IEnumerable<EquipmentSpec> equipment,
            string hitZone, ImpactApproach approach = ImpactApproach.Front, double pelletHitPercent = 100, int seed = 12345,
            string magazineTemplate = null)
            : this(firingOrder, equipment, hitZone, approach, pelletHitPercent, seed, magazineTemplate, null, null)
        {
        }

        public SimulationRequest(IEnumerable<string> firingOrder, IEnumerable<EquipmentSpec> equipment,
            string hitZone, ImpactApproach approach, double pelletHitPercent, int seed, string magazineTemplate,
            MagazinePattern editorPattern, int? importedMagazineCapacity)
            : this(firingOrder, equipment, hitZone, approach, pelletHitPercent, seed, magazineTemplate, editorPattern,
                importedMagazineCapacity, null) { }

        public SimulationRequest(IEnumerable<string> firingOrder, IEnumerable<EquipmentSpec> equipment,
            string hitZone, ImpactApproach approach, double pelletHitPercent, int seed, string magazineTemplate,
            MagazinePattern editorPattern, int? importedMagazineCapacity, NativeMagazinePattern nativePattern)
            : this(firingOrder, equipment, hitZone, approach, pelletHitPercent, seed, magazineTemplate, editorPattern,
                importedMagazineCapacity, nativePattern, TargetSelectionKind.Legacy, null) { }

        public SimulationRequest(IEnumerable<string> firingOrder, IEnumerable<EquipmentSpec> equipment,
            string hitZone, ImpactApproach approach, double pelletHitPercent, int seed, string magazineTemplate,
            MagazinePattern editorPattern, int? importedMagazineCapacity, NativeMagazinePattern nativePattern,
            TargetSelectionKind targetKind, PreciseTargetSelection preciseTarget)
            : this(firingOrder, equipment, hitZone, approach, pelletHitPercent, seed, magazineTemplate, editorPattern,
                importedMagazineCapacity, nativePattern, targetKind, preciseTarget, null) { }

        [Newtonsoft.Json.JsonConstructor]
        public SimulationRequest(IEnumerable<string> firingOrder, IEnumerable<EquipmentSpec> equipment,
            string hitZone, ImpactApproach approach, double pelletHitPercent, int seed, string magazineTemplate,
            MagazinePattern editorPattern, int? importedMagazineCapacity, NativeMagazinePattern nativePattern,
            TargetSelectionKind targetKind, PreciseTargetSelection preciseTarget, int? runCount)
        {
            RunCount = runCount ?? MagazineRuns;
            if (RunCount < MinimumMagazineRuns || RunCount > MaximumMagazineRuns)
                throw new ArgumentOutOfRangeException(nameof(runCount), "Trial count must be between 10 and 100.");
            FiringOrder = Freeze(firingOrder);
            Equipment = Freeze(equipment);
            HitZone = hitZone;
            Approach = approach;
            TargetKind = targetKind;
            PreciseTarget = preciseTarget;
            PelletHitPercent = pelletHitPercent;
            Seed = seed;
            MagazineTemplate = magazineTemplate;
            EditorPattern = editorPattern;
            NativePattern = nativePattern;
            ImportedMagazineCapacity = importedMagazineCapacity;
        }

        public SimulationRequest WithRunCount(int runCount) => runCount == RunCount ? this :
            new SimulationRequest(FiringOrder, Equipment, HitZone, Approach, PelletHitPercent, Seed, MagazineTemplate,
                EditorPattern, ImportedMagazineCapacity, NativePattern, TargetKind, PreciseTarget, runCount);

        internal bool TargetWellFormed => TargetKind == TargetSelectionKind.Legacy && PreciseTarget == null ||
            TargetKind == TargetSelectionKind.Precise && !string.IsNullOrWhiteSpace(HitZone) && PreciseTarget?.WellFormed == true;

        internal bool TargetMatchesEquipment => TargetKind != TargetSelectionKind.Precise ||
            PreciseTarget != null && Equipment.All(item => item != null) &&
            PreciseTarget.EquipmentRevision == PreciseTargetSelection.VisualRevision(Equipment);

        internal static IReadOnlyList<T> Freeze<T>(IEnumerable<T> values) =>
            Array.AsReadOnly((values ?? throw new ArgumentNullException(nameof(values))).ToArray());
    }

    public interface IBallisticsAdapter : IDisposable
    {
        string Identity { get; }
        IReadOnlyList<HitZoneDescriptor> GetHitZones();
        ISimulationExecution Start(SimulationRequest request, CancellationToken cancellation = default);
    }

    public interface ISimulationExecution : IDisposable
    {
        bool Advance(double budgetMilliseconds = 2);
        int FinishedRuns { get; }
        SimulationResult Result { get; }
    }

    public sealed class HitZoneDescriptor
    {
        public string Id { get; }
        public string BodyPart { get; }
        public string BodyCollider { get; }
        public IReadOnlyList<string> PlateCollidersForBodyPart { get; }

        internal HitZoneDescriptor(string id, string bodyPart, string bodyCollider, IEnumerable<string> plates)
        {
            Id = id;
            BodyPart = bodyPart;
            BodyCollider = bodyCollider;
            PlateCollidersForBodyPart = SimulationRequest.Freeze(plates);
        }
    }

    public sealed class BodyHealth
    {
        public string Part { get; }
        public float Current { get; }
        public bool Destroyed { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal BodyHealth(string part, float current, bool destroyed)
        {
            Part = part;
            Current = current;
            Destroyed = destroyed;
        }
    }

    public sealed class ArmorObservation
    {
        public string SlotPath { get; }
        public string Template { get; }
        public int ArmorClass { get; }
        public float Before { get; }
        public float After { get; }
        public float Max { get; }
        public float OriginalMax { get; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? ContactOrder { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal ArmorObservation(string slotPath, string template, int armorClass, float before, float after, float max,
            float originalMax, int? contactOrder = null)
        {
            SlotPath = slotPath;
            Template = template;
            ArmorClass = armorClass;
            Before = before;
            After = after;
            Max = max;
            OriginalMax = originalMax;
            ContactOrder = contactOrder;
        }
    }

    public sealed class ImpactObservation
    {
        public int Projectile { get; }
        public int Parent { get; }
        public int Root { get; }
        public string BodyPart { get; }
        public string BodyCollider { get; }
        public string PlateCollider { get; }
        public float PenetrationPower { get; }
        public float IncomingDamage { get; }
        public float AppliedHealthLoss { get; }
        public bool Applied { get; }
        public bool Forward { get; }
        public bool Stopped { get; }
        public bool Blunt { get; }
        public IReadOnlyList<ArmorObservation> Armor { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal ImpactObservation(int projectile, int parent, int root, [Newtonsoft.Json.JsonProperty("BodyPart")] string part,
            [Newtonsoft.Json.JsonProperty("BodyCollider")] string collider, [Newtonsoft.Json.JsonProperty("PlateCollider")] string plate,
            [Newtonsoft.Json.JsonProperty("PenetrationPower")] float penetration, [Newtonsoft.Json.JsonProperty("IncomingDamage")] float damage,
            [Newtonsoft.Json.JsonProperty("AppliedHealthLoss")] float healthLoss, bool applied, bool forward, bool stopped, bool blunt,
            IEnumerable<ArmorObservation> armor)
        {
            Projectile = projectile;
            Parent = parent;
            Root = root;
            BodyPart = part;
            BodyCollider = collider;
            PlateCollider = plate;
            PenetrationPower = penetration;
            IncomingDamage = damage;
            AppliedHealthLoss = healthLoss;
            Applied = applied;
            Forward = forward;
            Stopped = stopped;
            Blunt = blunt;
            Armor = SimulationRequest.Freeze(armor);
        }
    }

    public sealed class ProjectileObservation
    {
        public int Id { get; }
        public int Parent { get; }
        public int Root { get; }
        public bool Fragment { get; }
        public ProjectileDisposition Disposition { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal ProjectileObservation(int id, int parent, int root, bool fragment, ProjectileDisposition disposition)
        {
            Id = id;
            Parent = parent;
            Root = root;
            Fragment = fragment;
            Disposition = disposition;
        }
    }

    public sealed class CartridgeResult
    {
        public int Index { get; }
        public string Template { get; }
        public int LoadedDamage { get; }
        public float HealthBefore { get; }
        public float HealthAfter { get; }
        public float ImmediateDamage => HealthBefore - HealthAfter;
        public float BluntDamage => Impacts.Where(hit => hit.Blunt).Sum(hit => hit.AppliedHealthLoss);
        public bool Alive { get; }
        public bool? Penetrated
        {
            get
            {
                var bodyContacts = Impacts.Where(hit => hit.Applied).ToArray();
                return bodyContacts.Length == 0 ? (bool?)null :
                    bodyContacts.Any(hit => !hit.Stopped && hit.PlateCollider == null);
            }
        }
        public int ReleasedProjectiles { get; }
        public int ChildProjectiles { get; }
        public int FragmentChildren { get; }
        public IReadOnlyList<BodyHealth> Body { get; }
        public IReadOnlyList<ArmorObservation> Armor { get; }
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<ProjectileObservation> Roots { get; }
        public IReadOnlyList<ProjectileObservation> Projectiles { get; }
        public IReadOnlyList<ImpactObservation> Impacts { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal CartridgeResult(int index, string template, int loadedDamage,
            [Newtonsoft.Json.JsonProperty("HealthBefore")] float before, [Newtonsoft.Json.JsonProperty("HealthAfter")] float after, bool alive,
            [Newtonsoft.Json.JsonProperty("ReleasedProjectiles")] int released, [Newtonsoft.Json.JsonProperty("ChildProjectiles")] int children,
            [Newtonsoft.Json.JsonProperty("FragmentChildren")] int fragments, IEnumerable<BodyHealth> body, IEnumerable<ArmorObservation> armor,
            IEnumerable<ProjectileObservation> projectiles, IEnumerable<ImpactObservation> impacts)
        {
            Index = index;
            Template = template;
            LoadedDamage = loadedDamage;
            HealthBefore = before;
            HealthAfter = after;
            Alive = alive;
            ReleasedProjectiles = released;
            ChildProjectiles = children;
            FragmentChildren = fragments;
            Body = SimulationRequest.Freeze(body);
            Armor = SimulationRequest.Freeze(armor);
            Projectiles = SimulationRequest.Freeze(projectiles);
            Roots = SimulationRequest.Freeze(Projectiles.Where(projectile => projectile.Parent == 0));
            Impacts = SimulationRequest.Freeze(impacts);
        }
    }

    public sealed class MagazineResult
    {
        public int Index { get; }
        public int Seed { get; }
        public SimulationStatus Status { get; }
        public string Detail { get; }
        public IReadOnlyList<CartridgeResult> Cartridges { get; }
        public int? DeathShot { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal MagazineResult(int index, int seed, SimulationStatus status, string detail, IEnumerable<CartridgeResult> cartridges)
        {
            Index = index;
            Seed = seed;
            Status = status;
            Detail = detail;
            Cartridges = SimulationRequest.Freeze(cartridges);
            DeathShot = Cartridges.FirstOrDefault(cartridge => !cartridge.Alive)?.Index;
        }
    }

    public sealed class CartridgeStatistics
    {
        public int Index { get; }
        public int Samples { get; }
        public double MeanDamage { get; }
        public double MeanCumulativeDamage { get; }
        public double MeanBluntDamage { get; }
        public int PenetrationSamples { get; }
        public double? PenetrationPercent { get; }

        internal CartridgeStatistics(int index, IReadOnlyList<MagazineResult> runs)
        {
            Index = index;
            var samples = runs.Where(run => run.Cartridges.Count >= index).Select(run => run.Cartridges).ToArray();
            Samples = samples.Length;
            MeanDamage = samples.Average(shots => shots[index - 1].ImmediateDamage);
            MeanCumulativeDamage = samples.Average(shots => shots[0].HealthBefore - shots[index - 1].HealthAfter);
            MeanBluntDamage = samples.Average(shots => shots[index - 1].BluntDamage);
            var penetration = samples.Select(shots => shots[index - 1].Penetrated).Where(value => value.HasValue).ToArray();
            PenetrationSamples = penetration.Length;
            PenetrationPercent = penetration.Length == 0 ? (double?)null : 100d * penetration.Count(value => value == true) / penetration.Length;
        }
    }

    public sealed class SimulationResult
    {
        public int SchemaVersion => 1;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool MeasuredImpactHealthLoss { get; }
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool MeasuredArmorContacts { get; }
        public string Adapter { get; }
        public string LoadedDataProvenance { get; }
        public string ReferencePose { get; }
        public IReadOnlyList<string> Assumptions { get; }
        public SimulationRequest Request { get; }
        public SimulationStatus Status { get; }
        public string Detail { get; }
        public IReadOnlyList<MagazineResult> Runs { get; }
        [Newtonsoft.Json.JsonIgnore]
        public IReadOnlyList<CartridgeStatistics> Cartridges { get; }
        public int SuccessfulKills { get; }
        public int SurvivingTargets { get; }
        public double? KillPercent { get; }
        public double? MeanDeathShot { get; }
        public int? MinimumDeathShot { get; }
        public int? MaximumDeathShot { get; }

        [Newtonsoft.Json.JsonConstructor]
        internal SimulationResult(string adapter, [Newtonsoft.Json.JsonProperty("LoadedDataProvenance")] string provenance,
            [Newtonsoft.Json.JsonProperty("ReferencePose")] string pose, IEnumerable<string> assumptions,
            SimulationRequest request, SimulationStatus status, string detail,
            [Newtonsoft.Json.JsonProperty("Runs")] IEnumerable<MagazineResult> outcomes, bool measuredImpactHealthLoss = false,
            bool measuredArmorContacts = false)
        {
            Adapter = adapter;
            LoadedDataProvenance = provenance;
            ReferencePose = pose;
            Assumptions = SimulationRequest.Freeze(assumptions);
            Request = request;
            Status = status;
            MeasuredImpactHealthLoss = measuredImpactHealthLoss;
            MeasuredArmorContacts = measuredArmorContacts;
            Detail = detail;
            Runs = SimulationRequest.Freeze(outcomes);
            var finished = Runs.Where(run => run.Status == SimulationStatus.Completed).ToArray();
            var deaths = finished.Where(run => run.DeathShot.HasValue).Select(run => run.DeathShot.Value).ToArray();
            SuccessfulKills = deaths.Length;
            SurvivingTargets = finished.Length - deaths.Length;
            bool complete = status == SimulationStatus.Completed && Runs.Count == request.RunCount && finished.Length == request.RunCount;
            KillPercent = complete ? 100d * SuccessfulKills / request.RunCount : (double?)null;
            MeanDeathShot = complete && deaths.Length > 0 ? deaths.Average() : (double?)null;
            MinimumDeathShot = complete && deaths.Length > 0 ? deaths.Min() : (int?)null;
            MaximumDeathShot = complete && deaths.Length > 0 ? deaths.Max() : (int?)null;
            int last = Runs.Select(run => run.Cartridges.Count).DefaultIfEmpty().Max();
            Cartridges = SimulationRequest.Freeze(Enumerable.Range(1, last).Select(index => new CartridgeStatistics(index, Runs)));
        }
    }

    internal static class PelletHitPolicy
    {
        internal static int Count(int projectiles, double percentage, Random random)
        {
            if (projectiles == 1 || percentage <= 100d / projectiles)
                return 1;
            if (percentage >= 100)
                return projectiles;
            int hits = 1;
            double chance = (projectiles * percentage / 100 - 1) / (projectiles - 1);
            for (int pellet = 1; pellet < projectiles; pellet++)
                if (random.NextDouble() < chance)
                    hits++;
            return hits;
        }
    }
}
