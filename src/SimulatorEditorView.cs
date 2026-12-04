using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView : IDisposable
    {
        readonly ClientApplication application;
        readonly GraphUi ui;
        readonly RectTransform root, nav, summary;
        readonly ScrollRect content, side;
        readonly TextMeshProUGUI title, banner;
        readonly GraphItemArt art = new GraphItemArt();
        readonly Action<string> log;
        NativeEditorData native;
        string language, region;
        int section, patternPart, orderPage, previewPage;
        string[] selectedPath = Array.Empty<string>();
        RectTransform modal, tip;
        TextMeshProUGUI tipText;
        SimulationRequest observed;
        EditorIssue equipmentIssue, magazineIssue, inputIssue, serviceIssue, coverageIssue;
        NativeProtectionPreview coverage;
        IReadOnlyList<HitZoneDescriptor> zones = Array.Empty<HitZoneDescriptor>();
        IReadOnlyDictionary<string,float> health = new Dictionary<string,float>();
        string[] conflictingRoot;
        EquipmentSpec[] pendingEquipment;
        bool dirty = true, catalogFailed, targetFailed, targetsLoaded, disposed;
        ClientText text;
        internal SimulationRequest Draft => application.State.Simulation.Draft ?? EditorDraft.Empty;
        internal bool Active => root != null && root.gameObject.activeInHierarchy;
        internal EditorIssue EquipmentIssue => equipmentIssue;
        internal EditorIssue MagazineIssue => magazineIssue;
        internal NativeProtectionPreview Coverage => coverage;
        internal int RootCount => native?.Roots().Length ?? 0;
        internal int CurrentSection => section;
        internal IReadOnlyList<HitZoneDescriptor> Zones => zones;
        internal string[] SelectedPath => selectedPath;
        internal NativeEditorData Native => native;
        string T(string key) => (text ?? application.Text)[key];

        internal SimulatorEditorView(RectTransform panel, GraphUi ui, ClientApplication application, Action<string> log)
        {
            this.application = application;
            this.ui = ui;
            this.log = log;
            root = panel;
            GraphUi.Paint(root, GraphUi.Panel);
            title = ui.Label(root, size: 25);
            GraphUi.Anchor(title.rectTransform, 0, 1, .6f, 1, 13, -48, -12, -9);
            banner = ui.Label(root, size: 17, alignment: TextAlignmentOptions.MidlineRight);
            banner.color = GraphUi.Accent;
            banner.enableWordWrapping = true;
            GraphUi.Anchor(banner.rectTransform, .46f, 1, 1, 1, 0, -49, -13, -8);
            nav = GraphUi.Rect("Simulator navigation", root);
            GraphUi.Anchor(nav, 0, 1, 1, 1, 11, -93, -11, -53);
            content = GraphUi.Scroll(root, "Simulator configuration scroll", false, true);
            GraphUi.Anchor(EditorFlow.Rect(content), 0, 0, 1, 1, 12, 12, -380, -102);
            summary = GraphUi.Rect("Configuration validation", root);
            GraphUi.Anchor(summary, 1, 0, 1, 1, -368, 12, -12, -102);
            GraphUi.Paint(summary, GraphUi.Background);
            side = GraphUi.Scroll(summary, "Validation scroll", false, true);
            GraphUi.Anchor(EditorFlow.Rect(side), 0, 0, 1, 1, 8, 8, -8, -8);
            AddScrollbar(content);
            AddScrollbar(side);
        }

        static void AddScrollbar(ScrollRect view)
        {
            var track = GraphUi.Rect("Editor scrollbar", view.transform);
            GraphUi.Anchor(track, 1, 0, 1, 1, -12, 0, 0, 0);
            GraphUi.Anchor(view.viewport, 0, 0, 1, 1, 0, 0, -15, 0);
            GraphUi.Paint(track, GraphUi.Field, true);
            var area = GraphUi.Rect("Track", track);
            GraphUi.Anchor(area, 0, 0, 1, 1, 2, 2, -2, -2);
            var thumb = GraphUi.Rect("Thumb", area);
            GraphUi.Anchor(thumb, 0, 0, 1, 1);
            var image = GraphUi.Paint(thumb, GraphUi.Muted, true);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = thumb;
            scrollbar.targetGraphic = image;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            view.verticalScrollbar = scrollbar;
            view.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        internal void Tick()
        {
            if (!Active || disposed || application.State == null)
                return;
            if (application.Language != language || text == null || native != null && !native.IsCurrent)
            {
                language = application.Language;
                text = application.Text;
                native = null;
                catalogFailed = targetFailed = targetsLoaded = false;
                zones = Array.Empty<HitZoneDescriptor>();
                observed = null;
                CloseModal();
                dirty = true;
            }
            if (native == null && !catalogFailed && application.NativeAvailabilityIssue == null)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    native = application.GetEditorData();
                    var items = native.Roots();
                    serviceIssue = null;
                    log?.Invoke(FormattableString.Invariant($"Phase 4 editor catalog {items.Length} equipment slots, {items.Sum(slot => slot.Choices.Length)} placements in {timer.Elapsed.TotalMilliseconds:F1} ms"));
                }
                catch (Exception error)
                {
                    catalogFailed = true;
                    serviceIssue = NativeEditorData.Issue(error);
                }
                dirty = true;
            }

            var draft = application.State.Simulation.Draft;
            if (native != null && !targetsLoaded && !targetFailed && (section == 2 || draft?.HitZone != null))
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    zones = native.Zones();
                    health = NativeProtectionPreview.NeutralHealth();
                    targetsLoaded = true;
                    log?.Invoke(FormattableString.Invariant($"Phase 4 editor target {zones.Count} zones in {timer.Elapsed.TotalMilliseconds:F1} ms"));
                }
                catch (Exception error)
                {
                    targetFailed = true;
                    serviceIssue = NativeEditorData.Issue(error);
                }
                observed = null;
                dirty = true;
            }
            if (!ReferenceEquals(draft, observed))
            {
                observed = draft;
                coverage = null;
                coverageIssue = null;
                if (selectedPath.Length > 0 && EditorDraft.At(Draft.Equipment, selectedPath) == null)
                    selectedPath = Array.Empty<string>();
                string selectedRegion = zones.FirstOrDefault(zone => zone.Id == Draft.HitZone)?.BodyPart;
                if (selectedRegion != null) region = selectedRegion;
                equipmentIssue = native?.EquipmentIssue(Draft.Equipment, true);
                magazineIssue = native?.MagazineIssue(Draft);
                dirty = true;
            }
            if (!dirty) return;
            dirty = false;
            Render();
        }

        internal void Hide()
        {
            CloseModal();
            ClearTip();
            art.Clear();
            dirty = true;
        }

        internal void Section(int index)
        {
            section = index;
            inputIssue = null;
            CloseModal();
            content.verticalNormalizedPosition = 1;
            dirty = true;
        }

        internal void Commit(SimulationRequest request)
        {
            inputIssue = null;
            conflictingRoot = null;
            pendingEquipment = null;
            application.State.Simulation.SetDraft(request);
            application.QueueGraphSave();
            dirty = true;
        }

        void Error(EditorIssue issue)
        {
            inputIssue = issue;
            dirty = true;
        }

        void Render()
        {
            ClearTip();
            title.text = T("Editor.Title");
            banner.text = T("Editor.Virtual");
            EditorFlow.Clear(nav);
            var navKeys = new[] { "Editor.Equipment", "Editor.Magazine", "Editor.Target" };
            for (int i = 0; i < navKeys.Length; i++)
            {
                int index = i;
                var button = ui.Button(nav, T(navKeys[i]), () => Section(index), 18);
                GraphUi.Anchor(EditorFlow.Rect(button), i * .235f, 0, (i + 1) * .235f, 1, 0, 0, -6, 0);
                if (i == section) button.GetComponent<Image>().color = GraphUi.Selected;
            }

            EditorFlow.Clear(content.content);
            var flow = new EditorFlow(ui, content.content);
            if (native == null)
            {
                flow.Text(T(application.NativeAvailabilityIssue ?? "Editor.Unknown"), size: 20);
                if (serviceIssue != null) flow.Text(serviceIssue.Text(text), 86, 17, GraphUi.Negative);
            }
            else
            {
                try
                {
                    switch (section)
                    {
                        case 0: DrawEquipment(flow); break;
                        case 1: DrawMagazine(flow); break;
                        default: DrawTarget(flow); break;
                    }
                }
                catch (Exception error)
                {
                    flow.Text(NativeEditorData.Issue(error).Text(text), 92, 17, GraphUi.Negative);
                }
            }
            flow.End();
            RenderSummary();
        }

        void RenderSummary()
        {
            EditorFlow.Clear(side.content);
            var flow = new EditorFlow(ui, side.content);
            flow.Text(T("Editor.Status"), 36, 21, GraphUi.Accent);
            if (inputIssue != null) flow.Text(inputIssue.Text(text), 86, 17, GraphUi.Negative);
            if (pendingEquipment != null && conflictingRoot != null)
                Button(flow.Row(42), 0, 1, T("Editor.ConflictRemove"), () => Commit(EditorDraft.WithEquipment(Draft, pendingEquipment)),
                    string.Join("/", conflictingRoot));
            var issue = serviceIssue ?? equipmentIssue ?? magazineIssue ?? coverageIssue ?? (Draft.FiringOrder.Count == 0
                ? new EditorIssue(Draft.EditorPattern != null && Draft.EditorPattern.Loaded > 0 ? "Editor.PatternInvalid" : "Editor.EmptyMagazine")
                : Draft.HitZone == null || !zones.Any(zone => zone.Id == Draft.HitZone) ? new EditorIssue("Editor.ChooseZone") : null);
            if (issue != null) flow.Text(issue.Text(text), 92, 17, GraphUi.Negative);
            else if (native != null && application.NativeAvailabilityIssue == null)
                flow.Text(T("Editor.Ready"), 80, 17, GraphUi.Positive);
            else flow.Text(T(application.NativeAvailabilityIssue ?? "Editor.Unknown"), 54);
            if (equipmentIssue != null && magazineIssue != null)
                flow.Text(magazineIssue.Text(text), 75, 17, GraphUi.Negative);
            flow.Text(T("Editor.RunLater"), 75, 16, GraphUi.Muted);
            if (application.State.Simulation.ResultOutdated) flow.Text(T("Editor.Outdated"), 64);
            flow.Text(T("Editor.Target"), 34, 20, GraphUi.Accent);
            flow.Text(NativeHitZoneCatalog.Pose, 34, 14);
            flow.Text(T("Editor.Pose"), 58, 15, GraphUi.Muted);
            var summaryZone = selectedZone();
            if (summaryZone != null)
                flow.Text(RegionName(summaryZone.BodyPart) + " · " + ZoneName(summaryZone) + "\n" + T("Editor." + Draft.Approach), 72);
            flow.Text(T("Editor.Loaded") + " " + Draft.FiringOrder.Count.ToString(CultureInfo.InvariantCulture), 31);
            foreach (var piece in Draft.Equipment)
            {
                var item = native?.Describe(piece.Template);
                flow.Text(item?.Name ?? piece.Template, 51, 15, item == null ? GraphUi.Negative : GraphUi.Muted);
            }
            flow.End();
        }

        void DrawEquipment(EditorFlow flow)
        {
            var piece = EditorDraft.At(Draft.Equipment, selectedPath);
            if (piece == null)
            {
                flow.Text(T("Editor.Roots"), 45, 24, GraphUi.Accent);
                foreach (var slot in native.Roots())
                    DrawSlot(flow, slot, new[] { slot.Id });
                foreach (var unsupported in Draft.Equipment.Where(configured => !native.Roots().Any(slot => slot.Id == configured.Slot)))
                {
                    var row = flow.Row(55, GraphUi.Background);
                    RowLabel(row, 0.02f, .73f, unsupported.Slot + " · " + unsupported.Template, 17, GraphUi.Negative);
                    Button(row, .74f, 1, T("Editor.Remove"), () => Remove(new[] { unsupported.Slot }));
                }
                return;
            }

            var back = flow.Row(38);
            Button(back, 0, .30f, T("Editor.Back"), () =>
            {
                selectedPath = selectedPath.Take(selectedPath.Length - 1).ToArray();
                dirty = true;
            });
            RowLabel(back, .32f, 1, string.Join(" / ", selectedPath), 16, GraphUi.Muted);
            var item = native.Describe(piece.Template);
            var heading = flow.Row(77, GraphUi.Background);
            Icon(heading, piece.Template, 60);
            var label = RowLabel(heading, .083f, .99f, item?.Name ?? T("Editor.Missing") + " · " + piece.Template, 24, GraphUi.Accent);
            label.enableWordWrapping = true;
            if (item != null && piece.OriginalMaxDurability.HasValue) Condition(flow, piece);
            if (piece.Toggle.HasValue)
            {
                var row = flow.Row(39, GraphUi.Background);
                RowLabel(row, .01f, .58f, T("Editor.Toggle"), 18, GraphUi.Ink);
                var path = selectedPath;
                Button(row, .61f, 1, T(piece.Toggle.Value ? "Editor.On" : "Editor.Off"),
                    () => ApplyPiece(path, EditorDraft.WithToggle(piece, !piece.Toggle.Value)));
            }
            if (item == null)
                return;
            flow.Text(T("Editor.Attachments"), 42, 21, GraphUi.Accent);
            var slots = native.Attachments(piece.Template);
            if (slots.Length == 0) flow.Text(T("Editor.NoAttachments"), 33);
            foreach (var slot in slots) DrawSlot(flow, slot, selectedPath.Concat(new[] { slot.Id }).ToArray());
            foreach (var missing in piece.Children.Where(itemInSlot => !slots.Any(slot => slot.Id == itemInSlot.Slot)))
            {
                var row = flow.Row(54, GraphUi.Background);
                var path = selectedPath.Concat(new[] { missing.Slot }).ToArray();
                RowLabel(row, .01f, .72f, missing.Slot + " · " + missing.Template, 17, GraphUi.Negative);
                Button(row, .74f, 1, T("Editor.Remove"), () => Remove(path));
            }
        }

        void DrawSlot(EditorFlow flow, EditorSlot slot, string[] path)
        {
            var piece = EditorDraft.At(Draft.Equipment, path);
            var info = piece == null ? null : native.Describe(piece.Template);
            var row = flow.Row(59, GraphUi.Background);
            if (info != null) Icon(row, info.Id, 41);
            float start = info != null ? .055f : .012f;
            string state = slot.Locked ? T("Editor.Locked") : slot.Required ? T("Editor.RequiredChip") : path.Length > 1 ? T("Editor.Optional") : "";
            string description = slot.Name + (state.Length > 0 ? " · " + state : "") + "\n" +
                (info == null ? piece == null ? T("Editor.Empty") : T("Editor.Missing") + " · " + piece.Template : ItemText(info));
            var label = RowLabel(row, start, .60f, description, 17, piece != null && info == null ? GraphUi.Negative : GraphUi.Ink);
            if (info != null)
            {
                var location = label.rectTransform;
                location.anchorMin = new Vector2(0, location.anchorMin.y);
                location.offsetMin = new Vector2(57, location.offsetMin.y);
            }
            if (piece != null)
                Button(row, .61f, .74f, T("Editor.Inspect"), () =>
                {
                    selectedPath = path;
                    content.verticalNormalizedPosition = 1;
                    dirty = true;
                }, description);
            if (!slot.Locked)
            {
                Button(row, .745f, piece == null ? 1 : .875f, T(piece == null ? "Editor.Choose" : "Editor.Replace"),
                    () => ChooseEquipment(slot, path), description);
                if (piece != null && !slot.Required)
                    Button(row, .88f, 1, T("Editor.Remove"), () => Remove(path));
            }
        }

        string ItemText(EditorItem item) => item.Name + (item.ArmorClass > 0 ? " · " + T("Editor.ArmorClass") + " " + item.ArmorClass : "") +
            (item.Durability > 0 ? " · " + item.Durability : "");

        internal void Inspect(string[] path)
        {
            selectedPath = path.ToArray();
            Section(0);
        }

        internal bool SelectEquipment(string[] path, string id)
        {
            try
            {
                var slot = (path.Length == 1 ? native.Roots() : native.Attachments(EditorDraft.At(Draft.Equipment,
                    path.Take(path.Length - 1).ToArray()).Template)).SingleOrDefault(candidate => candidate.Id == path.Last());
                if (slot?.Locked != false)
                {
                    Error(new EditorIssue("Editor.SlotRejected", path.Last()));
                    return false;
                }
                var equipment = EditorDraft.Replace(Draft.Equipment, path, native.Default(path.Last(), id));
                var issue = native.EquipmentIssue(equipment, false);
                if (issue != null)
                {
                    conflictingRoot = null;
                    pendingEquipment = null;
                    if (path.Length == 1 && issue.Key == "Editor.Conflict")
                    {
                        foreach (var other in Draft.Equipment.Where(piece => piece.Slot != path[0]))
                        {
                            var removed = EditorDraft.Replace(equipment, new[] { other.Slot }, null);
                            if (native.EquipmentIssue(removed, false) != null) continue;
                            conflictingRoot = new[] { other.Slot };
                            pendingEquipment = removed;
                            issue = new EditorIssue(issue.Key, issue.Detail + " · " + (native.Describe(other.Template)?.Name ?? other.Slot));
                            break;
                        }
                    }
                    Error(issue);
                    return false;
                }
                Commit(EditorDraft.WithEquipment(Draft, equipment));
                if (path.Length == 1) selectedPath = path;
                return true;
            }
            catch (Exception error)
            {
                Error(NativeEditorData.Issue(error));
                return false;
            }
        }

        void ChooseEquipment(EditorSlot slot, string[] path)
        {
            OpenItems(T("Editor.Catalog") + " · " + slot.Name, slot.Choices, item =>
            {
                CloseModal();
                SelectEquipment(path, item.Id);
            });
        }

        internal bool Remove(string[] path)
        {
            if (path.Length > 1)
            {
                var parent = EditorDraft.At(Draft.Equipment, path.Take(path.Length - 1).ToArray());
                var slot = parent == null ? null : native.Attachments(parent.Template).FirstOrDefault(candidate => candidate.Id == path.Last());
                if (parent == null || slot != null && (slot.Locked || slot.Required))
                    return false;
            }
            Commit(EditorDraft.WithEquipment(Draft, EditorDraft.Replace(Draft.Equipment, path, null)));
            return true;
        }

        internal void ApplyPiece(string[] path, EquipmentSpec piece) =>
            Commit(EditorDraft.WithEquipment(Draft, EditorDraft.Replace(Draft.Equipment, path, piece)));

        internal void SetCondition(string[] path, float current, float maximum)
        {
            try { ApplyPiece(path, EditorDraft.WithCondition(EditorDraft.At(Draft.Equipment, path), current, maximum)); }
            catch (ArgumentOutOfRangeException) { Error(new EditorIssue("Editor.ConditionInvalid")); }
        }

        void Condition(EditorFlow flow, EquipmentSpec piece)
        {
            flow.Text(T("Editor.Condition"), 36, 20, GraphUi.Accent);
            var path = selectedPath.ToArray();
            var row = flow.Row(43, GraphUi.Background);
            float original = piece.OriginalMaxDurability.Value;
            float maximum = piece.MaxDurability ?? original;
            float current = piece.Durability ?? maximum;
            RowLabel(row, .01f, .13f, T("Editor.Current"), 16, GraphUi.Ink);
            Number(row, .135f, .225f, current, value => SetCondition(path, (float)value, maximum), "Editor.ConditionInvalid");
            RowLabel(row, .25f, .44f, T("Editor.Maximum"), 16, GraphUi.Ink);
            Number(row, .445f, .54f, maximum, value => SetCondition(path, current, (float)value), "Editor.ConditionInvalid");
            RowLabel(row, .56f, .73f, T("Editor.Original") + "  " + original, 16, GraphUi.Muted);
            Button(row, .74f, 1, T("Editor.Reset"), () => SetCondition(path, original, original));
            if (piece.RepairBuff != null)
                flow.Text(T("Editor.RepairBuff") + " · " + piece.RepairBuff.Rarity + " · ×" + piece.RepairBuff.DamageMultiplier, 35, 16);
        }

        internal void Toggle(string[] path, bool enabled) =>
            ApplyPiece(path, EditorDraft.WithToggle(EditorDraft.At(Draft.Equipment, path), enabled));

        TextMeshProUGUI RowLabel(Transform row, float left, float right, string line, float size, Color color)
        {
            var label = ui.Label(row, line, size);
            label.color = color;
            GraphUi.Anchor(label.rectTransform, left, 0, right, 1, 6, 1, -6, -1);
            return label;
        }

        Button Button(Transform row, float left, float right, string label, Action click, string explanation = null)
        {
            var button = ui.Button(row, label, click, 16);
            GraphUi.Anchor(EditorFlow.Rect(button), left, 0, right, 1, 2, 2, -2, -2);
            var hover = button.gameObject.AddComponent<GraphHover>();
            hover.Changed = over =>
            {
                if (over) ShowTip(explanation ?? label);
                else ClearTip();
            };
            return button;
        }

        void Number(Transform row, float left, float right, double current, Action<double> edit, string issueKey)
        {
            var input = ui.Input(row, "", _ => { }, 10);
            GraphUi.Anchor(EditorFlow.Rect(input), left, 0, right, 1, 1, 3, -1, -3);
            input.SetTextWithoutNotify(current.ToString("0.##", CultureInfo.CurrentCulture));
            input.onEndEdit.AddListener(value =>
            {
                if ((double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) ||
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) && GraphAxis.Finite(number))
                {
                    if (number != current) edit(number);
                }
                else Error(new EditorIssue(issueKey));
            });
        }

        void Icon(Transform parent, string template, float size)
        {
            var frame = GraphUi.Rect("Read-only native sprite", parent);
            GraphUi.Anchor(frame, 0, .5f, 0, .5f, 10, -size / 2, 10 + size, size / 2);
            GraphUi.Paint(frame, GraphUi.Field); // No raycast or context menu surface on the art.
            var fallback = ui.Label(frame, "•", 23, TextAlignmentOptions.Center);
            fallback.color = GraphUi.Accent;
            var sprite = GraphUi.Rect("Sprite", frame);
            GraphUi.Anchor(sprite, 0, 0, 1, 1, 3, 3, -3, -3);
            var image = GraphUi.Paint(sprite, Color.white);
            image.preserveAspect = true;
            image.enabled = false;
            frame.gameObject.AddComponent<EditorThumbnail>().Bind(art.Find(template, true), image);
        }

        void ShowTip(string value)
        {
            if (tip == null)
            {
                tip = GraphUi.Rect("Owned editor tooltip", root);
                GraphUi.Anchor(tip, .46f, 0, .79f, 0, 0, 11, 0, 65);
                GraphUi.Paint(tip, new Color32(38, 42, 39, 253));
                tipText = ui.Label(tip, size: 16);
                GraphUi.Anchor(tipText.rectTransform, 0, 0, 1, 1, 10, 5, -10, -5);
                tipText.enableWordWrapping = true;
            }
            tipText.text = value;
            tip.gameObject.SetActive(true);
            tip.SetAsLastSibling();
        }

        void ClearTip()
        {
            if (tip != null) tip.gameObject.SetActive(false);
        }

        internal bool ModalVisible => modal != null;

