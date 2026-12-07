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
        internal Sprite Background, Empty, Header, Chevron;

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

            internal Sprite Badge(EditorItem item, bool locked)
            {
                // ItemViewStats uses class artwork for armor plates, and suppresses it in locked slots.
                if (locked || item?.IsArmorPlate != true || item.ArmorClass <= 0) return null;
                if (!badges.TryGetValue(item.ArmorClass, out var sprite))
                {
                    sprite = Resources.Load<Sprite>("Mod Types/icon_type_mod_armor_plate_" + item.ArmorClass);
                    if (badges.Count < 24) badges.Add(item.ArmorClass, sprite);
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
                var silhouette = view == null ? null : (PassiveEftVisuals.Get(view, "SlotBackImage") as Image)?.sprite;
                if (silhouette == null && key == EquipmentSlot.TacticalVest && !string.IsNullOrEmpty(slot.ArtName))
                    silhouette = Resources.Load<Sprite>("Slots/Equipment/" + slot.ArtName);
                result[slot.Id] = new ProtectionSlotArt
                {
                    Background = view == null ? null : (PassiveEftVisuals.Get(view, "_slotBackground") as Image)?.sprite,
                    Empty = silhouette,
                    Header = idle?.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.sprite != null)?.sprite,
                    Chevron = header == null ? null : PassiveEftVisuals.Get(header, "_arrowIdle") as Sprite
                };
            }
            if (result.TryGetValue("Headwear", out var reference))
            {
                foreach (var art in result.Values)
                {
                    art.Background = reference.Background;
                    art.Header = reference.Header;
                    art.Chevron = reference.Chevron;
                }
            }
            return result;
        }
    }

    internal sealed class ProtectionCharacteristics
    {
        internal sealed class Line
        {
            internal readonly string Name, Value;
            internal readonly string[] Details;
            internal readonly Sprite Icon;
            internal Line(string name, string value, Sprite icon = null, string[] details = null)
            { Name = name; Value = value; Icon = icon; Details = details ?? Array.Empty<string>(); }
        }

        internal readonly string Description;
        internal readonly float Weight;
        internal readonly bool HasOwnArmor;
        internal readonly Line[] Lines;

        ProtectionCharacteristics(string description, float weight, bool hasOwnArmor, Line[] lines)
        { Description = description; Weight = weight; HasOwnArmor = hasOwnArmor; Lines = lines; }

        internal static ProtectionCharacteristics Read(NativeEditorData native, EquipmentSpec piece)
        {
            NativeMenuContext.RequireMainThread();
            Item item;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.DetachedEquipment))
                item = new VirtualEquipmentBuilder(native.Create, false).CreatePresentation(piece);
            var lines = new List<Line>();
            // ItemSpecificationPanel synthesizes this display total from the current durability of class-bearing components.
            var armor = item.GetItemComponentsInChildren<ArmorComponent>(true)
                .Where(component => component.ArmorClass > 0 && component.Repairable != null).ToArray();
            if (armor.Length != 0)
                lines.Add(MakeLine(EItemAttributeId.ArmorPoints,
                    Math.Round(armor.Sum(component => component.Repairable.Durability), 2).ToString(CultureInfo.InvariantCulture)));
            foreach (var attribute in item.Attributes.Take(128))
            {
                if (attribute == null || Equals(attribute.Id, EItemAttributeId.Durability) ||
                    Equals(attribute.Id, EItemAttributeId.MaxDurability) || !NativeProvider(attribute.FullStringValue) ||
                    !NativeProvider(attribute.StringValue) || !NativeProvider(attribute.Base) || !NativeProvider(attribute.DisplayNameFunc) ||
                    !NativeProvider(attribute.MultiLineInfo)) continue;
                using (RuntimeDiagnostics.Measure(DiagnosticWork.Characteristics))
                try
                {
                    string value = attribute.FullStringValue?.Invoke();
                    if (string.IsNullOrWhiteSpace(value)) value = attribute.StringValue?.Invoke();
                    if (string.IsNullOrWhiteSpace(value) && attribute.IsTextValueDisplayable && attribute.Base != null)
                        value = attribute.Base().ToString("0.##", CultureInfo.CurrentCulture);
                    var multiline = ReadDetails(attribute);
                    if (string.IsNullOrWhiteSpace(value)) value = multiline?.Header;
                    var details = multiline?.Lines?.Where(line => line != null)
                        .Select(line => (line.Label + " " + line.Value).Trim()).Where(line => line.Length > 0).ToArray();
                    if ((details == null || details.Length == 0) && Equals(attribute.Id, EItemAttributeId.ArmorZone) &&
                        !string.IsNullOrWhiteSpace(value))
                        details = new[] { value };
                    if (!string.IsNullOrWhiteSpace(value) || details?.Length > 0)
                        lines.Add(new Line(attribute.DisplayName, value ?? "", EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(attribute.Id), details));
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    // A broken provider does not prevent other native values from being shown.
                }
            }
            return new ProtectionCharacteristics(NativeEditorData.Localize(item.Template.DescriptionLocalizationKey, ""), item.TotalWeight,
                item.GetItemComponent<ArmorComponent>()?.Repairable != null, lines.ToArray());
        }

        static MultiLineInfo ReadDetails(ItemAttribute attribute)
        {
            try { return attribute.MultiLineInfo?.Invoke(); }
            catch (Exception issue) when (!(issue is OutOfMemoryException)) { return null; }
        }

        static bool NativeProvider(Delegate provider) => provider == null || provider.GetInvocationList().All(call =>
            call.Method.DeclaringType?.Assembly == typeof(Item).Assembly);

        static Line MakeLine(EItemAttributeId id, string value) =>
            new Line(id.GetName().Localized(null), value, EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(id));
    }
}
