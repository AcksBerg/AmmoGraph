using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Builds;
using EFT.InventoryLogic;

namespace AmmoGraph.Client
{
    internal sealed class NativeMagazinePresetImport
    {
        internal readonly string Name, Id;
        readonly string caliber;
        internal string Caliber => caliber;
        internal readonly CartridgeGroup[] Cells;
        internal readonly int Bottom, Top;

        NativeMagazinePresetImport(MagPreset source)
        {
            Id = source.Id.ToString();
            Name = string.IsNullOrWhiteSpace(source.Name) ? Id : source.Name;
            caliber = source.Caliber;
            Bottom = source.BottomCount;
            Top = source.TopCount;
            Cells = source.Items?.Select(item => item == null ? null :
                new CartridgeGroup(item.TemplateId.ToString(), item.Count)).ToArray() ?? Array.Empty<CartridgeGroup>();
        }

        internal static NativeMagazinePresetImport[] Snapshot(IEftSession session)
        {
            NativeMenuContext.RequireMainThread();
            return session?.MagBuildsStorage?.Presets?.Where(preset => preset != null)
                .Select(preset => new NativeMagazinePresetImport(preset)).ToArray() ?? Array.Empty<NativeMagazinePresetImport>();
        }

        internal NativeMagazinePattern Pattern() => new NativeMagazinePattern(Cells, Top, Bottom);

        static MagPreset DetachedPreset(NativeMagazinePattern pattern)
        {
            var preset = new MagPreset(new MongoID(NativeBallisticsAdapter.FreshId()), "AmmoGraph");
            preset.TopCount = pattern.TopCount;
            preset.BottomCount = pattern.BottomCount;
            if (preset.TopCount != pattern.TopCount || preset.BottomCount != pattern.BottomCount)
                throw Invalid("Editor.PresetIncompatible");
            return preset;
        }

        internal static bool CanMove(NativeMagazinePattern pattern, int index, bool up) => up
            ? (index < 4 || pattern.TopCount == 0) && (pattern.BottomCount != 0 || index != 0 || pattern.LoopLength > 1)
            : (index > 0 || pattern.BottomCount == 0) && (pattern.TopCount != 0 || index != 4 || pattern.LoopLength > 1);

        internal static NativeMagazinePattern Move(NativeMagazinePattern pattern, int index, bool up)
        {
            if (!CanMove(pattern, index, up)) return pattern;
            var preset = DetachedPreset(pattern);
            var cells = pattern.Cells.ToArray();
            if (up && index == pattern.TopStart - 1) preset.TopCount++;
            else if (up && index == pattern.BottomCount - 1) preset.BottomCount--;
            else if (!up && index == pattern.TopStart) preset.TopCount--;
            else if (!up && index == pattern.BottomCount) preset.BottomCount++;
            else
            {
                int next = index + (up ? 1 : -1);
                var previous = cells[index];
                cells[index] = cells[next];
                cells[next] = previous;
            }
            return new NativeMagazinePattern(cells, preset.TopCount, preset.BottomCount);
        }

        // EFT stores the repeating cells in loading priority, while its stock window displays
        // them in the reverse order. Show priority top-to-bottom without changing saved preset cells.
        internal static int DisplayIndex(NativeMagazinePattern pattern, int visualIndex) =>
            pattern.Section(visualIndex) == 1 ? pattern.BottomCount + pattern.TopStart - 1 - visualIndex : visualIndex;

        static NativeMagazinePattern FlipRepeating(NativeMagazinePattern pattern) => new NativeMagazinePattern(
            Enumerable.Range(0, NativeMagazinePattern.CellCount).Select(index => pattern.Cells[DisplayIndex(pattern, index)]),
            pattern.TopCount, pattern.BottomCount);

        internal static NativeMagazinePattern MoveDisplayed(NativeMagazinePattern pattern, int index, bool up)
        {
            if (!CanMove(pattern, DisplayIndex(pattern, index), up)) return pattern;
            var reordered = Move(FlipRepeating(pattern), DisplayIndex(pattern, index), up);
            return FlipRepeating(reordered);
        }

        internal MagazineImport Import(NativeEditorData native, string template) => Expand(native, template, Caliber, Pattern());

        internal static MagazineImport Expand(NativeEditorData native, string template, string caliber, NativeMagazinePattern pattern)
        {
            NativeMenuContext.RequireMainThread();
            if (template == null || !(native.Create(template) is Magazine magazine) || magazine.Owner != null || magazine.CurrentAddress != null)
                throw Invalid("Editor.MustSelectMagazine");
            if (magazine.MaxCount < 1 || magazine.MaxCount > EditorDraft.MaximumGeneratedRounds || magazine.Cartridges.Count != 0 ||
                string.IsNullOrEmpty(caliber))
                throw Invalid("Editor.PresetIncompatible");
            if (!pattern.HasRepeatingAmmo) throw Invalid("Editor.PatternEmptyLoop");

            var compatible = native.CompatibleCartridges(template);
            var preset = DetachedPreset(pattern);
            preset.SetCaliber(caliber);
            for (int i = 0; i < pattern.Cells.Count; i++)
            {
                var cell = pattern.Cells[i];
                if (cell == null) continue;
                if (!compatible.Contains(cell.Template) || !(native.Create(cell.Template) is Ammo ammo) ||
                    ammo.AmmoTemplate.Caliber != caliber)
                    throw Invalid("Editor.PresetIncompatible");
                preset.SetItem(ammo.AmmoTemplate, (ushort)cell.Count, i);
                if (preset.Items[i]?.TemplateId.ToString() != cell.Template || preset.Items[i]?.Count != cell.Count)
                    throw Invalid("Editor.PresetIncompatible");
            }

            // The game returns shared scratch storage. Copy template IDs and counts before doing other UI work.
            var groups = preset.GetMagTemplate(magazine).Select(part => new CartridgeGroup(part.TemplateId.ToString(), part.Count)).ToArray();
            if (groups.Sum(group => (long)group.Count) != magazine.MaxCount) throw Invalid("Editor.PresetIncompatible");
            var load = groups.SelectMany(group => Enumerable.Repeat(group.Template, group.Count)).ToArray();
            if (load.Length != magazine.MaxCount || magazine.Cartridges.Count != 0 || !load.All(compatible.Contains))
                throw Invalid("Editor.PresetIncompatible");
            // Native Apply inserts the planner sequence into StackSlot; FirstRealAmmo feeds its last stack.
            Array.Reverse(load);
            return new MagazineImport(template, magazine.MaxCount, load);
        }

        static EquipmentPlacementException Invalid(string key) => new EquipmentPlacementException(key, null, key);
    }
}
