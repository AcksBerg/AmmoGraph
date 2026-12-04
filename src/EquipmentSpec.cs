using System;
using System.Collections.Generic;

namespace AmmoGraph.Client
{
    public sealed class EquipmentSpec
    {
        public string Slot { get; }
        public string Template { get; }
        public IReadOnlyList<EquipmentSpec> Children { get; }
        public float? Durability { get; }
        public float? MaxDurability { get; }
        public bool? Toggle { get; }
        public float? OriginalMaxDurability { get; }
        public RepairBuffSpec RepairBuff { get; }

        public EquipmentSpec(string slot, string template, float? durability = null, float? maxDurability = null,
            bool? toggle = null, params EquipmentSpec[] children)
            : this(slot, template, durability, maxDurability, toggle, null, null, children) { }

        [Newtonsoft.Json.JsonConstructor]
        public EquipmentSpec(string slot, string template, float? durability, float? maxDurability,
            bool? toggle, float? originalMaxDurability, RepairBuffSpec repairBuff, IEnumerable<EquipmentSpec> children)
        {
            Slot = slot;
            Template = template;
            Durability = durability;
            MaxDurability = maxDurability;
            Toggle = toggle;
            OriginalMaxDurability = originalMaxDurability;
            RepairBuff = repairBuff;
            Children = SimulationRequest.Freeze(children ?? Array.Empty<EquipmentSpec>());
        }
    }

    public sealed class RepairBuffSpec
    {
        public string Rarity { get; }
        public double DamageMultiplier { get; }
        public double ThresholdDurability { get; }

        public RepairBuffSpec(string rarity, double damageMultiplier, double thresholdDurability)
        {
            Rarity = rarity;
            DamageMultiplier = damageMultiplier;
            ThresholdDurability = thresholdDurability;
        }
    }

}
