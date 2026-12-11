using System;
using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;

namespace AmmoGraph.Client
{
    internal static class NativeItemImport
    {
        internal static bool IsOrdinaryMagazine(Magazine magazine) =>
            magazine.GetType() == typeof(Magazine) && !magazine.IsMagazineWithBelt && !magazine.IsMagazineForStationaryWeapon;

        internal static MagazineImport ReadMagazine(Magazine source)
        {
            if (!IsOrdinaryMagazine(source) || source.Cartridges == null)
                throw Refuse("Editor.MagazineUnsupported");
            int capacity = source.MaxCount;
            int count = source.Count;
            if (count == 0) throw Refuse("Import.EmptyMagazine");
            if (capacity < count || capacity > EditorDraft.MaximumGeneratedRounds || count < 0)
                throw Refuse("Editor.CapacityInvalid");

            var stacks = source.Cartridges.Items.ToArray();
            if (stacks.Length == 0 || !ReferenceEquals(stacks[stacks.Length - 1], source.FirstRealAmmo()))
                throw Refuse("Editor.MagazineUnsupported");

            var order = new List<string>(count);
            for (int i = stacks.Length - 1; i >= 0; i--)
            {
                if (!(stacks[i] is Ammo ammo) || ammo.StackObjectsCount < 1 || ammo.StackObjectsCount > count - order.Count)
                    throw Refuse("Editor.MagazineUnsupported");
                order.AddRange(Enumerable.Repeat(ammo.StringTemplateId, ammo.StackObjectsCount));
            }
            if (order.Count != count) throw Refuse("Editor.MagazineUnsupported");
            return new MagazineImport(source.StringTemplateId, capacity, order);
        }

        internal static CartridgeGroup[] ReadBox(AmmoBox box)
        {
            var container = box.Cartridges;
            if (container == null || container.Count < 1 || container.Count > EditorDraft.MaximumGeneratedRounds)
                return Array.Empty<CartridgeGroup>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            int remaining = container.Count;
            foreach (var item in container.Items)
            {
                if (!(item is Ammo ammo) || ammo.StackObjectsCount < 1 || ammo.StackObjectsCount > remaining)
                    return Array.Empty<CartridgeGroup>();
                remaining -= ammo.StackObjectsCount;
                counts.TryGetValue(ammo.StringTemplateId, out var previous);
                counts[ammo.StringTemplateId] = previous + ammo.StackObjectsCount;
            }
            return remaining == 0
                ? counts.Select(entry => new CartridgeGroup(entry.Key, entry.Value)).ToArray()
                : Array.Empty<CartridgeGroup>();
        }

        internal static bool HasProtection(Item item) =>
            (item.GetItemComponent<ArmorComponent>()?.ArmorClass ?? 0) > 0 ||
            item is CompoundItem compound && compound.Slots.Any(slot => slot.ContainedItem != null && HasProtection(slot.ContainedItem));

        internal static EquipmentPlacementException Refuse(string key, string detail = null) =>
            new EquipmentPlacementException(key, detail, detail ?? key);
    }
}
