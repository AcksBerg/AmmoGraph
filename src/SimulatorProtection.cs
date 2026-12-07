using System;
using System.Collections.Generic;
using System.Linq;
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
        readonly List<ProtectionInspection> inspections = new List<ProtectionInspection>();
        Dictionary<string, ProtectionSlotArt> protectionArtwork;
        RectTransform inspectionLayer;
        PassiveEftVisuals.Artwork protectionSkin;
        readonly ProtectionSlotArt.Assets slotAssets = new ProtectionSlotArt.Assets();
        Vector2 windowViewport;

        sealed class ProtectionInspection
        {
            internal string[] Path, Templates;
            internal EquipmentSpec Shown;
            internal RectTransform Window;
            internal ScrollRect Scroll;
            internal Vector2 Position;
            internal ProtectionCharacteristics Characteristics;
            internal EditorIssue CharacteristicsIssue;
            internal readonly HashSet<string> Expanded = new HashSet<string>();
        }

        void DrawEquipment(EditorFlow flow)
        {
            var slots = native.Roots();
            if (protectionArtwork == null)
            {
                try
                {
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionArtwork))
                        protectionArtwork = ProtectionSlotArt.Read(slots);
                }
                catch (Exception issue) { log?.Invoke(issue.Message); protectionArtwork = new Dictionary<string, ProtectionSlotArt>(); }
            }
            flow.Text(T("Editor.Roots"), 34, 20, GraphUi.Accent);
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionCards))
            {
                DrawGearRow(flow, slots, TopGear);
                DrawGearRow(flow, slots, BottomGear);
            }
            foreach (var piece in Draft.Equipment.Where(item => !slots.Any(slot => slot.Id == item.Slot)))
            {
                var row = flow.Row(49);
                RowLabel(row, 0, .69f, T("Editor.UnknownEquipment"), 16, GraphUi.Negative);
                Button(row, .7f, 1, T("Editor.Remove"), () => Remove(new[] { piece.Slot }));
            }
        }

        void DrawGearRow(EditorFlow flow, EditorSlot[] slots, string[] ids)
        {
            var row = flow.Row(175);
            float width = Mathf.Clamp(content.viewport.rect.width / 3 - 10, 78, 162);
            for (int i = 0; i < ids.Length; i++)
            {
                var slot = slots.FirstOrDefault(value => value.Id == ids[i]);
                if (slot == null) continue;
                var card = GraphUi.Rect("Equipment slot " + slot.Id, row);
                GraphUi.Top(card, 8 + i * (width + 9), 0, width, 166);
                DrawProtectionCard(card, slot, new[] { slot.Id }, false);
            }
        }

        void DrawProtectionCard(RectTransform card, EditorSlot slot, string[] path, bool attachment)
        {
            var piece = EditorDraft.At(Draft.Equipment, path);
            var item = piece == null ? null : native.Describe(piece.Template);
            ProtectionSlotArt artwork = null;
            if (!attachment) protectionArtwork?.TryGetValue(path[0], out artwork);
            float headerHeight = attachment ? 23 : 27;
            var header = GraphUi.Rect("Slot header", card);
            GraphUi.Anchor(header, 0, 1, 1, 1, 0, -headerHeight, 0, 0);
            CopySprite(header, artwork?.Header, artwork?.Header == null ? (Color)new Color32(51, 56, 55, 255) : Color.white);
            var slotName = RowLabel(header, 0, 1, SlotCaption(slot), attachment ? 12 : 15, GraphUi.Ink);
            GraphUi.Anchor(slotName.rectTransform, 0, 0, 1, 1, 4, 0, -25, 0);
            if (slot.Locked)
            {
                var locked = GraphUi.Rect("Integrated slot", header);
                GraphUi.Anchor(locked, 1, 0, 1, 1, -24, 1, -2, -1);
                EditorSymbol.Put(locked, EditorSymbol.Kind.Lock);
            }
            else
            {
                var available = ui.Button(header, "", () => ChooseEquipment(slot, path, card), 20);
                available.gameObject.name = "Available " + slot.Id;
                var icon = GraphUi.Rect("Slot chevron", available.transform);
                GraphUi.Anchor(icon, 0, .13f, 1, .87f, 4, 0, -4, 0);
                if (artwork?.Chevron != null) CopySprite(icon, artwork.Chevron, Color.white).preserveAspect = true;
                else EditorSymbol.Put(icon, EditorSymbol.Kind.Chevron);
                GraphUi.Anchor(EditorFlow.Rect(available), 1, 0, 1, 1, -24, 1, -2, -1);
            }
            var tile = GraphUi.Rect("Item " + slot.Id, card);
            GraphUi.Anchor(tile, 0, 0, 1, 1, 0, 0, 0, -headerHeight);
            var backing = attachment ? protectionSkin?.Row : null;
            var background = backing?.sprite ?? artwork?.Background;
            CopySprite(tile, background, background == null ? (Color)GearBackground : Color.white, piece != null);
            var illustration = GraphUi.Rect("Item illustration", tile);
            GraphUi.Anchor(illustration, .08f, .22f, .92f, .78f);
            if (item?.Supported == true) ProtectionImage(illustration, item.Id, piece);
            else if (piece == null && (attachment ? slotAssets.Empty(slot) : artwork?.Empty) is Sprite empty)
                CopySprite(illustration, empty, new Color32(171, 183, 184, 142)).preserveAspect = true;
            else if (piece == null)
                RowLabel(illustration, 0, 1, T(slot.Required ? "Editor.RequiredChip" : "Editor.Empty"), 12,
                    slot.Required ? GraphUi.Negative : GraphUi.Muted);
            if (piece == null) return;
            var caption = slot.Locked ? "" : item?.LocalizedShortName ?? (attachment ? "" : T("Editor.UnknownEquipment"));
            var label = ui.Label(tile, caption, attachment ? 11 : 14, TextAlignmentOptions.MidlineRight);
            label.overflowMode = TextOverflowModes.Ellipsis;
            GraphUi.Anchor(label.rectTransform, 0, 1, 1, 1, 4, -22, -4, 0);
            Badge(tile, item, slot.Locked);
            var condition = ui.Label(tile, ConditionCaption(piece), attachment ? 11 : 14, TextAlignmentOptions.MidlineRight);
            GraphUi.Anchor(condition.rectTransform, 0, 0, 1, 0, 24, 0, -5, 21);
            var input = tile.gameObject.AddComponent<ProtectionCardInput>();
            input.OwnsInput = () => ProtectionActive && modal == null && tile != null && tile.gameObject.activeInHierarchy;
            input.Inspect = () => InspectFrom(path, card);
            input.Context = pointer => OpenEquipmentActions(path, slot, pointer);
            if (!slot.Locked && !slot.Required)
                input.Delete = () => Remove(path);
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

        void Badge(RectTransform parent, EditorItem item, bool locked)
        {
            var sprite = slotAssets.Badge(item, locked);
            if (sprite == null) return;
            var badge = GraphUi.Rect("Native armor class badge", parent);
            GraphUi.Anchor(badge, 0, 0, 0, 0, 3, 2, 22, 21);
            CopySprite(badge, sprite, Color.white).preserveAspect = true;
        }

        void ProtectionImage(RectTransform parent, string template, EquipmentSpec configuration = null)
        {
            var image = GraphUi.Paint(parent, Color.white);
            image.preserveAspect = true;
            image.enabled = false;
            parent.gameObject.AddComponent<EditorThumbnail>().Bind(art, image, template, true, configuration, native.Create);
        }

        string ConditionCaption(EquipmentSpec piece)
        {
            float? max = piece.MaxDurability ?? piece.OriginalMaxDurability;
            if (!max.HasValue) return "";
            return (piece.Durability ?? max.Value).ToString("0.##", textCulture()) + "/" + max.Value.ToString("0.##", textCulture());
        }

        bool ProtectionActive => !disposed && Active && section == 0;

        void ChooseEquipment(EditorSlot slot, string[] path, RectTransform origin = null)
        {
            if (!ProtectionActive || slot.Locked) return;
            var panel = ProtectionPopup("Simulator selector", origin, 430, 362);
            if (panel == null) return;
            var header = GraphUi.Rect("Available equipment heading", panel);
            EditorFlow.Place(header, 0, 1, 0, 37);
            GraphUi.Paint(header, GearBackground);
            RowLabel(header, 0, .37f, SlotCaption(slot), 15, GraphUi.Ink);
            var scroll = GraphUi.Scroll(panel, "Available equipment", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 4, 4, -4, -41);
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
                            if (!tiles && item.ArmorClass > 0) name += " " + string.Format(textCulture(), T("Editor.ClassSuffix"), item.ArmorClass);
                            var option = ui.Button(row, name, () => { CloseModal(); SelectEquipment(path, item.Id); }, 13, false);
                            option.interactable = item.Supported;
                            var rect = EditorFlow.Rect(option);
                            GraphUi.Anchor(rect, (float)j / columns, 0, (float)(j + 1) / columns, 1, 1, 1, -2, -1);
                            var image = GraphUi.Rect("Choice image", rect);
                            var label = option.GetComponentInChildren<TMP_Text>();
                            if (tiles)
                            {
                                GraphUi.Anchor(image, .1f, .15f, .9f, .80f);
                                GraphUi.Anchor(label.rectTransform, 0, .80f, 1, 1, 4, 0, -4, 0);
                                label.text = item.LocalizedShortName ?? T("Editor.UnknownEquipment");
                                Badge(rect, item, false);
                            }
                            else
                            {
                                GraphUi.Anchor(image, 0, 0, 0, 1, 3, 1, 41, -1);
                                GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 45, 0, -90, 0);
                            }
                            if (item.Supported) ProtectionImage(image, item.Id);
                            label.overflowMode = TextOverflowModes.Ellipsis;
                            var condition = ui.Label(rect, item.Durability <= 0 ? "" : tiles ? item.Durability.ToString(textCulture()) :
                                string.Format(textCulture(), T("Editor.DurabilitySuffix"), item.Durability), 12, TextAlignmentOptions.MidlineRight);
                            GraphUi.Anchor(condition.rectTransform, 1, 0, 1, tiles ? .21f : 1, -86, 0, -5, 0);
                        }
                    }));
                }
                list.Set(entries, false);
            };
            bind();

            var search = ui.Input(header, T("Editor.Search"), value => { query = value; bind(); });
            GraphUi.Anchor(EditorFlow.Rect(search), .36f, 0, .75f, 1, 0, 4, -2, -4);
            var mode = ui.Button(header, T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"), () =>
            {
                application.State.ProtectionTilePicker = !application.State.ProtectionTilePicker;
                application.QueueGraphSave();
                bind();
            }, 12);
            mode.gameObject.name = "Protection picker layout";
            GraphUi.Anchor(EditorFlow.Rect(mode), .75f, 0, .93f, 1, 0, 4, -2, -4);
            var close = ui.Button(header, "×", CloseModal, 16);
            close.gameObject.name = "Close";
            GraphUi.Anchor(EditorFlow.Rect(close), .93f, 0, 1, 1, 0, 4, -2, -4);
            mode.onClick.AddListener(() => mode.GetComponentInChildren<TMP_Text>().text = T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"));
        }

        RectTransform ProtectionPopup(string name, RectTransform origin, float width, float height, Vector2? pointer = null)
        {
            if (!ProtectionActive) return null;
            var panel = PushPopup(name, 0, 0, 1, 1);
            var overlay = modal.GetComponent<Image>();
            overlay.color = Color.clear;
            modal.gameObject.AddComponent<ProtectionBackdrop>().Close = CloseModal;
            var local = origin == null ? new Vector2(root.rect.width * .32f, root.rect.height * .18f) :
                FromRoot(origin.TransformPoint(origin.rect.max));
            if (pointer.HasValue) local = pointer.Value;
            else if (local.x + width > root.rect.width && origin != null)
                local.x = FromRoot(origin.TransformPoint(origin.rect.min)).x - width;
            PlaceWindow(panel, local, width, height);
            panel.GetComponent<Image>().color = WindowBackground;
            // An empty area inside the panel must not bubble to the outside-close button.
            panel.gameObject.AddComponent<ProtectionCardInput>();
            return panel;
        }

        void OpenEquipmentActions(string[] path, EditorSlot slot, PointerEventData pointer)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, pointer.pressEventCamera, out var local);
            var menu = ProtectionPopup("Virtual equipment actions", null, 191, slot.Locked || slot.Required ? 38 : 72,
                new Vector2(local.x - root.rect.xMin, root.rect.yMax - local.y));
            if (menu == null) return;
            var inspect = ui.Button(menu, T("Editor.Inspect"), () => { CloseModal(); Inspect(path); }, 15, false);
            EditorFlow.Place(EditorFlow.Rect(inspect), .02f, .98f, 3, 31);
            if (slot.Locked || slot.Required) return;
            var remove = ui.Button(menu, T("Editor.Remove"), () => { CloseModal(); Remove(path); }, 15, false);
            EditorFlow.Place(EditorFlow.Rect(remove), .02f, .98f, 37, 31);
        }

        internal void Inspect(string[] path) => InspectFrom(path, null);

        void InspectFrom(string[] path, RectTransform origin)
        {
            if (!ProtectionActive || modal != null || EditorDraft.At(Draft.Equipment, path) == null) return;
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
            inspections.Remove(inspection);
            inspections.Add(inspection);
            inspection.Window.SetAsLastSibling();
            selectedPath = inspection.Path;
        }

        void CloseInspection(ProtectionInspection inspection)
        {
            if (!inspections.Remove(inspection)) return;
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
                float previousWidth = inspection.Window.rect.width;
                inspection.Position = PlaceWindow(inspection.Window, inspection.Position, 540, 527);
                if (inspection.Shown != null && Mathf.Abs(inspection.Window.rect.width - previousWidth) > .5f)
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
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionRebuild)) BuildInspection(inspection, piece);
        }

        void BuildInspection(ProtectionInspection inspection, EquipmentSpec piece)
        {
            float scrollOffset = inspection.Scroll?.content.anchoredPosition.y ?? 0;
            // Preserve the passive frame and window transform while rebuilding the content.
            var previous = inspection.Window.Find("Inspect content");
            if (previous != null) { previous.gameObject.SetActive(false); UnityEngine.Object.Destroy(previous.gameObject); }
            var item = native.Describe(piece.Template);
            var panel = GraphUi.Rect("Inspect content", inspection.Window);
            GraphUi.Anchor(panel, 0, 0, 1, 1, 2, 2, -2, -2);
            if (!ReferenceEquals(inspection.Shown, piece))
            {
                inspection.Shown = piece;
                inspection.Characteristics = null;
                inspection.CharacteristicsIssue = null;
                if (item?.Supported == true)
                {
                    try { inspection.Characteristics = ProtectionCharacteristics.Read(native, piece); }
                    catch (Exception issue) when (!(issue is OutOfMemoryException)) { inspection.CharacteristicsIssue = NativeEditorData.Issue(issue); }
                }
            }
            var title = GraphUi.Rect("Inspect title bar", panel);
            EditorFlow.Place(title, 0, 1, 0, 30);
            GraphUi.Paint(title, GearBackground, true);
            PassiveEftVisuals.Place(protectionSkin.Caption, title, "Native title artwork");
            RowLabel(title, .01f, .90f, item?.LocalizedName ?? InspectionCaption(inspection.Path), 16, GraphUi.Ink);
            var drag = title.gameObject.AddComponent<ProtectionWindowInput>();
            drag.Focus = () => FocusInspection(inspection);
            drag.Move = data =>
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, data.position, data.pressEventCamera, out var current) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, data.position - data.delta, data.pressEventCamera, out var old)) return;
                var delta = current - old;
                inspection.Position = PlaceWindow(inspection.Window, inspection.Position + new Vector2(delta.x, -delta.y), 540, 527);
            };
            var close = ui.Button(title, "×", () => CloseInspection(inspection), 17);
            close.gameObject.name = "Close";
            GraphUi.Anchor(EditorFlow.Rect(close), .92f, 0, 1, 1, 0, 2, -2, -2);
            var scroll = GraphUi.Scroll(panel, "Inspect characteristics and attachments", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 6, 5, -4, -32);
            GraphUi.AddVerticalScrollbar(scroll, true);
            inspection.Scroll = scroll;
            var flow = new EditorFlow(ui, scroll.content);
            var preview = flow.Row(130, GearBackground);
            var characteristics = inspection.Characteristics;
            var picture = GraphUi.Rect("Detached native item preview", preview);
            GraphUi.Anchor(picture, .19f, .04f, .81f, .99f);
            if (item?.Supported == true) ProtectionImage(picture, piece.Template, piece);
            if (characteristics != null) DrawCharacteristics(flow, preview, inspection);
            if (inspection.CharacteristicsIssue != null) flow.Text(inspection.CharacteristicsIssue.Text(text), 37, 13, GraphUi.Muted);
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
            scroll.content.anchoredPosition = new Vector2(0, scrollOffset);
        }

        string InspectionCaption(string[] path)
        {
            if (path.Length > 1)
            {
                var parent = EditorDraft.At(Draft.Equipment, path.Take(path.Length - 1).ToArray());
                var slot = parent == null ? null : native.Attachments(parent.Template).FirstOrDefault(candidate => candidate.Id == path.Last());
                return slot?.Name ?? T("Editor.AttachmentSlot");
            }
            return T("Editor.UnknownEquipment");
        }

        void DrawCharacteristics(EditorFlow flow, RectTransform preview, ProtectionInspection inspection)
        {
            var values = inspection.Characteristics;
            var weight = ui.Label(preview, values.Weight.ToString("0.###", textCulture()) + " kg", 13, TextAlignmentOptions.MidlineRight);
            GraphUi.Anchor(weight.rectTransform, .67f, 1, 1, 1, 0, -23, -5, 0);
            for (int i = 0; i < values.Lines.Length; i += 2)
            {
                var row = flow.Row(23);
                for (int j = 0; j < 2 && i + j < values.Lines.Length; j++)
                {
                    var data = values.Lines[i + j];
                    var cell = GraphUi.Rect("Native characteristic " + data.Name, row);
                    GraphUi.Anchor(cell, j * .5f, 0, (j + 1) * .5f, 1, 0, 0, -4, 0);
                    GraphUi.Paint(cell, GearBackground, true);
                    var icon = GraphUi.Rect("Native characteristic icon", cell);
                    GraphUi.Anchor(icon, 0, 0, 0, 1, 2, 2, 17, -2);
                    if (data.Icon != null) CopySprite(icon, data.Icon, Color.white).preserveAspect = true;
                    RowLabel(cell, .085f, .53f, data.Name.ToUpper(textCulture()), 11, GraphUi.Ink).overflowMode = TextOverflowModes.Ellipsis;
                    var value = RowLabel(cell, .53f, 1, data.Value, 12, GraphUi.Ink);
                    value.alignment = TextAlignmentOptions.MidlineRight;
                    value.richText = true;
                    value.overflowMode = TextOverflowModes.Ellipsis;
                    if (data.Details.Length == 0)
                    {
                        var hover = cell.gameObject.AddComponent<GraphHover>();
                        hover.Changed = over => { if (over) ShowTip(data.Name + " · " + data.Value); else ClearTip(); };
                        continue;
                    }
                    GraphUi.Anchor(value.rectTransform, .53f, 0, 1, 1, 0, 0, -25, 0);
                    var button = ui.Button(cell, "", () =>
                    {
                        if (!inspection.Expanded.Add(data.Name)) inspection.Expanded.Remove(data.Name);
                        RenderInspection(inspection, inspection.Shown);
                    }, 13);
                    button.gameObject.name = "Expand " + data.Name;
                    GraphUi.Anchor(EditorFlow.Rect(button), 1, 0, 1, 1, -24, 1, -2, -1);
                    var chevron = EditorSymbol.Put(EditorFlow.Rect(button), EditorSymbol.Kind.Chevron);
                    if (inspection.Expanded.Contains(data.Name))
                    {
                        chevron.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
                        foreach (var detail in data.Details) InspectionText(flow, inspection, detail, true);
                    }
                }
            }
        }

        void InspectionText(EditorFlow flow, ProtectionInspection inspection, string value, bool characteristic)
        {
            var row = flow.Row(0, characteristic ? (Color?)GearBackground : null);
            var label = RowLabel(row, 0, 1, value, 13, GraphUi.Ink);
            label.enableWordWrapping = true;
            label.richText = characteristic;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 12, 1, -9, -1);
            // Measure at the narrower viewport so toggling the scrollbar cannot trigger a second layout decision.
            float width = Mathf.Max(30, inspection.Window.rect.width - 55);
            float height = Mathf.Max(20, label.GetPreferredValues(value, width, 0).y + 3);
            flow.ResizeLast(row, height);
        }

        void DrawAttachments(EditorFlow flow, EditorItem item, string[] path)
        {
            var slots = native.Attachments(item.Id);
            if (slots.Length == 0) return;
            flow.Text(T("Editor.Attachments"), 22, 14, GraphUi.Muted);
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
        public void OnPointerClick(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Left) Close?.Invoke();
        }
    }

    internal sealed class ProtectionCardInput : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action Inspect, Delete;
        internal Func<bool> OwnsInput;
        internal Action<PointerEventData> Context;
        bool hovered;
        readonly List<RaycastResult> targets = new List<RaycastResult>();

        public void OnPointerEnter(PointerEventData pointer) => hovered = true;
        public void OnPointerExit(PointerEventData pointer) => hovered = false;
        public void OnPointerClick(PointerEventData pointer)
        {
            if (OwnsInput?.Invoke() != true) return;
            if (pointer.button == PointerEventData.InputButton.Left && pointer.clickCount == 2) Inspect?.Invoke();
            else if (pointer.button == PointerEventData.InputButton.Right) Context?.Invoke(pointer);
        }

        void OnDisable()
        {
            hovered = false;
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
