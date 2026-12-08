using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class ProtectionSlotArt
    {
        internal Sprite Background, Empty, Chevron, SelectedChevron;
        internal Image Header, SelectedHeader, Arrow;
        internal Color IdleText = GraphUi.Ink, SelectedText = GraphUi.Background;

        internal sealed class Assets
        {
            readonly Dictionary<(string, bool), Sprite> empty = new Dictionary<(string, bool), Sprite>();
            readonly Dictionary<int, Sprite> badges = new Dictionary<int, Sprite>();

            internal Sprite Empty(EditorSlot slot)
            {
                var key = (slot.ArtName, slot.IsArmorSlot);
                if (!empty.TryGetValue(key, out var sprite))
                {
                    if (!string.IsNullOrEmpty(slot.ArtName)) sprite = Resources.Load<Sprite>("Slots/" + slot.ArtName);
                    if (sprite == null && slot.IsArmorSlot) sprite = Resources.Load<Sprite>("Slots/armor_plate");
                    if (empty.Count < 64) empty.Add(key, sprite);
                }
                return sprite;
            }

            internal Sprite Badge(int armorClass)
            {
                if (armorClass <= 0) return null;
                if (!badges.TryGetValue(armorClass, out var sprite))
                {
                    sprite = Resources.Load<Sprite>("Mod Types/icon_type_mod_armor_plate_" + armorClass);
                    if (badges.Count < 24) badges.Add(armorClass, sprite);
                }
                return sprite;
            }
        }

        internal static Dictionary<string, ProtectionSlotArt> Read(IEnumerable<EditorSlot> slots)
        {
            NativeMenuContext.RequireMainThread();
            var descriptors = slots.ToArray();
            var result = new Dictionary<string, ProtectionSlotArt>(StringComparer.OrdinalIgnoreCase);
            if (EftScreenManager.Instance == null || !EftScreenManager.Instance.TryGetScreen(EEftScreenType.Inventory, out var screen) ||
                !(screen is InventoryScreen inventory)) return result;
            var panel = PassiveEftVisuals.Get(inventory, "_itemsPanel");
            var equipment = PassiveEftVisuals.Get(panel, "_equipmentPanel");
            var containers = PassiveEftVisuals.Get(panel, "_containers");
            var gearSlots = PassiveEftVisuals.Get(equipment, "_slotViews") as IReadOnlyDictionary<EquipmentSlot, SlotView>;
            var containerSlots = PassiveEftVisuals.Get(containers, "_slotViews") as IReadOnlyDictionary<EquipmentSlot, SlotView>;
            foreach (var slot in descriptors)
            {
                if (!Enum.TryParse(slot.Id, out EquipmentSlot key)) continue;
                SlotView view = null;
                if (gearSlots?.TryGetValue(key, out view) != true) containerSlots?.TryGetValue(key, out view);
                var header = view == null ? null : PassiveEftVisuals.Get(view, "_slotHeader") as Component;
                var idle = header == null ? null : PassiveEftVisuals.Get(header, "_backgroundIdle") as GameObject;
                var selected = header == null ? null : PassiveEftVisuals.Get(header, "_backgroundSelected") as GameObject;
                var silhouette = view == null ? null : (PassiveEftVisuals.Get(view, "SlotBackImage") as Image)?.sprite;
                if (silhouette == null && key == EquipmentSlot.TacticalVest && !string.IsNullOrEmpty(slot.ArtName))
                    silhouette = Resources.Load<Sprite>("Slots/Equipment/" + slot.ArtName);
                result[slot.Id] = new ProtectionSlotArt
                {
                    Background = view == null ? null : (PassiveEftVisuals.Get(view, "_slotBackground") as Image)?.sprite,
                    Empty = silhouette,
                    Header = idle?.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.sprite != null),
                    SelectedHeader = selected?.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.sprite != null),
                    Arrow = header == null ? null : PassiveEftVisuals.Get(header, "_arrow") as Image,
                    Chevron = header == null ? null : PassiveEftVisuals.Get(header, "_arrowIdle") as Sprite,
                    SelectedChevron = header == null ? null : PassiveEftVisuals.Get(header, "_arrowSelected") as Sprite,
                    IdleText = header == null ? GraphUi.Ink : (Color)PassiveEftVisuals.Get(header, "_idleColor"),
                    SelectedText = header == null ? GraphUi.Background : (Color)PassiveEftVisuals.Get(header, "_selectedColor")
                };
            }
            return result;
        }
    }

    internal sealed class ProtectionSummary
    {
        internal sealed class Component
        {
            internal readonly int ArmorClass;
            internal readonly string Slot, Name;
            internal readonly float Current, Maximum;

            internal Component(ArmorComponent armor)
            {
                var item = armor.Item;
                var slot = (item.CurrentAddress as SlotItemAddress)?.Slot;
                Slot = slot == null ? null : NativeEditorData.Localize(slot.Name, null);
                Name = NativeEditorData.Localize(item.Template.NameLocalizationKey, null);
                ArmorClass = armor.ArmorClass;
                Current = armor.Repairable.Durability;
                Maximum = armor.Repairable.MaxDurability;
            }
        }

        internal readonly Component[] Components;
        internal readonly int ArmorClass;
        internal readonly float Current, Maximum;

        internal ProtectionSummary(Item item)
        {
            Components = item.GetItemComponentsInChildren<ArmorComponent>(true)
                .Where(component => component.ArmorClass > 0 && component.Repairable != null)
                .Select(component => new Component(component)).ToArray();
            Current = Components.Sum(component => component.Current);
            Maximum = Components.Sum(component => component.Maximum);
            ArmorClass = item.GetItemComponent<ArmorComponent>()?.ArmorClass ?? 0;
            var provider = item.Attributes.FirstOrDefault(attribute => attribute != null &&
                Equals(attribute.Id, EItemAttributeId.ArmorClass))?.StringValue;
            if (provider != null && ProtectionCharacteristics.NativeProvider(provider) &&
                int.TryParse(provider(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var armorClass))
                ArmorClass = armorClass;
        }

        internal string Condition(CultureInfo culture) => Condition(Current, Maximum, culture);
        internal static string Condition(float current, float maximum, CultureInfo culture) =>
            current.ToString("0.##", culture) + "/" + maximum.ToString("0.##", culture);
    }

    internal sealed class ProtectionCharacteristics
    {
        internal sealed class Line
        {
            internal readonly string Name, Value;
            internal readonly string[] Details;
            internal readonly Sprite Icon;
            internal readonly bool Dropdown, ArmorClass, ArmorAreas, ShowValue;
            internal readonly Color ValueColor;
            internal Line(string name, string value, Sprite icon = null, string[] details = null, bool dropdown = false,
                bool armorClass = false, bool armorAreas = false, bool showValue = true, Color? color = null)
            {
                Name = name;
                Value = value;
                Icon = icon;
                Details = details ?? Array.Empty<string>();
                Dropdown = dropdown;
                ArmorClass = armorClass;
                ArmorAreas = armorAreas;
                ShowValue = showValue;
                ValueColor = color ?? GraphUi.Ink;
            }
        }

        internal readonly string Description;
        internal readonly float Weight;
        internal readonly bool HasOwnArmor;
        internal readonly Line[] Lines;
        internal readonly ProtectionSummary Summary;

        ProtectionCharacteristics(string description, float weight, bool hasOwnArmor, Line[] lines, ProtectionSummary summary)
        { Description = description; Weight = weight; HasOwnArmor = hasOwnArmor; Lines = lines; Summary = summary; }

        internal static ProtectionCharacteristics Read(NativeEditorData native, EquipmentSpec piece)
        {
            NativeMenuContext.RequireMainThread();
            Item item;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.DetachedEquipment))
                item = new VirtualEquipmentBuilder(native.Create, false).CreatePresentation(piece);
            var lines = new List<Line>();
            var summary = new ProtectionSummary(item);
            if (summary.Components.Length != 0)
                lines.Add(MakeLine(EItemAttributeId.ArmorPoints,
                    Math.Round(summary.Current, 1).ToString(CultureInfo.InvariantCulture)));
            foreach (var attribute in item.Attributes.Take(128))
            {
                if (attribute == null || Equals(attribute.Id, EItemAttributeId.Durability) ||
                    Equals(attribute.Id, EItemAttributeId.MaxDurability) || !NativeProvider(attribute.FullStringValue) ||
                    !NativeProvider(attribute.StringValue) || !NativeProvider(attribute.Base) || !NativeProvider(attribute.DisplayNameFunc) ||
                    !NativeProvider(attribute.MultiLineInfo) || !NativeProvider(attribute.DisplayType)) continue;
                using (RuntimeDiagnostics.Measure(DiagnosticWork.Characteristics))
                try
                {
                    string value = attribute.FullStringValue?.Invoke();
                    if (string.IsNullOrWhiteSpace(value)) value = attribute.StringValue?.Invoke();
                    if (string.IsNullOrWhiteSpace(value) && attribute.IsTextValueDisplayable && attribute.Base != null)
                        value = attribute.Base().ToString("0.##", CultureInfo.CurrentCulture);
                    bool armorClass = Equals(attribute.Id, EItemAttributeId.ArmorClass);
                    bool armorZone = Equals(attribute.Id, EItemAttributeId.ArmorZone);
                    var multiline = armorClass ? null : ReadDetails(attribute);
                    if (string.IsNullOrWhiteSpace(value)) value = multiline?.Header;
                    var details = multiline?.Lines?.Where(line => line != null)
                        .Select(line => (line.Label + " " + line.Value).Trim()).Where(line => line.Length > 0).ToArray();
                    if ((details == null || details.Length == 0) && armorZone && !string.IsNullOrWhiteSpace(value))
                        details = new[] { value };
                    if (armorZone && details != null)
                        details = details.SelectMany(line => line.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                            .Select(line => line.Trim()).Where(line => line.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
                    bool dropdown = attribute.DisplayType?.Invoke() == EItemAttributeDisplayType.CompactWithTooltip;
                    Color? color = null;
                    if (attribute.LabelVariations == EItemAttributeLabelVariations.Colored && attribute.Base != null)
                    {
                        float amount = attribute.Base();
                        if (amount != 0) color = (amount < 0) != attribute.LessIsGood ? GraphUi.Negative : GraphUi.Positive;
                    }
                    if (!string.IsNullOrWhiteSpace(value) || details?.Length > 0 || armorClass)
                        lines.Add(new Line(attribute.DisplayName, value ?? "", EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(attribute.Id),
                            details, dropdown, armorClass, armorZone, attribute.IsTextValueDisplayable, color));
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    // A broken provider does not prevent other native values from being shown.
                }
            }
            return new ProtectionCharacteristics(NativeEditorData.Localize(item.Template.DescriptionLocalizationKey, ""), item.TotalWeight,
                item.GetItemComponent<ArmorComponent>()?.Repairable != null, lines.OrderBy(line => line.Dropdown).ToArray(), summary);
        }

        static MultiLineInfo ReadDetails(ItemAttribute attribute)
        {
            try { return attribute.MultiLineInfo?.Invoke(); }
            catch (Exception issue) when (!(issue is OutOfMemoryException)) { return null; }
        }

        internal static bool NativeProvider(Delegate provider) => provider == null || provider.GetInvocationList().All(call =>
            call.Method.DeclaringType?.Assembly == typeof(Item).Assembly);

        static Line MakeLine(EItemAttributeId id, string value) =>
            new Line(id.GetName().Localized(null), value, EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(id));
    }
}
