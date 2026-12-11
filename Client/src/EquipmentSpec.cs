using System;
using System.Collections.Generic;
using System.Text;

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
        internal string VisualKey { get; }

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
            var key = new StringBuilder();
            AppendKey(key, Slot);
            AppendKey(key, Template);
            key.Append(toggle == null ? '?' : toggle.Value ? '1' : '0').Append('[');
            foreach (var child in Children) key.Append(child?.VisualKey ?? "-");
            VisualKey = key.Append(']').ToString();
        }

        static void AppendKey(StringBuilder key, string value)
        {
            key.Append(value?.Length ?? -1).Append(':').Append(value);
        }

        internal EquipmentSpec ForArtwork()
        {
            var children = new EquipmentSpec[Children.Count];
            for (int i = 0; i < children.Length; i++) children[i] = Children[i]?.ForArtwork();
            return new EquipmentSpec(Slot, Template, toggle: Toggle, children: children);
        }

        internal static bool SameCoverage(EquipmentSpec first, EquipmentSpec second, float minimumDurability)
        {
            if (ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.VisualKey != second.VisualKey ||
                (first.Durability.GetValueOrDefault(float.PositiveInfinity) > minimumDurability) !=
                (second.Durability.GetValueOrDefault(float.PositiveInfinity) > minimumDurability)) return false;
            for (int i = 0; i < first.Children.Count; i++)
                if (!SameCoverage(first.Children[i], second.Children[i], minimumDurability)) return false;
            return true;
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
