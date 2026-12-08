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

        internal MagazineImport Import(NativeEditorData native, string template)
        {
            NativeMenuContext.RequireMainThread();
            if (template == null || !(native.Create(template) is Magazine magazine) || magazine.Owner != null || magazine.CurrentAddress != null)
                throw Invalid("Editor.MustSelectMagazine");
            if (Cells.Length != 5 || Top < 0 || Bottom < 0 || Top + Bottom > Cells.Length || magazine.MaxCount < 1 ||
                magazine.MaxCount > EditorDraft.MaximumGeneratedRounds)
                throw Invalid("Editor.PresetIncompatible");
            var compatible = native.CompatibleCartridges(template);
            int fixedCount = 0, loopCount = 0;
            var preset = new MagPreset(new MongoID(NativeBallisticsAdapter.FreshId()), "AmmoGraph");
            if (!string.IsNullOrEmpty(caliber)) preset.SetCaliber(caliber);
            preset.TopCount = Top;
            preset.BottomCount = Bottom;
            if (preset.TopCount != Top || preset.BottomCount != Bottom)
                throw Invalid("Editor.PresetIncompatible");
            for (int i = 0; i < Cells.Length; i++)
            {
                var cell = Cells[i];
                if (cell == null) continue;
                if (cell.Count < 1 || cell.Count > ushort.MaxValue || !compatible.Contains(cell.Template))
                    throw Invalid("Editor.PresetIncompatible");
                if (!(native.Create(cell.Template) is Ammo ammo)) throw Invalid("Editor.PresetIncompatible");
                if (!string.IsNullOrEmpty(preset.Caliber) && preset.Caliber != ammo.AmmoTemplate.Caliber)
                    throw Invalid("Editor.PresetIncompatible");
                preset.SetItem(ammo.AmmoTemplate, (ushort)cell.Count, i);
                if (preset.Items[i]?.TemplateId.ToString() != cell.Template)
                    throw Invalid("Editor.PresetIncompatible");
                if (i < Bottom || i >= Cells.Length - Top) fixedCount += cell.Count;
                else loopCount += cell.Count;
            }
            if (fixedCount > magazine.MaxCount || fixedCount < magazine.MaxCount && loopCount == 0)
                throw Invalid("Editor.PresetLoop");

            // The game returns shared scratch storage. Copy all loading entries before any UI or other planner work.
            var load = preset.GetMagTemplate(magazine).SelectMany(part =>
                Enumerable.Repeat(part.TemplateId.ToString(), part.Count)).ToArray();
            if (load.Length != magazine.MaxCount || magazine.Cartridges.Count != 0 || !load.All(compatible.Contains))
                throw Invalid("Editor.PresetIncompatible");
            Array.Reverse(load);
            return new MagazineImport(template, magazine.MaxCount, load);
        }

        static EquipmentPlacementException Invalid(string key) => new EquipmentPlacementException(key, null, key);
    }
}
