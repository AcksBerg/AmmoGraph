using System.Collections.ObjectModel;
using Newtonsoft.Json;

namespace AmmoGraph.Client
{
    // Wire values published by AmmoGraph's v1 reference endpoint. JSON property names are
    // case insensitive for reading. The DTOs contain no native identity or session fields.
    public sealed class ReferenceDataset
    {
        [JsonProperty] public int InterfaceMajor { get; private set; }
        [JsonProperty] public int InterfaceMinor { get; private set; }
        [JsonProperty] public string ServerVersion { get; private set; }
        [JsonProperty] public string MinimumSptVersion { get; private set; }
        [JsonProperty] public string Revision { get; private set; }
        [JsonProperty] public string Language { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceLanguage> Languages { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceMetric> Metrics { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceAmmo> Ammunition { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceArmorPart> Armor { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceCarrier> Carriers { get; private set; }
        [JsonProperty] public ReferenceDefaults Defaults { get; private set; }
        [JsonProperty] public ReadOnlyDictionary<string,string> Text { get; private set; }
    }

    public sealed class ReferenceLanguage
    {
        [JsonProperty] public string Id { get; private set; }
        [JsonProperty] public string Name { get; private set; }
    }

    public sealed class ReferenceMetric
    {
        [JsonProperty] public string Id { get; private set; }
        [JsonProperty] public string Label { get; private set; }
        [JsonProperty] public string Unit { get; private set; }
        [JsonProperty] public string Representation { get; private set; }
        [JsonProperty] public string Format { get; private set; }
        [JsonProperty] public int BetterDirection { get; private set; }
        [JsonProperty] public bool GraphAxis { get; private set; }
    }

    public sealed class ReferenceAmmo
    {
        [JsonProperty] public string TemplateId { get; private set; }
        [JsonProperty] public string VariantId { get; private set; }
        [JsonProperty] public string CaliberId { get; private set; }
        [JsonProperty] public string Name { get; private set; }
        [JsonProperty] public string Caliber { get; private set; }
        [JsonProperty] public string Variant { get; private set; }
        [JsonProperty] public int? ProjectileCount { get; private set; }
        [JsonProperty] public string DefaultExclusionReason { get; private set; }
        [JsonProperty] public bool DefaultCaliberExcluded { get; private set; }
        [JsonProperty] public ReadOnlyDictionary<string,double?> Values { get; private set; }
        [JsonProperty] public ReadOnlyDictionary<string,ReferenceStk> ReferenceShotsToKill { get; private set; }
    }

    public sealed class ReferenceStk
    {
        [JsonProperty] public string State { get; private set; }
        [JsonProperty] public int? Shots { get; private set; }
        [JsonProperty] public int? SuccessfulRuns { get; private set; }
    }

    public sealed class ReferenceArmorPart
    {
        [JsonProperty] public string TemplateId { get; private set; }
        [JsonProperty] public string Name { get; private set; }
        [JsonProperty] public int ArmorClass { get; private set; }
        [JsonProperty] public string MaterialId { get; private set; }
        [JsonProperty] public string Material { get; private set; }
        [JsonProperty] public double? MaximumDurability { get; private set; }
        [JsonProperty] public double? BluntThroughput { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> BodyColliders { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> PlateColliders { get; private set; }
    }

    public sealed class ReferenceCarrier
    {
        [JsonProperty] public string TemplateId { get; private set; }
        [JsonProperty] public string Name { get; private set; }
        [JsonProperty] public string IntegratedPartId { get; private set; }
        [JsonProperty] public ReadOnlyCollection<ReferenceArmorSlot> Slots { get; private set; }
    }

    public sealed class ReferenceArmorSlot
    {
        [JsonProperty] public string Id { get; private set; }
        [JsonProperty] public string Label { get; private set; }
        [JsonProperty] public bool Locked { get; private set; }
        [JsonProperty] public bool Required { get; private set; }
        [JsonProperty] public string DefaultPartId { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> AllowedPartIds { get; private set; }
    }

    public sealed class ReferenceDefaults
    {
        [JsonProperty] public ReadOnlyDictionary<string,string> CaliberNames { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> ExcludedCalibers { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> ExcludedTemplateIds { get; private set; }
        [JsonProperty] public ReadOnlyCollection<string> ExcludedNameMarkers { get; private set; }
    }
}
