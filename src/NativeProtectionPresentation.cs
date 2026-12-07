using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class ProtectionSlotArt
    {
        internal Sprite Background, Empty, Header, Chevron;

        internal static Dictionary<string, ProtectionSlotArt> Read(IEnumerable<string> slots)
        {
            NativeMenuContext.RequireMainThread();
            var names = slots.ToArray();
            var result = new Dictionary<string, ProtectionSlotArt>(StringComparer.OrdinalIgnoreCase);
            var owners = Resources.FindObjectsOfTypeAll<EquipmentTab>().Cast<Component>()
                .Concat(Resources.FindObjectsOfTypeAll<ContainersPanel>()).Where(owner => owner.gameObject.scene.IsValid());
            var maps = owners.Select(owner => PassiveEftVisuals.Get(owner, "_slotViews") as IReadOnlyDictionary<EquipmentSlot, SlotView>)
                .Where(map => map != null).ToArray();
            var bound = Resources.FindObjectsOfTypeAll<SlotView>().Where(view => view.gameObject.scene.IsValid()).ToArray();
            foreach (var id in names)
            {
                if (!Enum.TryParse(id, out EquipmentSlot key)) continue;
                var view = maps.Select(map => map.TryGetValue(key, out var slot) ? slot : null).FirstOrDefault(candidate => candidate != null) ??
                    bound.FirstOrDefault(candidate => string.Equals(candidate.Slot?.ID, id, StringComparison.OrdinalIgnoreCase));
                if (view == null) continue;
                var header = PassiveEftVisuals.Get(view, "_slotHeader") as Component;
                var idle = header == null ? null : PassiveEftVisuals.Get(header, "_backgroundIdle") as GameObject;
                result[id] = new ProtectionSlotArt
                {
                    Background = (PassiveEftVisuals.Get(view, "_slotBackground") as Image)?.sprite,
                    Empty = (PassiveEftVisuals.Get(view, "SlotBackImage") as Image)?.sprite,
                    Header = idle?.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.sprite != null)?.sprite,
                    Chevron = header == null ? null : PassiveEftVisuals.Get(header, "_arrowIdle") as Sprite
                };
            }
            return result;
        }
    }

    internal sealed class ProtectionCharacteristics
    {
        internal sealed class Line
        {
            internal readonly string Name, Value;
            internal readonly Sprite Icon;
            internal Line(string name, string value, Sprite icon = null) { Name = name; Value = value; Icon = icon; }
        }

        internal readonly string Description;
        internal readonly float Weight;
        internal readonly bool HasOwnArmor;
        internal readonly Line[] Lines;

        ProtectionCharacteristics(string description, float weight, bool hasOwnArmor, Line[] lines)
        { Description = description; Weight = weight; HasOwnArmor = hasOwnArmor; Lines = lines; }

        internal static ProtectionCharacteristics Read(NativeEditorData native, EquipmentSpec piece, GraphItemArt art = null)
        {
            NativeMenuContext.RequireMainThread();
            Item item;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.DetachedEquipment))
                item = new VirtualEquipmentBuilder(native.Create, false).CreatePresentation(piece);
            art?.ObserveConfigured(item);
            var lines = new List<Line>();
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
                    if (string.IsNullOrWhiteSpace(value) && attribute.MultiLineInfo != null)
                        value = Format(attribute.MultiLineInfo());
                    if (string.IsNullOrWhiteSpace(value)) value = attribute.StringValue?.Invoke();
                    if (string.IsNullOrWhiteSpace(value) && attribute.IsTextValueDisplayable && attribute.Base != null)
                        value = attribute.Base().ToString("0.##", CultureInfo.CurrentCulture);
                    if (!string.IsNullOrWhiteSpace(value))
                        lines.Add(new Line(attribute.DisplayName, Plain(value), EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(attribute.Id)));
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    // A broken provider does not prevent other native values from being shown.
                }
            }
            return new ProtectionCharacteristics(NativeEditorData.Localize(item.Template.DescriptionLocalizationKey, ""), item.TotalWeight,
                item.GetItemComponent<ArmorComponent>()?.Repairable != null, lines.ToArray());
        }

        static bool NativeProvider(Delegate provider) => provider == null || provider.GetInvocationList().All(call =>
            call.Method.DeclaringType?.Assembly == typeof(Item).Assembly);

        static string Plain(string value) => System.Text.RegularExpressions.Regex.Replace(value, "</?color(?:=[^>]*)?>", "");

        static string Format(MultiLineInfo info) => info?.Lines?.Length > 0
            ? string.Join(", ", info.Lines.Select(line => (line.Label + " " + line.Value).Trim()).Where(line => line.Length > 0))
            : info?.Header;
    }
}