#if AMMOGRAPH_DIAGNOSTICS
        internal Transform OwnedRoot => root;
        internal void ProbeScrollCatalog(float position) => modal.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = position;
        internal void ProbeSlotPicker(string[] path)
        {
            var slot = (path.Length == 1 ? native.Roots() : native.Attachments(EditorDraft.At(Draft.Equipment,
                path.Take(path.Length - 1).ToArray()).Template)).Single(row => row.Id == path.Last());
            ChooseEquipment(slot, path);
        }
#endif

        internal void OpenItems(string heading, IEnumerable<EditorItem> source, Action<EditorItem> choose)
        {
            var entries = source.ToArray();
            OpenChoices(heading, entries.Select(item => new EditorChoice(ItemText(item), item.Id + " " + item.ShortName + " " + item.Caliber,
                () => choose(item), item.Supported, item.Id)).ToArray());
        }

        void OpenChoices(string heading, IReadOnlyList<EditorChoice> options)
        {
            CloseModal();
            modal = GraphUi.Rect("Simulator selector", root);
            GraphUi.Anchor(modal, 0, 0, 1, 1);
            GraphUi.Glass(modal);
            var panel = GraphUi.Rect("Selector body", modal);
            GraphUi.Anchor(panel, .20f, .108f, .77f, .89f);
            GraphUi.Paint(panel, GraphUi.Background, true);
            var titleRow = GraphUi.Rect("Selector heading", panel);
            EditorFlow.Place(titleRow, 0, 1, 8, 42);
            RowLabel(titleRow, .015f, .83f, heading, 24, GraphUi.Accent);
            Button(titleRow, .84f, .985f, T("Graph.Close"), CloseModal);
            var scroll = GraphUi.Scroll(panel, "Choices", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 13, 61, -13, -106);
            AddScrollbar(scroll);
            var footer = GraphUi.Rect("Selector pages", panel);
            GraphUi.Anchor(footer, 0, 0, 1, 0, 12, 11, -12, 50);
            var pageLabel = RowLabel(footer, .2f, .8f, "", 16, GraphUi.Muted);
            pageLabel.alignment = TextAlignmentOptions.Center;
            int page = 0;
            string query = "";
            Button previous = null, following = null;
            Action draw = () =>
            {
                const int pageSize = 26;
                EditorFlow.Clear(scroll.content);
                var filter = options.Where(choice => GraphNumbers.Matches(query, choice.Label, choice.Search)).ToArray();
                var flow = new EditorFlow(ui, scroll.content);
                int max = Math.Max(0, (filter.Length - 1) / pageSize);
                page = Mathf.Clamp(page, 0, max);
                foreach (var choice in filter.Skip(page * pageSize).Take(pageSize))
                {
                    var row = flow.Row(37);
                    if (choice.Template != null && choice.Supported) Icon(row, choice.Template, 31);
                    var button = Button(row, choice.Template == null ? 0 : .10f, 1, choice.Label, choice.Select,
                        choice.Supported ? choice.Label : T("Editor.Missing") + " · " + choice.Label);
                    button.interactable = choice.Supported;
                }
                if (filter.Length == 0) flow.Text(T("Editor.NoResults"));
                flow.End();
                pageLabel.text = (page + 1) + " / " + (max + 1) + " · " + filter.Length;
                previous.interactable = page > 0;
                following.interactable = page < max;
                scroll.verticalNormalizedPosition = 1;
            };
            previous = Button(footer, 0, .19f, "‹", () => { page--; draw(); });
            following = Button(footer, .81f, 1, "›", () => { page++; draw(); });
            var search = ui.Input(panel, T("Editor.Search"), value => { query = value; page = 0; draw(); });
            EditorFlow.Place(EditorFlow.Rect(search), .014f, .987f, 57, 39);
            draw();
        }

        internal void CloseModal()
        {
            if (modal != null)
            {
                modal.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(modal.gameObject);
            }
            modal = null;
            ClearTip();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Hide();
        }
    }

    internal sealed class EditorChoice
    {
        internal readonly string Label, Search, Template;
        internal readonly Action Select;
        internal readonly bool Supported;
        internal EditorChoice(string label, string search, Action select, bool supported = true, string template = null)
        { Label = label; Search = search; Select = select; Supported = supported; Template = template; }
    }
}
