using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace AmmoGraph.Client
{
    public sealed class MagazineImport
    {
        public string Template { get; }
        public int Capacity { get; }
        public IReadOnlyList<string> FiringOrder { get; }

        public MagazineImport(string template, int capacity, IEnumerable<string> firingOrder)
        {
            if (string.IsNullOrWhiteSpace(template) || capacity < 1)
                throw new ArgumentException("A detached magazine import requires a physical template and positive capacity");
            Template = template;
            Capacity = capacity;
            FiringOrder = SimulationRequest.Freeze(firingOrder);
        }
    }

    public sealed class CartridgeGroup
    {
        public string Template { get; }
        public int Count { get; }

        [JsonConstructor]
        public CartridgeGroup(string template, int count) { Template = template; Count = count; }
    }

    public sealed class MagazinePattern
    {
        public IReadOnlyList<CartridgeGroup> Start { get; }
        public IReadOnlyList<CartridgeGroup> Middle { get; }
        public IReadOnlyList<CartridgeGroup> End { get; }
        public int Loaded { get; }

        [JsonConstructor]
        public MagazinePattern(IEnumerable<CartridgeGroup> start, IEnumerable<CartridgeGroup> middle,
            IEnumerable<CartridgeGroup> end, int loaded)
        {
            Start = SimulationRequest.Freeze(start ?? Array.Empty<CartridgeGroup>());
            Middle = SimulationRequest.Freeze(middle ?? Array.Empty<CartridgeGroup>());
            End = SimulationRequest.Freeze(end ?? Array.Empty<CartridgeGroup>());
            Loaded = loaded;
        }

        public IReadOnlyList<string> Expand()
        {
            if (!EditorDraft.TryExpand(this, out var order))
                throw new ArgumentException("Magazine pattern has unresolved slots or counts");
            return order.AsReadOnly();
        }
    }

    internal static class EditorDraft
    {
        // Bounds the number of characters/data allocated by a single editing gesture.
        // Existing imported or historical sequences are not truncated by the editor.
        internal const int MaximumGeneratedRounds = 65536;
        internal static SimulationRequest Empty => new SimulationRequest(Array.Empty<string>(), Array.Empty<EquipmentSpec>(), null);

        internal static SimulationRequest WithEquipment(SimulationRequest draft, IReadOnlyList<EquipmentSpec> equipment) =>
            new SimulationRequest(draft.FiringOrder, equipment, draft.HitZone, draft.Approach, draft.PelletHitPercent,
                draft.Seed, draft.MagazineTemplate, draft.EditorPattern, draft.ImportedMagazineCapacity);

        internal static SimulationRequest WithTarget(SimulationRequest draft, string zone, ImpactApproach approach, double percent) =>
            new SimulationRequest(draft.FiringOrder, draft.Equipment, zone, approach, percent,
                draft.Seed, draft.MagazineTemplate, draft.EditorPattern, draft.ImportedMagazineCapacity);

        internal static SimulationRequest WithMagazine(SimulationRequest draft, IEnumerable<string> order, string template,
            MagazinePattern pattern = null, int? capacity = null) =>
            new SimulationRequest(order, draft.Equipment, draft.HitZone, draft.Approach, draft.PelletHitPercent,
                draft.Seed, template, pattern, capacity);

        internal static SimulationRequest Import(SimulationRequest draft, MagazineImport magazine) =>
            WithMagazine(draft ?? Empty, magazine.FiringOrder, magazine.Template, capacity: magazine.Capacity);

        internal static SimulationRequest ApplyPattern(SimulationRequest draft, MagazinePattern pattern)
        {
            // An incomplete draft keeps the pattern the user entered and has no executable sequence.
            TryExpand(pattern, out var order);
            return WithMagazine(draft, order, draft.MagazineTemplate, pattern, draft.ImportedMagazineCapacity);
        }

        internal static IEnumerable<string> ConfiguredCartridges(SimulationRequest draft)
        {
            var pattern = draft.EditorPattern;
            return pattern == null ? draft.FiringOrder : draft.FiringOrder.Concat(
                pattern.Start.Concat(pattern.Middle).Concat(pattern.End).Select(group => group.Template));
        }

        internal static SimulationRequest ForCaliber(SimulationRequest draft, bool keepMagazine, Func<string, bool> acceptsCartridge)
        {
            bool keepLoad = ConfiguredCartridges(draft).All(acceptsCartridge);
            if (keepMagazine && keepLoad) return draft;
            return WithMagazine(draft, keepLoad ? draft.FiringOrder : Array.Empty<string>(),
                keepMagazine ? draft.MagazineTemplate : null, keepLoad ? draft.EditorPattern : null,
                keepMagazine ? draft.ImportedMagazineCapacity : null);
        }

        internal static bool TryExpand(MagazinePattern pattern, out List<string> order)
        {
            order = new List<string>();
            if (pattern == null || pattern.Loaded < 0 || pattern.Loaded > MaximumGeneratedRounds)
                return false;
            if (pattern.Start.Concat(pattern.Middle).Concat(pattern.End).Any(group =>
                group == null || string.IsNullOrWhiteSpace(group.Template) || group.Count < 1 || group.Count > MaximumGeneratedRounds))
                return false;
            long fixedCount = pattern.Start.Concat(pattern.End).Sum(group => (long)group.Count);
            if (fixedCount > pattern.Loaded || fixedCount < pattern.Loaded && pattern.Middle.Count == 0)
                return false;
            foreach (var group in pattern.Start)
                order.AddRange(Enumerable.Repeat(group.Template, group.Count));
            int remaining = pattern.Loaded - (int)fixedCount;
            while (remaining > 0)
                foreach (var group in pattern.Middle)
                {
                    if (remaining == 0) break;
                    int count = Math.Min(remaining, group.Count);
                    order.AddRange(Enumerable.Repeat(group.Template, count));
                    remaining -= count;
                }
            foreach (var group in pattern.End)
                order.AddRange(Enumerable.Repeat(group.Template, group.Count));
            return true;
        }

        internal static string CartridgeId(string id) =>
            id != null && id.EndsWith(":pellet", StringComparison.Ordinal) ? id.Substring(0, id.Length - 7) : id;

        internal static List<CartridgeGroup> Groups(IEnumerable<string> order)
        {
            var groups = new List<CartridgeGroup>();
            foreach (string cartridge in order)
            {
                int last = groups.Count - 1;
                if (last >= 0 && groups[last].Template == cartridge)
                    groups[last] = new CartridgeGroup(cartridge, groups[last].Count + 1);
                else
                    groups.Add(new CartridgeGroup(cartridge, 1));
            }
            return groups;
        }

        internal static EquipmentSpec At(IReadOnlyList<EquipmentSpec> roots, IReadOnlyList<string> path)
        {
            EquipmentSpec current = null;
            foreach (string segment in path)
            {
                current = roots.FirstOrDefault(piece => piece.Slot == segment);
                if (current == null)
                    return null;
                roots = current.Children;
            }
            return current;
        }

        internal static EquipmentSpec WithCondition(EquipmentSpec piece, float current, float maximum)
        {
            if (!piece.OriginalMaxDurability.HasValue || !(current >= 0 && current <= maximum &&
                maximum <= piece.OriginalMaxDurability.Value))
                throw new ArgumentOutOfRangeException(nameof(current), "Condition must be inside the loaded template maximum");
            return new EquipmentSpec(piece.Slot, piece.Template, current, maximum, piece.Toggle,
                piece.OriginalMaxDurability, piece.RepairBuff, piece.Children);
        }

        internal static EquipmentSpec WithToggle(EquipmentSpec piece, bool value) =>
            new EquipmentSpec(piece.Slot, piece.Template, piece.Durability, piece.MaxDurability,
                value, piece.OriginalMaxDurability, piece.RepairBuff, piece.Children);

        internal static EquipmentSpec[] Replace(IReadOnlyList<EquipmentSpec> siblings, IReadOnlyList<string> path, EquipmentSpec replacement) =>
            Replace(siblings, path, replacement, 0);

        static EquipmentSpec[] Replace(IReadOnlyList<EquipmentSpec> siblings, IReadOnlyList<string> path, EquipmentSpec replacement, int index)
        {
            var result = siblings.ToList();
            int found = result.FindIndex(piece => piece.Slot == path[index]);
            if (index + 1 == path.Count)
            {
                if (replacement != null && replacement.Slot != path[index])
                    throw new ArgumentException("The selected slot and equipment value must match");
                if (found >= 0 && replacement != null) result[found] = replacement;
                else if (found >= 0) result.RemoveAt(found);
                else if (replacement != null) result.Add(replacement);
            }
            else
            {
                if (found < 0) throw new ArgumentException("The attachment parent is missing");
                var parent = result[found];
                result[found] = new EquipmentSpec(parent.Slot, parent.Template, parent.Durability, parent.MaxDurability,
                    parent.Toggle, parent.OriginalMaxDurability, parent.RepairBuff, Replace(parent.Children, path, replacement, index + 1));
            }
            return result.ToArray();
        }
    }
}
