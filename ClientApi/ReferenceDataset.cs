using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using AmmoGraph.Core;
using SPTarkov.DI.Annotations;

namespace AmmoGraph.ClientApi;

public sealed record ReferenceDataset(
    int InterfaceMajor, int InterfaceMinor, string ServerVersion, string Revision, string Language,
    string MinimumSptVersion, ReferenceLanguage[] Languages, ReferenceMetric[] Metrics, ReferenceAmmo[] Ammunition,
    ReferenceArmorPart[] Armor, ReferenceCarrier[] Carriers, ReferenceDefaults Defaults, IReadOnlyDictionary<string,string> Text);

public sealed record ReferenceLanguage(string Id, string Name);
public sealed record ReferenceMetric(string Id, string Label, string Unit, string Representation,
    string Format, int BetterDirection, bool GraphAxis);
public sealed record ReferenceStk(string State, int? Shots, int? SuccessfulRuns);
public sealed record ReferenceAmmo(string TemplateId, string VariantId, string CaliberId, string Name, string Caliber,
    string Variant, int? ProjectileCount, string? DefaultExclusionReason, bool DefaultCaliberExcluded,
    IReadOnlyDictionary<string, double?> Values, IReadOnlyDictionary<string, ReferenceStk> ReferenceShotsToKill);
public sealed record ReferenceArmorPart(string TemplateId, string Name, int ArmorClass, string MaterialId,
    string Material, double? MaximumDurability, double? BluntThroughput, string[] BodyColliders, string[] PlateColliders);
public sealed record ReferenceCarrier(string TemplateId, string Name, string? IntegratedPartId, ReferenceArmorSlot[] Slots);
public sealed record ReferenceArmorSlot(string Id, string Label, bool Locked, bool Required, string? DefaultPartId, string[] AllowedPartIds);
public sealed record ReferenceDefaults(IReadOnlyDictionary<string,string> CaliberNames, string[] ExcludedCalibers,
    string[] ExcludedTemplateIds, string[] ExcludedNameMarkers);
public sealed record ReferencePayload(string Revision, ReadOnlyMemory<byte> Body);

[Injectable(InjectionType.Singleton)]
public sealed class ReferenceDatasetService(AmmoCatalog catalog)
{
    public const int Major = 1;
    public const int Minor = 0;
    public const string MinimumSptVersion = "4.1.6";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<string, Lazy<ReferencePayload>> payloads = new(StringComparer.Ordinal);

    public ReferencePayload? Get(string requestedLanguage)
    {
        if (!catalog.Ready) return null;
        var normalized = UiText.LanguageCode(requestedLanguage);
        var language = catalog.Languages.Any(choice => choice.Code == normalized) ? normalized : "en";
        return payloads.GetOrAdd(language, selected => new Lazy<ReferencePayload>(() =>
            Encode(Project(catalog.GetSnapshot(selected), catalog.Simulation, catalog.Languages,
                catalog.CaliberNames, catalog.ExclusionRules)), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public static ReferencePayload Encode(ReferenceDataset dataset)
    {
        var withoutRevision = JsonSerializer.SerializeToUtf8Bytes(dataset with { Revision = "" }, JsonOptions);
        var revision = Convert.ToHexStringLower(SHA256.HashData(withoutRevision));
        return new(revision, JsonSerializer.SerializeToUtf8Bytes(dataset with { Revision = revision }, JsonOptions));
    }

    public static ReferenceDataset Project(AmmoSnapshot snapshot, SimulationCatalog simulation,
        IReadOnlyList<LanguageChoice> languages, IReadOnlyDictionary<string,string> caliberNames, ExclusionRules exclusions)
    {
        var text = new UiText(snapshot.Language);
        var stkKeys = snapshot.Metrics.Where(metric => ShotsToKillEvaluation.IsMetric(metric.Key)).Select(metric => metric.Key).ToArray();
        var metrics = snapshot.Metrics.Select(metric =>
        {
            bool stk = ShotsToKillEvaluation.IsMetric(metric.Key);
            return new ReferenceMetric(metric.Key, metric.Label, stk ? "shots" : metric.Unit,
                stk ? "referenceStk" : "number", stk ? "wholeShotsOrState" : "upToThreeDecimals",
                stk ? -1 : AmmoComparison.BetterDirection(metric.Key), true);
        }).ToArray();
        var ammo = snapshot.Items.OrderBy(item => item.Id, StringComparer.Ordinal).Select(item => new ReferenceAmmo(item.TemplateId, item.Id, item.CaliberId,
            item.Name, item.Caliber, item.IsPellet ? "pellet" : item.IsBuckshot ? "load" : "cartridge",
            simulation.Ammo.GetValueOrDefault(item.TemplateId)?.Projectiles, item.DefaultHiddenReason,
            DefaultExclusions.IsDefaultCaliber(item.CaliberId, exclusions), Ordered(item.Values),
            stkKeys.ToDictionary(key => key, key => ProjectStk(ShotsToKillEvaluation.Result(item, key))))).ToArray();
        var parts = simulation.Parts.Values.OrderBy(part => part.Id, StringComparer.Ordinal).Select(part =>
            new ReferenceArmorPart(part.Id, simulation.Name(part.Id, snapshot.Language), part.Class, part.Material,
                simulation.Material(part.Material, snapshot.Language), Finite(part.Maximum), Finite(part.BluntThroughput),
                part.BodyColliders, part.PlateColliders)).ToArray();
        var carriers = simulation.Carriers.Values.OrderBy(carrier => carrier.Id, StringComparer.Ordinal).Select(carrier =>
            new ReferenceCarrier(carrier.Id, simulation.Name(carrier.Id, snapshot.Language), carrier.OwnPart,
                carrier.Slots.Select(slot => new ReferenceArmorSlot(slot.Id, simulation.Label(slot.Id, snapshot.Language),
                    slot.Locked, slot.Required, slot.DefaultPart,
                    slot.AllowedParts.Order(StringComparer.Ordinal).ToArray())).ToArray())).ToArray();
        var terms = new[] { "Name", "Caliber", "Compare", "ShotsToKill", "ArmorClass", "Buckshot", "Load", "Pellet",
            "Damage", "PenetrationPower", "Airsoft", "Unused", "Configured" }.ToDictionary(key => key, key => text[key]);
        var serverVersion = typeof(ReferenceDatasetService).Assembly.GetName().Version!.ToString(3);
        return new(Major, Minor, serverVersion, "", snapshot.Language, MinimumSptVersion,
            languages.OrderBy(choice => choice.Code, StringComparer.Ordinal).Select(choice => new ReferenceLanguage(choice.Code, choice.Name)).ToArray(),
            metrics, ammo, parts, carriers, new(Ordered(caliberNames), exclusions.Calibers, exclusions.Ammo, exclusions.NameContains), terms);
    }

    private static Dictionary<string,T> Ordered<T>(IReadOnlyDictionary<string,T> values)
        => values.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary();
    private static double? Finite(float value) => float.IsFinite(value) ? value : null;

    public static ReferenceStk ProjectStk(ShotsToKillResult? result) => result?.State switch
    {
        ShotsToKillState.Success => new("success", result.Shots, result.SuccessfulRuns),
        ShotsToKillState.Capped => new("capped", null, result.SuccessfulRuns),
        ShotsToKillState.Failed => new("failed", null, result.SuccessfulRuns),
        _ => new("missing", null, null)
    };
}
