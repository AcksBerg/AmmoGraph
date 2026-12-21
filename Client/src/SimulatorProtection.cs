using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        static readonly string[] TopGear = { "Headwear", "FaceCover", "TacticalVest" };
        static readonly string[] BottomGear = { "ArmorVest", "Eyewear" };
        static readonly Color32 GearBackground = new Color32(22, 27, 29, 255);
        static readonly Color32 WindowBackground = new Color32(12, 14, 14, 255);
        static readonly Color32 IntegratedBackground = new Color32(42, 42, 42, 255);
        const float InspectHeaderHeight = 21;
        readonly List<ProtectionInspection> inspections = new List<ProtectionInspection>();
        ProtectionSlotArt protectionArtwork;
        ProtectionSlotArt CommonSlotArt()
        {
            if (protectionArtwork == null)
            {
                try
                {
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionArtwork))
                        protectionArtwork = ProtectionSlotArt.Read();
                }
                catch (Exception issue) { log?.Invoke(issue.Message); protectionArtwork = new ProtectionSlotArt(); }
            }
            return protectionArtwork;
        }
        RectTransform inspectionLayer, protectionTip, protectionTipOwner;
        ConditionalWeakTable<EquipmentSpec, ProtectionCharacteristics> characteristicsCache =
            new ConditionalWeakTable<EquipmentSpec, ProtectionCharacteristics>();
        readonly Dictionary<(string, string), (EquipmentSpec Spec, ProtectionSummary Summary)> candidates =
            new Dictionary<(string, string), (EquipmentSpec, ProtectionSummary)>();
        PassiveEftVisuals.Artwork protectionSkin;
        readonly ProtectionSlotArt.Assets slotAssets = new ProtectionSlotArt.Assets();
        Vector2 windowViewport;

        sealed class ProtectionInspection
        {
            internal string[] Path, Templates;
            internal EquipmentSpec Shown;
            internal RectTransform Window, Content;
            internal ScrollRect Scroll;
            internal Vector2 Position;
            internal ProtectionCharacteristics Characteristics;
            internal EditorIssue CharacteristicsIssue;
            internal readonly HashSet<string> Expanded = new HashSet<string>();
        }

        ProtectionCharacteristics Characteristics(EquipmentSpec piece) =>
            characteristicsCache.GetValue(piece, value =>
            {
                try { return ProtectionCharacteristics.Read(native, value); }
                catch (Exception issue) when (!(issue is OutOfMemoryException))
                {
                    RuntimeDiagnostics.Current?.Event("Protection characteristics unavailable: " + issue.GetType().Name);
                    return null;
                }
            });

        (EquipmentSpec Spec, ProtectionSummary Summary) Candidate(EditorSlot slot, EditorItem item)
        {
            if (!item.Supported) return default;
            var key = (slot.Id, item.Id);
            if (candidates.TryGetValue(key, out var saved)) return saved;
            try
            {
                var spec = native.Default(slot.Id, item.Id);
                var model = new VirtualEquipmentBuilder(native.Create, false).CreatePresentation(spec);
                saved = (spec, new ProtectionSummary(model));
            }
            catch (Exception issue) when (!(issue is OutOfMemoryException))
            {
                RuntimeDiagnostics.Current?.Event("Protection default presentation unavailable: " + issue.GetType().Name);
            }
            if (candidates.Count >= 96) candidates.Remove(candidates.Keys.First());
            candidates[key] = saved;
            return saved;
        }

        void DrawEquipment(EditorFlow flow)
        {
            bool ready = native?.RootsReady == true;
            var slots = native?.Roots() ?? Array.Empty<EditorSlot>();
            var heading = flow.Row(34);
            RowLabel(heading, 0, ready || serviceIssue != null ? 1 : .40f, T("Editor.Roots"), 20, GraphUi.Accent);
            if (!ready && serviceIssue != null) flow.Wrapped(serviceIssue.Text(text), GraphUi.Negative, 14);
            else if (!ready) RowLabel(heading, .40f, 1, T(native == null ?
                application.NativeAvailabilityIssue ?? "Editor.Unknown" : "Editor.CatalogLoading"), 14, GraphUi.Muted);
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionCards))
            {
                DrawGearRow(flow, TopGear);
                DrawGearRow(flow, BottomGear);
            }
            if (!ready) return;
            foreach (var piece in Draft.Equipment.Where(item => !slots.Any(slot => slot.Id == item.Slot)))
            {
                var row = flow.Row(49);
                RowLabel(row, 0, .69f, T("Editor.UnknownEquipment"), 16, GraphUi.Negative);
                Button(row, .7f, 1, T("Editor.Remove"), () => Remove(new[] { piece.Slot }));
            }
        }

        void DrawGearRow(EditorFlow flow, string[] ids)
        {
            var row = flow.Row(128);
            for (int i = 0; i < ids.Length; i++)
            {
                var slot = native?.RootPresentation(ids[i]);
                var card = GraphUi.Rect("Equipment slot " + ids[i], row);
                GraphUi.Anchor(card, i / 3f, 0, (i + 1) / 3f, 1, 4, 3, -4, 0);
                if (slot != null) DrawProtectionCard(card, slot, new[] { slot.Id }, false);
                else DrawLoadingGearCard(card, ids[i]);
            }
        }

        void DrawLoadingGearCard(RectTransform card, string slot)
        {
            var artwork = CommonSlotArt();
            var tile = GraphUi.Rect("Pending item " + slot, card);
            GraphUi.Anchor(tile, 0, 0, 1, 1, 0, 0, 0, -26);
            var background = artwork.Background;
            CopySprite(tile, background, background == null ? (Color)GearBackground : Color.white);
            var header = GraphUi.Rect("Pending slot header", card);
            GraphUi.Anchor(header, 0, 1, 1, 1, 0, -26, 0, 0);
            if (PassiveEftVisuals.Place(artwork.Header, header, "Native idle slot header") == null)
                GraphUi.Paint(header, GearBackground);
            string caption = NativeEditorData.Localize(slot.ToUpperInvariant(), null) ??
                NativeEditorData.Localize(slot, T("Editor.Root." + slot));
            RowLabel(header, 0, 1, caption.ToUpper(textCulture()), 14, GraphUi.Muted);
        }

        void DrawProtectionCard(RectTransform card, EditorSlot slot, string[] path, bool attachment)
        {
            var piece = EditorDraft.At(Draft.Equipment, path);
            var item = piece == null ? null : native.Describe(piece.Template);
            var artwork = CommonSlotArt();
            float headerHeight = attachment ? 23 : 26;
            var tile = GraphUi.Rect("Item " + slot.Id, card);
            GraphUi.Anchor(tile, 0, 0, 1, 1, 0, 0, 0, -headerHeight);
            var input = tile.gameObject.AddComponent<ProtectionCardInput>();
            input.OwnsInput = () => ProtectionActive && modal == null && tile != null && tile.gameObject.activeInHierarchy;
            bool canChoose = !slot.Locked && (attachment || native.RootsReady);
            if (canChoose) input.Select = () => ChooseEquipment(slot, path, card);
            SlotHeader(card, slot.Id, SlotCaption(slot), artwork, input, slot.Locked, headerHeight, canChoose);

            var backing = attachment && !slot.Locked ? protectionSkin?.Row : null;
            var background = slot.Locked ? null : backing?.sprite ?? artwork?.Background;
            CopySprite(tile, background, attachment && slot.Locked ? (Color)IntegratedBackground :
                background == null ? (Color)GearBackground : Color.white, true);
            var illustration = GraphUi.Rect("Item illustration", tile);
            GraphUi.Anchor(illustration, 0, 0, 1, 1, 3, 5, -3, slot.Locked ? -3 : -15);
            Color tint = slot.Locked ? new Color(.58f, .58f, .58f, 1) : Color.white;
            if (item?.Supported == true) ProtectionImage(illustration, item.Id, piece, tint, !attachment);
            else if (piece == null && (attachment ? slotAssets.Empty(slot) : artwork.Empty(slot) ?? slotAssets.Empty(slot)) is Sprite empty)
                CopySprite(illustration, empty, new Color32(171, 183, 184, 142)).preserveAspect = true;
            else if (piece == null)
                RowLabel(illustration, 0, 1, T(slot.Required ? "Editor.RequiredChip" : "Editor.Empty"), 12,
                    slot.Required ? GraphUi.Negative : GraphUi.Muted);
            if (piece == null) return;
            var caption = slot.Locked ? "" : item?.LocalizedShortName ?? (attachment ? "" : T("Editor.UnknownEquipment"));
            var label = ui.Label(tile, caption, attachment ? 11 : 14, TextAlignmentOptions.MidlineRight);
            label.overflowMode = TextOverflowModes.Ellipsis;
            GraphUi.Anchor(label.rectTransform, 0, 1, 1, 1, 4, -22, -4, 0);
            var summary = item?.Supported == true ? Characteristics(piece)?.Summary : null;
            Badge(tile, summary?.ArmorClass ?? item?.ArmorClass ?? 0);
            var durability = summary?.Components.Length > 0 ? summary.Condition(textCulture()) : ConditionCaption(piece);
            var condition = ui.Label(tile, durability, attachment ? 11 : 14, TextAlignmentOptions.MidlineRight);
            if (slot.Locked) condition.color = GraphUi.Muted;
            GraphUi.Anchor(condition.rectTransform, 0, 0, 1, 0, 24, 0, -5, 21);
            input.Tooltip = over =>
            {
                if (over && input.OwnsInput()) ShowProtectionTip(tile, slot, item, summary, durability, attachment);
                else ClearProtectionTip(tile);
            };
            input.Inspect = () => InspectFrom(path, card);
            input.Context = pointer => OpenEquipmentActions(path, slot, pointer);
            if (!slot.Locked && !slot.Required)
                input.Delete = () => Remove(path);
        }

        RectTransform selectorCard, selectorModal;

        void SlotHeader(RectTransform card, string slot, string caption, ProtectionSlotArt artwork,
            ProtectionCardInput input, bool locked, float height, bool canChoose = true)
        {
            var header = GraphUi.Rect("Slot header", card);
            GraphUi.Anchor(header, 0, 1, 1, 1, 0, -height, 0, 0);
            GraphUi.Paint(header, Color.clear, true);
            var idle = PassiveEftVisuals.Place(artwork?.Header, header, "Native idle slot header") ??
                GraphUi.Paint(GraphUi.Rect("Idle slot header", header), GearBackground);
            if (artwork?.Header == null) GraphUi.Anchor(idle.rectTransform, 0, 0, 1, 1);
            var selected = GraphUi.Paint(GraphUi.Rect("Selected slot header", header), new Color32(66, 75, 76, 255));
            GraphUi.Anchor(selected.rectTransform, 0, 0, 1, 1);
            var label = RowLabel(header, 0, 1, caption.ToUpper(textCulture()), 14, GraphUi.Ink);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 4, 0, -22, 0);
            var chevron = GraphUi.Rect(locked ? "Integrated slot" : "Slot chevron", header);
            GraphUi.Anchor(chevron, 1, 0, 1, 1, -22, 1, -2, -1);
            var state = header.gameObject.AddComponent<SimulatorSlotHeader>();
            state.Card = input;
            state.Open = () => selectorCard == card && selectorModal == modal && modal != null;
            state.Label = label;
            state.Idle = idle;
            state.Selected = selected;
            state.Locked = locked;
            if (locked) EditorSymbol.Put(chevron, EditorSymbol.Kind.Lock);
            else
            {
                var button = ui.Button(chevron, "", () => input.Select?.Invoke(), 14, false);
                button.interactable = canChoose;
                button.gameObject.name = "Available " + slot;
                GraphUi.Anchor(EditorFlow.Rect(button), 0, 0, 1, 1);
                button.image.color = Color.clear;
                var icon = GraphUi.Rect("Native integrated chevron", button.transform);
                GraphUi.Anchor(icon, 0, .12f, 1, .88f, 3, 0, -3, 0);
                if (artwork?.Chevron != null)
                {
                    var image = CopySprite(icon, artwork.Chevron, GraphUi.Ink);
                    image.preserveAspect = true;
                    state.Arrow = image;
                }
                else state.Arrow = EditorSymbol.Put(icon, EditorSymbol.Kind.Chevron);
            }
            state.UpdateVisual();
        }

        bool ToggleSelector(RectTransform origin)
        {
            if (selectorModal == null || selectorModal != modal) return false;
            bool sameCard = origin != null && selectorCard == origin;
            CloseModal();
            return sameCard;
        }

        void TrackSelector(RectTransform origin)
        {
            selectorCard = origin;
            selectorModal = modal;
            SetSelectorOpen(true);
            var overlay = modal.GetComponent<ProtectionBackdrop>();
            if (overlay != null) overlay.Pressed = SwitchSelector;
        }

        void SetSelectorOpen(bool open)
        {
            if (selectorCard != null && selectorCard.TryGetComponent<SimulatorSelectorControl>(out var control))
                control.ShowOpen(open);
        }

        void SwitchSelector(PointerEventData pointer)
        {
            var original = selectorCard;
            CloseModal();
            if (modal != null) return;
            windowHits.Clear();
            EventSystem.current.RaycastAll(pointer, windowHits);
            var hit = windowHits.FirstOrDefault().gameObject;
            windowHits.Clear();
            if (hit == null || !hit.transform.IsChildOf(root) || original != null && hit.transform.IsChildOf(original)) return;
            var control = hit.GetComponentInParent<SimulatorSelectorControl>();
            if (control != null && control.Button.isActiveAndEnabled && control.Button.IsInteractable())
            {
                control.Button.onClick.Invoke();
                return;
            }
            var header = hit.GetComponentInParent<SimulatorSlotHeader>();
            var input = header?.Card ?? hit.GetComponentInParent<ProtectionCardInput>();
            if (input?.OwnsInput?.Invoke() == true) input.OnPointerClick(pointer);
        }

        static Image CopySprite(RectTransform destination, Sprite sprite, Color color, bool input = false)
        {
            var image = GraphUi.Paint(destination, color, input);
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                image.color = color;
            }
            return image;
        }

        string SlotCaption(EditorSlot slot) => slot.Name ?? T("Editor.AttachmentSlot");

        void Badge(RectTransform parent, int armorClass, bool trailing = false)
        {
            var sprite = slotAssets.Badge(armorClass);
            if (sprite == null) return;
            var badge = GraphUi.Rect("Native armor class badge", parent);
            if (trailing) GraphUi.Anchor(badge, 1, .30f, 1, .70f, -24, 0, -4, 0);
            else GraphUi.Anchor(badge, 0, 0, 0, 0, 3, 2, 22, 21);
            CopySprite(badge, sprite, Color.white).preserveAspect = true;
        }

        List<EditorThumbnail> replacementArt;

        void KeepProtectionArt(Transform scope, Action render)
        {
            replacementArt = scope == null ? new List<EditorThumbnail>() : scope.GetComponentsInChildren<EditorThumbnail>()
                .Where(thumbnail => thumbnail.Configuration != null).ToList();
            foreach (var thumbnail in replacementArt) thumbnail.transform.SetParent(root, false);
            try { render(); }
            finally
            {
                foreach (var thumbnail in replacementArt) DestroyPopup((RectTransform)thumbnail.transform);
                replacementArt = null;
            }
        }

        void ProtectionImage(RectTransform parent, string template, EquipmentSpec configuration = null, Color? tint = null,
            bool priority = false)
        {
            var color = tint ?? Color.white;
            var retained = configuration == null ? null : replacementArt?.FirstOrDefault(candidate =>
                candidate.Configuration.VisualKey == configuration.VisualKey && candidate.Tint == color && candidate.Priority == priority);
            if (retained != null)
            {
                replacementArt.Remove(retained);
                var existing = (RectTransform)retained.transform;
                existing.SetParent(parent, false);
                GraphUi.Anchor(existing, 0, 0, 1, 1);
                return;
            }
            var frame = GraphUi.Rect("Configured artwork", parent);
            GraphUi.Anchor(frame, 0, 0, 1, 1);
            var image = GraphUi.Paint(frame, color);
            image.preserveAspect = true;
            image.enabled = false;
            frame.gameObject.AddComponent<EditorThumbnail>().Bind(art, image, template, true, configuration, native.Create, priority: priority);
        }

        void ShowProtectionTip(RectTransform owner, EditorSlot slot, EditorItem item, ProtectionSummary summary, string condition, bool attachment)
        {
            string title = attachment || summary?.Components.Length != 1
                ? (attachment ? SlotCaption(slot).ToUpper(textCulture()) : SlotCaption(slot)) + " · " +
                    (item?.LocalizedName ?? T("Editor.UnknownEquipment")) : item?.LocalizedName;
            if (!attachment && summary?.Components.Length > 0)
                title = EItemAttributeId.ArmorPoints.GetName().Localized(null).ToUpper(textCulture());
            if (title == null) return;
            float width = Mathf.Min(325, root.rect.width - 8);
            var flow = BeginProtectionTip(owner);
            if (!attachment && summary?.Components.Length > 0)
            {
                flow.Text(title, 23, 15, GraphUi.Accent);
                DrawProtectionGroups(flow, summary, SlotCaption(slot));
            }
            else
            {
                var heading = flow.Row(0);
                bool hasBadge = summary?.ArmorClass > 0;
                if (hasBadge) Badge(heading, summary.ArmorClass);
                var label = RowLabel(heading, 0, 1, title + (condition.Length > 0 ? "  " + condition : ""), 15, GraphUi.Ink);
                label.enableWordWrapping = true;
                float textInset = hasBadge ? 27 : 8;
                GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, textInset, 0, -8, 0);
                flow.ResizeLast(heading, Mathf.Max(25, label.GetPreferredValues(label.text,
                    Mathf.Max(20, width - 2 * PopupInset - textInset - 8), 0).y + 6));
                if (slot.Locked) flow.Text(T("Editor.IntegratedTooltip"), 39, 14, GraphUi.Muted);
            }
            var origin = FromRoot(owner.TransformPoint(owner.rect.max));
            PlaceWindow(protectionTip, origin + new Vector2(5, 6), width, flow.ContentHeight + 2 * PopupInset);
        }

        EditorFlow BeginProtectionTip(RectTransform owner)
        {
            ClearProtectionTip();
            protectionTipOwner = owner;
            protectionTip = GraphUi.Rect("Protection tooltip", root);
            GraphUi.Tooltip(protectionTip);
            var content = GraphUi.Rect("Tooltip content", protectionTip);
            GraphUi.InsetRow(content, 0, 1, PopupInset);
            return new EditorFlow(ui, content, rowSpacing: 2);
        }

        void ShowCharacteristicTip(RectTransform owner, ProtectionInspection inspection, ProtectionCharacteristics.Line data,
            PointerEventData pointer)
        {
            if (!ProtectionActive || modal != null || !inspections.Contains(inspection) || inspection.Content == null ||
                !owner.IsChildOf(inspection.Content) ||
                !ProtectionDetailHover.OwnsPointer(owner, pointer)) return;
            var flow = BeginProtectionTip(owner);
            float width = Mathf.Min(300, root.rect.width - 8);
            if (data.ArmorClass)
            {
                flow.Text(EItemAttributeId.ArmorPoints.GetName().Localized(null).ToUpper(textCulture()), 23, 15, GraphUi.Accent);
                DrawProtectionGroups(flow, inspection.Characteristics.Summary,
                    InspectionCaption(inspection.Path));
            }
            else foreach (string area in data.Details)
            {
                var row = flow.Row(0);
                var label = RowLabel(row, 0, 1, area, 15, GraphUi.Ink);
                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Overflow;
                GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 8, 0, -8, 0);
                flow.ResizeLast(row, Mathf.Max(17, label.GetPreferredValues(area, Mathf.Max(20, width - 2 * PopupInset - 16), 0).y));
            }
            var position = FromRoot(owner.TransformPoint(owner.rect.max));
            position.x += 8;
            if (position.x + width > root.rect.width - 4)
                position.x = FromRoot(owner.TransformPoint(owner.rect.min)).x - width - 8;
            PlaceWindow(protectionTip, position, width, flow.ContentHeight + 2 * PopupInset);
        }

        void ClearProtectionTip(RectTransform owner = null)
        {
            if (owner != null && protectionTipOwner != owner) return;
            DestroyPopup(protectionTip);
            protectionTip = protectionTipOwner = null;
        }

        void DrawProtectionGroups(EditorFlow flow, ProtectionSummary summary, string ownSlot)
        {
            bool separate = false;
            foreach (var group in summary.Components.GroupBy(component => component.ArmorClass).OrderBy(group => group.Key))
            {
                if (separate) GraphUi.Paint(flow.Row(1), new Color32(79, 83, 80, 255));
                separate = true;
                bool first = true;
                foreach (var component in group)
                {
                    var row = flow.Row(23, GearBackground);
                    if (first) Badge(row, component.ArmorClass);
                    var label = RowLabel(row, 0, 1, (component.Slot ?? ownSlot ?? component.Name ?? T("Editor.UnknownEquipment")) + "  ·  " +
                        ProtectionSummary.Condition(component.Current, component.Maximum, textCulture()), 14, GraphUi.Ink);
                    GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 27, 0, -8, 0);
                    first = false;
                }
            }
        }

        string ConditionCaption(EquipmentSpec piece)
        {
            float? max = piece.MaxDurability ?? piece.OriginalMaxDurability;
            if (!max.HasValue) return "";
            return (piece.Durability ?? max.Value).ToString("0.##", textCulture()) + "/" + max.Value.ToString("0.##", textCulture());
        }

        bool ProtectionActive => !disposed && Active;

        void ChooseEquipment(EditorSlot slot, string[] path, RectTransform origin = null)
        {
            if (!ProtectionActive || slot.Locked || path.Length == 1 && !native.RootsReady || ToggleSelector(origin) || modal != null) return;
            ClearProtectionTip();
            var panel = ProtectionPopup("Simulator selector", origin, 430, 362);
            if (panel == null) return;
            TrackSelector(origin);
            var header = PopupRow(panel, "Available equipment heading", PopupInset, 37);
            GraphUi.Paint(header, GearBackground);
            RowLabel(header, 0, .37f, SlotCaption(slot), 15, GraphUi.Ink);
            var scroll = GraphUi.Scroll(panel, "Available equipment", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, PopupInset, PopupInset, -PopupInset, -49);
            var list = ContinuousRows.Attach(scroll, 39);
            var empty = ui.Label(panel, T("Editor.NoResults"), 15);
            EditorFlow.Place(empty.rectTransform, .03f, .95f, 44, 34);
            string query = "";
            Action bind = () =>
            {
                bool tiles = application.State.ProtectionTilePicker;
                var choices = slot.Choices.Where(item => GraphNumbers.Matches(query, item.Name, item.ShortName, item.Id)).ToArray();
                empty.gameObject.SetActive(choices.Length == 0);
                list.RowHeight(tiles ? 101 : 38);
                int columns = tiles ? 3 : 1;
                var entries = new List<ContinuousRows.Entry>();
                for (int i = 0; i < choices.Length; i += columns)
                {
                    int start = i;
                    entries.Add(new ContinuousRows.Entry(choices[start].Id, row =>
                    {
                        for (int j = 0; j < columns && start + j < choices.Length; j++)
                        {
                            var item = choices[start + j];
                            string name = item.LocalizedName ?? T("Editor.UnknownEquipment");
                            var candidate = Candidate(slot, item);
                            var summary = candidate.Summary;
                            var option = ui.Button(row, name, () => { CloseModal(); SelectEquipment(path, item.Id); }, 13, false, styled: false);
                            option.interactable = item.Supported;
                            var rect = EditorFlow.Rect(option);
                            GraphUi.ListCell(rect, j, columns);
                            var image = GraphUi.Rect("Choice image", rect);
                            var label = option.GetComponentInChildren<TMP_Text>();
                            if (tiles)
                            {
                                GraphUi.Anchor(image, 0, .13f, 1, .84f, 3, 0, -3, 0);
                                GraphUi.Anchor(label.rectTransform, 0, .80f, 1, 1, 4, 0, -4, 0);
                                label.text = item.LocalizedShortName ?? T("Editor.UnknownEquipment");
                            }
                            else
                            {
                                GraphUi.Anchor(image, 0, 0, 0, 1, 3, 1, 41, -1);
                                GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 45, 0, -111, 0);
                            }
                            if (item.Supported) ProtectionImage(image, item.Id, candidate.Spec);
                            Badge(rect, summary?.ArmorClass ?? item.ArmorClass, !tiles);
                            label.overflowMode = TextOverflowModes.Ellipsis;
                            float pristine = summary?.Components.Length > 0 ? summary.Current : item.Durability;
                            string count = pristine.ToString("0.##", textCulture());
                            var condition = ui.Label(rect, pristine <= 0 ? "" : tiles ? count :
                                string.Format(textCulture(), T("Editor.DurabilitySuffix"), count), 12, TextAlignmentOptions.MidlineRight);
                            GraphUi.Anchor(condition.rectTransform, 1, 0, 1, tiles ? .21f : 1, -106, 0, tiles ? -5 : -30, 0);
                        }
                    }));
                }
                list.Set(entries, false);
            };
            bind();

            var search = ui.Input(header, T("Editor.Search"), value => { query = value; bind(); }, search: true);
            GraphUi.Anchor(EditorFlow.Rect(search), .36f, 0, 1, 1, 0, 4, -111, -4);
            var mode = ui.Button(header, T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"), () =>
            {
                application.State.ProtectionTilePicker = !application.State.ProtectionTilePicker;
                application.QueueGraphSave();
                bind();
            }, 12);
            mode.gameObject.name = "Protection picker layout";
            GraphUi.Anchor(EditorFlow.Rect(mode), 1, 0, 1, 1, -107, 4, -37, -4);
            GraphUi.Anchor(GraphUi.CloseButton(header, CloseModal), 1, 0, 1, 1, -33, 4, -4, -4);
            mode.onClick.AddListener(() => mode.GetComponentInChildren<TMP_Text>().text = T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"));
        }

        RectTransform ProtectionPopup(string name, RectTransform origin, float width, float height, Vector2? pointer = null, bool framed = true)
        {
            if (!ProtectionActive) return null;
            var panel = PushPopup(name, 0, 0, 1, 1, framed);
            var overlay = modal.GetComponent<Image>();
            overlay.color = Color.clear;
            var backdrop = modal.gameObject.AddComponent<ProtectionBackdrop>();
            backdrop.Close = CloseModal;
            if (origin != null && !pointer.HasValue)
            {
                var ownerScroll = origin.GetComponentInParent<ScrollRect>();
                var ownerModal = modal;
                Rect lastBounds = default;
                Vector2 lastSize = default;
                backdrop.Follow = () =>
                {
                    if (ownerModal != modal) return;
                    if (origin == null || !origin.gameObject.activeInHierarchy) { CloseModal(); return; }
                    var bounds = PopupBounds(origin);
                    var size = root.rect.size;
                    if (!bounds.Overlaps(new Rect(Vector2.zero, size)) ||
                        ownerScroll != null && ownerScroll.viewport != null && !bounds.Overlaps(PopupBounds(ownerScroll.viewport)))
                    { CloseModal(); return; }
                    if (bounds == lastBounds && size == lastSize) return;
                    lastBounds = bounds;
                    lastSize = size;
                    float x = bounds.xMax + 5;
                    if (x + width > size.x - 4) x = bounds.xMin - width - 5;
                    PlaceWindow(panel, new Vector2(x, bounds.yMin), width, height);
                };
                backdrop.Follow();
            }
            else PlaceWindow(panel, pointer ?? new Vector2(root.rect.width * .32f, root.rect.height * .18f), width, height);
            if (panel == null || !panel.gameObject.activeInHierarchy) return null;
            panel.GetComponent<Image>().color = WindowBackground;
            // An empty area inside the panel must not bubble to the outside-close button.
            panel.gameObject.AddComponent<ProtectionCardInput>();
            return panel;
        }

        readonly Vector3[] popupCorners = new Vector3[4];

        Rect PopupBounds(RectTransform rect)
        {
            rect.GetWorldCorners(popupCorners);
            var min = FromRoot(popupCorners[0]);
            var max = min;
            for (int i = 1; i < popupCorners.Length; i++)
            {
                var corner = FromRoot(popupCorners[i]);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        RectTransform SelectorControl(Button button, RectTransform arrow = null)
        {
            var control = button.gameObject.AddComponent<SimulatorSelectorControl>();
            control.Button = button;
            control.Arrow = arrow;
            return EditorFlow.Rect(button);
        }

        sealed class VisorAction
        {
            internal string[] Path;
            internal EquipmentSpec Item;
            internal bool Lower;
        }

        VisorAction[] VisorActions(string[] path)
        {
            var spec = EditorDraft.At(Draft.Equipment, path);
            if (spec == null) return Array.Empty<VisorAction>();
            try
            {
                var item = new VirtualEquipmentBuilder(native.Create, false).CreatePresentation(spec);
                return FindVisors(item, spec, path).ToArray();
            }
            catch (Exception error) when (!(error is OutOfMemoryException))
            {
                RuntimeDiagnostics.Current?.Event("Protection context unavailable: " + error.GetType().Name);
                return Array.Empty<VisorAction>();
            }
        }

        static IEnumerable<VisorAction> FindVisors(Item item, EquipmentSpec spec, string[] path)
        {
            var shield = item.GetItemComponent<FaceShieldComponent>();
            var toggle = item.GetItemComponent<TogglableComponent>();
            if (item.Owner != null || item.StringTemplateId != spec.Template)
                throw new InvalidOperationException("Protection action requires the expected detached item");
            if (toggle != null && ReferenceEquals(shield?.Togglable, toggle))
                yield return new VisorAction { Path = path, Item = spec, Lower = !toggle.On };
            if (!(item is CompoundItem compound)) yield break;
            foreach (var child in spec.Children)
            {
                var installed = compound.Slots.SingleOrDefault(slot => slot.ID == child.Slot)?.ContainedItem;
                if (installed == null) continue;
                foreach (var action in FindVisors(installed, child, path.Concat(new[] { child.Slot }).ToArray()))
                    yield return action;
            }
        }

        void ApplyVisorAction(VisorAction expected)
        {
            var actual = VisorActions(expected.Path).SingleOrDefault(action => action.Path.SequenceEqual(expected.Path));
            if (actual == null || !ReferenceEquals(actual.Item, expected.Item) || actual.Lower != expected.Lower)
            {
                Error(new EditorIssue("Editor.ConflictChanged"));
                return;
            }
            Toggle(actual.Path, actual.Lower);
        }

        void OpenEquipmentActions(string[] path, EditorSlot slot, PointerEventData pointer)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, pointer.pressEventCamera, out var local);
            bool removable = !slot.Locked && !slot.Required;
            var actions = VisorActions(path);
            int count = 1 + (removable ? 1 : 0) + actions.Length;
            const float rowHeight = 29, gap = 2, inset = 3;
            float height = 2 * inset + (rowHeight + gap) * count - gap;
            float room = Mathf.Max(40, root.rect.height - 12);
            var menu = ProtectionPopup("Virtual equipment actions", null, actions.Length > 0 ? 315 : 191, Mathf.Min(room, height),
                new Vector2(local.x - root.rect.xMin, root.rect.yMax - local.y), framed: false);
            if (menu == null) return;
            menu.GetComponent<Image>().color = new Color32(0, 0, 0, 165);
            var panel = GraphUi.Rect("Equipment action rows", menu);
            GraphUi.Anchor(panel, 0, 0, 1, 1, inset, inset, -inset, -inset);
            if (height > room)
            {
                var scroll = GraphUi.Scroll(panel, "Virtual equipment actions scroll", false, true);
                GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1);
                GraphUi.AddVerticalScrollbar(scroll);
                panel = scroll.content;
                panel.sizeDelta = new Vector2(0, height - 2 * inset);
            }
            var flow = new EditorFlow(ui, panel, gap);
            AddEquipmentAction(flow, T("Editor.Inspect"), EditorSymbol.Kind.Inspect, () => Inspect(path));
            foreach (var action in actions)
            {
                string name = native.Describe(action.Item.Template)?.LocalizedName ?? T("Editor.UnknownEquipment");
                string caption = T(action.Lower ? "Editor.LowerVisor" : "Editor.RaiseVisor") + " · " + name;
                string detail = null;
                if (actions.Count(other => other.Item.Template == action.Item.Template) > 1)
                {
                    var route = Enumerable.Range(path.Length, action.Path.Length - path.Length + 1)
                        .Select(length => SlotAt(Draft.Equipment, action.Path.Take(length).ToArray())?.Name ?? T("Editor.AttachmentSlot"));
                    caption += " · " + string.Join(" / ", route);
                    detail = caption;
                }
                AddEquipmentAction(flow, caption, EditorSymbol.Kind.Eye, () => ApplyVisorAction(action), detail);
            }
            if (removable) AddEquipmentAction(flow, T("Editor.Remove"), EditorSymbol.Kind.Close, () => Remove(path));
        }

        void AddEquipmentAction(EditorFlow flow, string caption, EditorSymbol.Kind icon, Action action, string detail = null)
        {
            var row = flow.Row(29);
            var surface = EditorSymbol.Put(row, EditorSymbol.Kind.ChamferedPanel);
            surface.color = new Color32(43, 47, 47, 238);
            surface.raycastTarget = true;
            var button = GraphUi.CreateButton(surface, () => { CloseModal(); action(); });
            var iconRect = GraphUi.Rect("Action icon", surface.transform);
            GraphUi.Anchor(iconRect, 0, 0, 0, 1, 7, 0, 29, 0);
            EditorSymbol.Put(iconRect, icon);
            var label = ui.Label(surface.transform, caption.ToUpper(textCulture()), 16);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 36, 0, -9, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = 16;
            var hover = button.gameObject.AddComponent<GraphHover>();
            hover.Changed = over =>
            {
                if (over) ShowTip(detail ?? caption, EditorFlow.Rect(button));
                else ClearTip();
            };
        }

        internal void Inspect(string[] path) => InspectFrom(path, null);

        void InspectFrom(string[] path, RectTransform origin)
        {
            if (!ProtectionActive || modal != null || EditorDraft.At(Draft.Equipment, path) == null) return;
            ClearProtectionTip();
            var existing = inspections.FirstOrDefault(window => window.Path.SequenceEqual(path));
            if (existing != null) { FocusInspection(existing); return; }
            if (inspections.Count >= 6) { Error(new EditorIssue("Editor.InspectionLimit")); return; }
            try { if (protectionSkin == null) protectionSkin = PassiveEftVisuals.Load(PassiveEftVisuals.WindowKind.Inspect); }
            catch (Exception error) { Error(new EditorIssue("Editor.PassiveUnavailable", error.Message)); return; }
            if (inspectionLayer == null)
            {
                inspectionLayer = GraphUi.Rect("Virtual Inspect windows", root);
                GraphUi.Anchor(inspectionLayer, 0, 0, 1, 1);
            }
            var parent = inspections.FirstOrDefault(window => window.Path.SequenceEqual(path.Take(path.Length - 1)));
            var position = parent == null
                ? origin == null ? new Vector2(root.rect.width * .32f, 58) : FromRoot(origin.TransformPoint(origin.rect.max)) + new Vector2(17, 8)
                : parent.Position + new Vector2(-72, 64);
            var inspection = new ProtectionInspection { Path = path.ToArray(), Templates = ProtectionLineage(path), Position = position,
                Window = GraphUi.Rect("Native Inspect", inspectionLayer) };
            GraphUi.Paint(inspection.Window, WindowBackground, true);
            PassiveEftVisuals.Place(protectionSkin.Frame, inspection.Window, "Native Inspect frame");
            FocusInspection(inspection);
            RuntimeDiagnostics.Current?.Event("Inspect opened owned_windows=" + inspections.Count);
            inspection.Position = PlaceWindow(inspection.Window, inspection.Position, 540, 527);
            RefreshInspections();
        }

        void FocusInspection(ProtectionInspection inspection)
        {
            if (inspections.LastOrDefault() != inspection) ClearProtectionTip();
            inspections.Remove(inspection);
            inspections.Add(inspection);
            inspection.Window.SetAsLastSibling();
            selectedPath = inspection.Path;
        }

        void CloseInspection(ProtectionInspection inspection)
        {
            if (!inspections.Remove(inspection)) return;
            ClearProtectionTip();
            DestroyPopup(inspection.Window);
            RuntimeDiagnostics.Current?.Event("Inspect closed owned_windows=" + inspections.Count);
            selectedPath = inspections.LastOrDefault()?.Path ?? Array.Empty<string>();
        }

        void InvalidateInspections(string[] path)
        {
            foreach (var inspection in inspections.Where(value => value.Path.Take(path.Length).SequenceEqual(path)).ToArray())
                CloseInspection(inspection);
        }

        Vector2 FromRoot(Vector3 world)
        {
            var local = root.InverseTransformPoint(world);
            return new Vector2(local.x - root.rect.xMin, root.rect.yMax - local.y);
        }

        Vector2 PlaceWindow(RectTransform panel, Vector2 position, float width, float height)
        {
            width = Mathf.Clamp(width, 1, Mathf.Max(1, root.rect.width - 8));
            height = Mathf.Clamp(height, 1, Mathf.Max(1, root.rect.height - 8));
            position.x = Mathf.Clamp(position.x, 4, Mathf.Max(4, root.rect.width - width - 4));
            position.y = Mathf.Clamp(position.y, 4, Mathf.Max(4, root.rect.height - height - 4));
            GraphUi.Top(panel, position.x, position.y, width, height);
            return position;
        }

        readonly List<RaycastResult> windowHits = new List<RaycastResult>();

        void ConstrainInspections()
        {
            var events = EventSystem.current;
            if (inspections.Count > 1 && modal == null && events != null && Input.GetMouseButtonDown(0))
            {
                events.RaycastAll(new PointerEventData(events) { position = Input.mousePosition }, windowHits);
                if (windowHits.Count > 0)
                {
                    var hit = windowHits[0].gameObject.transform;
                    var focused = inspections.LastOrDefault(inspection => hit.IsChildOf(inspection.Window));
                    if (focused != null && focused != inspections.Last()) FocusInspection(focused);
                }
            }
            if (windowViewport == root.rect.size) return;
            windowViewport = root.rect.size;
            foreach (var inspection in inspections)
            {
                var previousSize = inspection.Window.rect.size;
                inspection.Position = PlaceWindow(inspection.Window, inspection.Position, 540, 527);
                if (inspection.Shown != null && (inspection.Window.rect.size - previousSize).sqrMagnitude > .25f)
                    RenderInspection(inspection, inspection.Shown);
            }
        }

        string[] ProtectionLineage(string[] path) => Enumerable.Range(1, path.Length)
            .Select(length => EditorDraft.At(Draft.Equipment, path.Take(length).ToArray())?.Template).ToArray();

        void RefreshInspections()
        {
            foreach (var inspection in inspections.ToArray())
            {
                var piece = EditorDraft.At(Draft.Equipment, inspection.Path);
                if (ReferenceEquals(piece, inspection.Shown)) continue;
                if (piece == null || !ProtectionLineage(inspection.Path).SequenceEqual(inspection.Templates))
                    CloseInspection(inspection);
                else RenderInspection(inspection, piece);
            }
        }

        void RenderInspection(ProtectionInspection inspection, EquipmentSpec piece)
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionRebuild))
                KeepProtectionArt(inspection.Content, () => BuildInspection(inspection, piece));
        }

        void BuildInspection(ProtectionInspection inspection, EquipmentSpec piece)
        {
            float scrollOffset = inspection.Scroll?.content.anchoredPosition.y ?? 0;
            if (protectionTipOwner != null && inspection.Content != null && protectionTipOwner.IsChildOf(inspection.Content))
                ClearProtectionTip();
            // Preserve the passive frame and window transform while rebuilding the content.
            DestroyPopup(inspection.Content);
            var item = native.Describe(piece.Template);
            var panel = inspection.Content = GraphUi.Rect("Inspect content", inspection.Window);
            GraphUi.Anchor(panel, 0, 0, 1, 1, 2, 2, -2, -2);
            if (!ReferenceEquals(inspection.Shown, piece))
            {
                inspection.Shown = piece;
                inspection.Characteristics = null;
                inspection.CharacteristicsIssue = null;
                if (item?.Supported == true)
                {
                    try { inspection.Characteristics = Characteristics(piece); }
                    catch (Exception issue) when (!(issue is OutOfMemoryException)) { inspection.CharacteristicsIssue = NativeEditorData.Issue(issue); }
                }
            }
            var title = GraphUi.Rect("Inspect title bar", panel);
            EditorFlow.Place(title, 0, 1, 0, InspectHeaderHeight);
            GraphUi.Paint(title, GraphUi.Panel, true);
            var inspectIcon = GraphUi.Rect("Inspect title icon", title);
            GraphUi.Anchor(inspectIcon, 0, 0, 0, 1, 3, 1, 21, -1);
            EditorSymbol.Put(inspectIcon, EditorSymbol.Kind.Inspect);
            string slotCaption = InspectionCaption(inspection.Path);
            var caption = ui.Label(title, item?.LocalizedName ?? slotCaption, 14);
            GraphUi.Anchor(caption.rectTransform, 0, 0, 1, 1, 24, 0, -38, 0);
            var drag = title.gameObject.AddComponent<ProtectionWindowInput>();
            drag.Focus = () => FocusInspection(inspection);
            drag.Move = data =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, data.position, data.pressEventCamera, out var current) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, data.position - data.delta, data.pressEventCamera, out var old)) return;
                var delta = current - old;
                inspection.Position = PlaceWindow(inspection.Window, inspection.Position + new Vector2(delta.x, -delta.y), 540, 527);
            };
            var close = GraphUi.Rect("Close", title);
            GraphUi.Anchor(close, 1, 0, 1, 1, -33, 1, -2, -1);
            var closeButton = GraphUi.Button(close, () => CloseInspection(inspection));
            closeButton.image.color = Color.clear;
            var closeSurface = EditorSymbol.Put(close, EditorSymbol.Kind.ChamferedPanel);
            closeSurface.color = new Color32(102, 47, 49, 255);
            closeButton.targetGraphic = closeSurface;
            EditorSymbol.Put(close, EditorSymbol.Kind.Close);
            var scroll = GraphUi.Scroll(panel, "Inspect characteristics and attachments", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 6, 5, -4, -InspectHeaderHeight - 3);
            GraphUi.AddVerticalScrollbar(scroll);
            scroll.onValueChanged.AddListener(_ =>
            {
                if (protectionTipOwner != null && protectionTipOwner.IsChildOf(scroll.content)) ClearProtectionTip();
            });
            inspection.Scroll = scroll;
            var flow = new EditorFlow(ui, scroll.content);
            var preview = flow.Row(140, WindowBackground);
            var stripe = CommonSlotArt().Background;
            if (stripe != null)
            {
                var background = GraphUi.Rect("Inspect preview backdrop", preview);
                GraphUi.Anchor(background, 0, 0, 1, 1);
                CopySprite(background, stripe, new Color32(71, 76, 77, 255));
            }
            var slotLabel = ui.Label(preview, slotCaption, 12);
            slotLabel.gameObject.name = "Inspect slot label";
            slotLabel.color = GraphUi.Muted;
            GraphUi.Anchor(slotLabel.rectTransform, 0, 1, .63f, 1, 7, -23, -8, -1);
            var characteristics = inspection.Characteristics;
            var picture = GraphUi.Rect("Detached native item preview", preview);
            GraphUi.Anchor(picture, .19f, .04f, .81f, 1, 0, 0, 0, -21);
            if (item?.Supported == true) ProtectionImage(picture, piece.Template, piece);
            if (characteristics != null) DrawCharacteristics(flow, preview, inspection);
            if (inspection.CharacteristicsIssue != null) flow.Wrapped(inspection.CharacteristicsIssue.Text(text), GraphUi.Negative, 13);
            if (characteristics?.HasOwnArmor == true && piece.OriginalMaxDurability.HasValue)
                DrawDurability(flow, inspection.Path, piece);
            if (piece.Toggle.HasValue)
            {
                var toggle = flow.Row(32, GearBackground);
                RowLabel(toggle, .012f, .60f, T("Editor.Toggle"), 15, GraphUi.Ink);
                Button(toggle, .61f, 1, T(piece.Toggle.Value ? "Editor.On" : "Editor.Off"), () => Toggle(inspection.Path, !piece.Toggle.Value));
            }
            if (item?.Supported == true) DrawAttachments(flow, item, inspection.Path);
            if (!string.IsNullOrWhiteSpace(characteristics?.Description))
                InspectionText(flow, inspection, characteristics.Description, false);
            flow.End();
            float overflow = Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height);
            // Only the right edge depends on overflow. Content height is measured at the narrower width.
            GraphUi.Anchor(scroll.viewport, 0, 0, 1, 1, 0, 0, overflow > 0 ? -19 : 0, 0);
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(scrollOffset, 0, overflow));
        }

        string InspectionCaption(string[] path) => SlotAt(Draft.Equipment, path)?.Name ??
            T(path.Length > 1 ? "Editor.AttachmentSlot" : "Editor.Root." + path[0]);

        void DrawCharacteristics(EditorFlow flow, RectTransform preview, ProtectionInspection inspection)
        {
            var values = inspection.Characteristics;
            var weight = ui.Label(preview, values.Weight.ToString("F3", textCulture()) + " kg", 14, TextAlignmentOptions.MidlineRight);
            GraphUi.Anchor(weight.rectTransform, .64f, 1, 1, 1, 0, -24, -6, 0);
            var weightIcon = EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(EItemAttributeId.Weight) ?? protectionSkin.Weight;
            if (weightIcon != null)
            {
                var icon = GraphUi.Rect("Native weight icon", preview);
                float left = weight.GetPreferredValues().x + 9;
                GraphUi.Anchor(icon, 1, 1, 1, 1, -left - 17, -19, -left, -3);
                CopySprite(icon, weightIcon, Color.white).preserveAspect = true;
            }
            int split = (values.Lines.Length + 1) / 2;
            for (int i = 0; i < split; i++)
            {
                var row = flow.Row(23);
                for (int j = 0; j < 2; j++)
                {
                    int index = i + split * j;
                    if (index >= values.Lines.Length) break;
                    DrawCharacteristicCell(row, inspection, values.Lines[index], j);
                }
                for (int j = 0; j < 2; j++)
                {
                    int index = i + split * j;
                    if (index >= values.Lines.Length) break;
                    var data = values.Lines[index];
                    if (data.ArmorClass || data.ArmorAreas || !inspection.Expanded.Contains(data.Name)) continue;
                    foreach (var detail in data.Details) InspectionText(flow, inspection, detail, true);
                }
            }
        }

        void DrawCharacteristicCell(RectTransform row, ProtectionInspection inspection, ProtectionCharacteristics.Line data, int column)
        {
            var cell = GraphUi.Rect("Native characteristic " + data.Name, row);
            GraphUi.Anchor(cell, column * .5f, 0, (column + 1) * .5f, 1, 0, 0, -4, 0);
            GraphUi.Paint(cell, GearBackground, true);
            if (data.Icon != null)
            {
                var icon = GraphUi.Rect("Native characteristic icon", cell);
                GraphUi.Anchor(icon, 0, 0, 0, 1, 3, 2, 18, -2);
                CopySprite(icon, data.Icon, Color.white).preserveAspect = true;
            }
            RowLabel(cell, .085f, .65f, data.Name.ToUpper(textCulture()), 12, GraphUi.Ink).overflowMode = TextOverflowModes.Ellipsis;
            var value = RowLabel(cell, .57f, 1, data.ShowValue ? data.Value : "", 12, data.ValueColor);
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.richText = true;
            value.overflowMode = TextOverflowModes.Ellipsis;
            bool hasDetails = data.ArmorClass ? inspection.Characteristics.Summary.Components.Length > 0 : data.Details.Length > 0;
            if (!hasDetails) return;
            GraphUi.Anchor(value.rectTransform, .57f, 0, 1, 1, 0, 0, -27, 0);
            if (data.ArmorClass || data.ArmorAreas)
            {
                var affordance = GraphUi.Rect("Characteristic hover chevron", cell);
                GraphUi.Anchor(affordance, 1, 0, 1, 1, -23, 1, -4, -1);
                var hoverChevron = EditorSymbol.Put(affordance, EditorSymbol.Kind.Chevron);
                hoverChevron.raycastTarget = false;
                var hover = cell.gameObject.AddComponent<ProtectionDetailHover>();
                hover.Enter = pointer => ShowCharacteristicTip(cell, inspection, data, pointer);
                hover.Exit = () => ClearProtectionTip(cell);
                return;
            }
            var button = ui.Button(cell, "", () =>
            {
                if (!inspection.Expanded.Add(data.Name)) inspection.Expanded.Remove(data.Name);
                RenderInspection(inspection, inspection.Shown);
            }, 13);
            button.gameObject.name = "Expand " + data.Name;
            GraphUi.Anchor(EditorFlow.Rect(button), 1, 0, 1, 1, -23, 1, -4, -1);
            var chevron = EditorSymbol.Put(EditorFlow.Rect(button), EditorSymbol.Kind.Chevron);
            if (inspection.Expanded.Contains(data.Name)) chevron.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
        }

        void InspectionText(EditorFlow flow, ProtectionInspection inspection, string value, bool characteristic)
        {
            var row = flow.Row(0, characteristic ? (Color?)GearBackground : null);
            var label = RowLabel(row, 0, 1, value, 13, GraphUi.Ink);
            label.enableWordWrapping = true;
            label.richText = characteristic;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, characteristic ? 11 : 8, 1, -9, -1);
            // Measure at the narrower viewport so toggling the scrollbar cannot trigger a second layout decision.
            float width = Mathf.Max(30, inspection.Window.rect.width - 55);
            float height = Mathf.Max(20, label.GetPreferredValues(value, width, 0).y + 3);
            flow.ResizeLast(row, height);
        }

        void DrawAttachments(EditorFlow flow, EditorItem item, string[] path)
        {
            var slots = native.Attachments(item.Id);
            if (slots.Length == 0) return;
            const int columns = 5;
            for (int first = 0; first < slots.Length; first += columns)
            {
                var row = flow.Row(104);
                for (int i = first; i < Math.Min(first + columns, slots.Length); i++)
                {
                    var slot = slots[i];
                    float left = (float)(i - first) / columns;
                    var card = GraphUi.Rect("Attachment slot " + slot.Id, row);
                    GraphUi.Anchor(card, left, 0, left + 1f / columns, 1, 1, 0, -2, 0);
                    DrawProtectionCard(card, slot, path.Concat(new[] { slot.Id }).ToArray(), true);
                }
            }
        }

        void DrawDurability(EditorFlow flow, string[] path, EquipmentSpec piece)
        {
            float maximum = piece.MaxDurability ?? piece.OriginalMaxDurability.Value;
            float current = piece.Durability ?? maximum;
            var row = flow.Row(29, GearBackground);
            var track = GraphUi.Rect("Virtual durability slider", row);
            GraphUi.Anchor(track, 0, 0, 1, 1, 1, 1, -1, -1);
            var surface = CopySprite(track, protectionSkin.ConditionTrack?.sprite, new Color32(35, 40, 42, 255), true);
            if (protectionSkin.ConditionTrack?.sprite != null) surface.color = protectionSkin.ConditionTrack.color;
            var fill = GraphUi.Rect("Durability fill", track);
            GraphUi.Anchor(fill, 0, 0, 1, 1);
            var fillImage = CopySprite(fill, protectionSkin.ConditionFill?.sprite, new Color32(93, 104, 98, 255));
            if (protectionSkin.ConditionFill?.sprite != null) fillImage.color = protectionSkin.ConditionFill.color;
            var slider = track.gameObject.AddComponent<ProtectionDurabilitySlider>();
            slider.targetGraphic = surface;
            slider.fillRect = fill;
            slider.minValue = 0;
            slider.maxValue = maximum;
            slider.SetValueWithoutNotify(current);
            slider.interactable = maximum > 0;
            RowLabel(track, 0, .7f, T("Editor.Durability").ToUpper(textCulture()), 13, GraphUi.Ink);
            var condition = RowLabel(track, .7f, 1, ConditionCaption(piece), 13, GraphUi.Ink);
            condition.alignment = TextAlignmentOptions.MidlineRight;
            slider.onValueChanged.AddListener(value => condition.text = value.ToString("0.##", textCulture()) + "/" +
                maximum.ToString("0.##", textCulture()));
            slider.Committed = value => { if (value != current) SetCondition(path, value, maximum); };
        }
    }

    internal sealed class ProtectionBackdrop : MonoBehaviour, IPointerClickHandler
    {
        internal Action Close;
        internal Action Follow;
        internal Action<PointerEventData> Pressed;
        void LateUpdate() => Follow?.Invoke();
        public void OnPointerClick(PointerEventData pointer)
        {
            if (pointer.button != PointerEventData.InputButton.Left) return;
            if (Pressed == null) Close?.Invoke();
            else Pressed(pointer);
        }
    }

    internal sealed class SimulatorSelectorControl : MonoBehaviour
    {
        internal Button Button;
        internal RectTransform Arrow;
        internal void ShowOpen(bool open)
        {
            if (Arrow != null) GraphUi.DropdownOpen(Arrow, open);
        }
    }

    internal sealed class ProtectionCardInput : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action Inspect, Delete, Select;
        float openAt = float.PositiveInfinity;
        internal Action<bool> Tooltip;
        internal Func<bool> OwnsInput;
        internal Action<PointerEventData> Context;
        bool hovered;
        readonly List<RaycastResult> targets = new List<RaycastResult>();

        public void OnPointerEnter(PointerEventData pointer) { hovered = true; Tooltip?.Invoke(true); }
        public void OnPointerExit(PointerEventData pointer) { hovered = false; Tooltip?.Invoke(false); }
        public void OnPointerDown(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Left) openAt = float.PositiveInfinity;
        }

        public void OnPointerClick(PointerEventData pointer)
        {
            if (OwnsInput?.Invoke() != true) return;
            if (pointer.button == PointerEventData.InputButton.Right)
            {
                openAt = float.PositiveInfinity;
                Context?.Invoke(pointer);
            }
            else if (pointer.button == PointerEventData.InputButton.Left)
            {
                if (Inspect != null && pointer.clickCount > 0 && pointer.clickCount % 2 == 0)
                {
                    openAt = float.PositiveInfinity;
                    Inspect();
                }
                else if (Select != null)
                {
                    if (Inspect == null) Select();
                    else openAt = Time.unscaledTime + .32f;
                }
            }
        }

        void OnDisable()
        {
            hovered = false;
            openAt = float.PositiveInfinity;
            Tooltip?.Invoke(false);
            targets.Clear();
        }

        internal static bool IsEditing(GameObject selected)
        {
            if (selected == null) return false;
            var input = selected.GetComponent<TMP_InputField>();
            return input != null && input.isFocused;
        }

        void Update()
        {
            if (Time.unscaledTime >= openAt)
            {
                openAt = float.PositiveInfinity;
                if (OwnsInput?.Invoke() == true) Select?.Invoke();
            }
            if (!hovered || Delete == null || !Input.GetKeyDown(KeyCode.Delete) || OwnsInput?.Invoke() != true) return;
            var events = EventSystem.current;
            var context = ItemUiContext.Instance;
            if (events == null || !events.isActiveAndEnabled || context == null || context.CurrentItemContext != null ||
                PassiveEftVisuals.Get(context, "_dragItemContext") != null || IsEditing(events.currentSelectedGameObject)) return;
            targets.Clear();
            events.RaycastAll(new PointerEventData(events) { position = Input.mousePosition }, targets);
            bool overCard = targets.Count > 0 && targets[0].gameObject == gameObject;
            targets.Clear();
            if (overCard) Delete();
        }
    }

    internal sealed class SimulatorSlotHeader : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerClickHandler
    {
        internal ProtectionCardInput Card;
        internal Func<bool> Open;
        internal Image Idle, Selected;
        internal Graphic Arrow;
        internal TMP_Text Label;
        internal bool Locked;
        bool hovered, wasOpen;

        public void OnPointerEnter(PointerEventData pointer) { hovered = true; UpdateVisual(); }
        public void OnPointerExit(PointerEventData pointer) { hovered = false; UpdateVisual(); }
        public void OnPointerDown(PointerEventData pointer) => Card.OnPointerDown(pointer);
        public void OnPointerClick(PointerEventData pointer) => Card.OnPointerClick(pointer);
        void LateUpdate() { if (wasOpen != Open()) UpdateVisual(); }

        internal void UpdateVisual()
        {
            wasOpen = Open();
            bool highlight = !Locked && (hovered || wasOpen);
            Idle.gameObject.SetActive(!highlight);
            Selected.gameObject.SetActive(highlight);
            Label.color = GraphUi.Ink;
            if (Arrow == null) return;
            Arrow.rectTransform.localRotation = wasOpen ? Quaternion.Euler(0, 0, 180) : Quaternion.identity;
        }
    }

    internal sealed class ProtectionWindowInput : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        internal Action Focus;
        internal Action<PointerEventData> Move;
        public void OnPointerDown(PointerEventData pointer) => Focus?.Invoke();
        public void OnDrag(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Left) Move?.Invoke(pointer);
        }
    }

    internal sealed class ProtectionDetailHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action<PointerEventData> Enter;
        internal Action Exit;
        internal static bool OwnsPointer(RectTransform owner, PointerEventData pointer)
        {
            var hit = pointer.pointerCurrentRaycast.gameObject;
            return hit != null && hit.transform.IsChildOf(owner);
        }

        public void OnPointerEnter(PointerEventData pointer) => Enter?.Invoke(pointer);
        public void OnPointerExit(PointerEventData pointer) => Exit?.Invoke();
        void OnDisable() => Exit?.Invoke();
    }

    internal sealed class ProtectionDurabilitySlider : Slider
    {
        internal Action<float> Committed;
        public override void OnPointerUp(PointerEventData eventData)
        {
            base.OnPointerUp(eventData);
            if (eventData.button == PointerEventData.InputButton.Left && IsInteractable()) Committed?.Invoke(value);
        }
        public override void OnMove(AxisEventData eventData)
        {
            var previous = value;
            base.OnMove(eventData);
            if (value != previous) Committed?.Invoke(value);
        }
    }
}
