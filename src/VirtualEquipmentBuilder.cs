using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;

namespace AmmoGraph.Client
{
    internal sealed class EquipmentPlacementException : NotSupportedException
    {
        internal readonly string Key, Detail;
        internal EquipmentPlacementException(string key, string detail, string nativeMessage) : base(nativeMessage)
        {
            Key = key;
            Detail = detail;
        }
    }

    internal sealed class VirtualEquipmentBuilder
    {
        readonly Func<string, Item> create;
        readonly bool requireComplete;

        internal static EquipmentSpec Capture(string slot, Item source)
        {
            NativeMenuContext.RequireMainThread();
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            var repairable = source.GetItemComponent<RepairableComponent>();
            var toggle = source.GetItemComponent<TogglableComponent>();
            var buff = source.GetItemComponent<BuffComponent>();
            RepairBuffSpec snapshot = null;
            if (buff?.IsActive == true)
            {
                if (buff.BuffType != ERepairBuffType.DamageReduction)
                    throw new NotSupportedException("Unsupported active repair buff " + buff.BuffType);
                snapshot = new RepairBuffSpec(buff.Rarity.ToString(), buff.Value, buff.ThresholdDurability);
            }

            var children = source is CompoundItem compound
                ? compound.Slots.Where(child => child.ContainedItem != null)
                    .Select(child => Capture(child.ID, child.ContainedItem)).ToArray()
                : Array.Empty<EquipmentSpec>();
            return new EquipmentSpec(slot, source.StringTemplateId, repairable?.Durability,
                repairable?.MaxDurability, toggle?.On, repairable?.TemplateDurability, snapshot, children);
        }


        internal VirtualEquipmentBuilder(NativeBallisticsAdapter adapter, bool requireComplete)
            : this(adapter.Create, requireComplete) { }

        internal VirtualEquipmentBuilder(Func<string, Item> create, bool requireComplete)
        {
            this.create = create;
            this.requireComplete = requireComplete;
        }

        internal void Build(InventoryEquipment equipment, InventoryController owner, IReadOnlyList<EquipmentSpec> items)
        {
            foreach (var spec in items)
            {
                if (!Enum.TryParse(spec.Slot, out EquipmentSlot id) || !Enum.IsDefined(typeof(EquipmentSlot), id))
                    throw new NotSupportedException("Unknown native equipment slot " + spec.Slot);
                var slot = equipment.GetSlot(id);
                if (slot == null || slot.Locked || slot.ID != id.ToString() || !ReferenceEquals(slot.ParentItem, equipment))
                    throw new NotSupportedException("Unavailable native equipment slot " + spec.Slot);
                Install(slot, spec, owner);
            }
        }

        static void RestoreBuff(Item item, RepairBuffSpec spec)
        {
            var component = item.GetItemComponent<BuffComponent>();
            if (component == null || item.GetItemComponent<RepairableComponent>() == null ||
                !Enum.TryParse(spec.Rarity, out EBuffRarity rarity) || !Enum.IsDefined(typeof(EBuffRarity), rarity) ||
                !(spec.DamageMultiplier > 0 && spec.DamageMultiplier < 1) ||
                !(spec.ThresholdDurability >= 0 && spec.ThresholdDurability <= 1))
                throw new NotSupportedException("Unsupported damage reduction repair condition on " + item.StringTemplateId);
            component.Rarity = rarity;
            component.ThresholdDurability = spec.ThresholdDurability;
            component.BuffType = ERepairBuffType.DamageReduction;
            component.Value = spec.DamageMultiplier;
        }

        Item Install(Slot slot, EquipmentSpec spec, InventoryController owner)
        {
            Item item = create(spec.Template);
            if (item.StringTemplateId != spec.Template)
                throw new InvalidOperationException("The native item does not match the requested equipment template");
            bool compatible;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.Compatibility)) compatible = slot.CheckCompatibility(item);
            if (!compatible)
                throw new EquipmentPlacementException("Editor.SlotRejected", spec.Template + " / " + slot.ID,
                    "Loaded slot filter rejected " + spec.Template + " for " + slot.ID);

            Configure(item, spec);
            var added = slot.Locked ? slot.AddWithoutRestrictions(item) : slot.Add(item, false);
            if (!added.Succeeded || !ReferenceEquals(slot.ContainedItem, item) ||
                !ReferenceEquals(item.CurrentAddress?.Container, slot) || !ReferenceEquals(item.Owner, owner))
                throw new EquipmentPlacementException("Editor.Conflict", slot.ID + " · " + added.Error,
                    "Native placement failed for " + spec.Template + " in " + slot.ID + " " + added.Error);
            return item;
        }

        internal Item CreatePresentation(EquipmentSpec spec)
        {
            var item = create(spec.Template);
            Configure(item, spec);
            if (item.Owner != null || item.CurrentAddress != null)
                throw new InvalidOperationException("Protection presentation requires a detached item");
            return item;
        }

        void Configure(Item item, EquipmentSpec spec)
        {
            var repairable = item.GetItemComponent<RepairableComponent>();
            if (spec.Durability.HasValue || spec.MaxDurability.HasValue || spec.OriginalMaxDurability.HasValue)
            {
                if (repairable == null)
                    throw new NotSupportedException("Template has no repairable component " + spec.Template);
                if (spec.OriginalMaxDurability.HasValue && spec.OriginalMaxDurability.Value != repairable.TemplateDurability)
                    throw new NotSupportedException("Original armor maximum differs from the effective loaded template " + spec.Template);
                var max = spec.MaxDurability ?? repairable.MaxDurability;
                var current = spec.Durability ?? repairable.Durability;
                if (!(current >= 0f && current <= max && max <= repairable.TemplateDurability))
                    throw new ArgumentOutOfRangeException(nameof(spec), "Invalid virtual durability");
                repairable.MaxDurability = max;
                repairable.Durability = current;
            }

            if (spec.Toggle.HasValue)
            {
                var component = item.GetItemComponent<TogglableComponent>()
                    ?? throw new NotSupportedException("Template has no togglable component " + spec.Template);
                component.On = spec.Toggle.Value;
            }

            if (spec.RepairBuff != null)
                RestoreBuff(item, spec.RepairBuff);

            var compound = item as CompoundItem;
            foreach (var child in spec.Children)
            {
                Slot childSlot = compound?.Slots.SingleOrDefault(candidate => candidate.ID == child.Slot)
                    ?? throw new NotSupportedException("Missing attachment slot " + child.Slot);
                if (!ReferenceEquals(childSlot.ParentItem, item))
                    throw new InvalidOperationException("The native attachment slot does not belong to the configured item");
                Install(childSlot, child, null);
            }
            if (requireComplete && compound != null)
            {
                var missing = compound.Slots.FirstOrDefault(candidate => candidate.Required && candidate.ContainedItem == null);
                if (missing != null)
                    throw new EquipmentPlacementException("Editor.Required", spec.Template + " / " + missing.ID,
                        "Required loaded attachment slot is empty on " + spec.Template + " / " + missing.ID);
            }
        }

    }
}
