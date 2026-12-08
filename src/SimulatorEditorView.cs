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
        bool rootScanFailed;
        string language;
        int section, patternPart;
        readonly Action openMagazineSettings;
        GraphCatalog reference;
        EditorItem[] availableMagazines = Array.Empty<EditorItem>();
        (GraphCatalog Catalog, string[] Calibers, string[] Ammo, string[] IncludedCalibers, string[] IncludedAmmo, string[] Magazines) magazineFilter;
        readonly Stack<RectTransform> parents = new Stack<RectTransform>();
        RectTransform magazinePopup;
        PassiveEftVisuals.Artwork magazineArt;
        float magazineOffset, orderOffset;
        ContinuousRows magazineList, orderList;
        string[] selectedPath = Array.Empty<string>();
        RectTransform modal, tip;
        TextMeshProUGUI tipText;
        SimulationRequest observed;
        EditorIssue equipmentIssue, magazineIssue, inputIssue, serviceIssue, coverageIssue;
        NativeProtectionPreview coverage;
        IReadOnlyList<HitZoneDescriptor> zones = Array.Empty<HitZoneDescriptor>();
        IReadOnlyDictionary<string,float> health = new Dictionary<string,float>();
        bool dirty = true, catalogFailed, targetFailed, targetsLoaded, disposed;
        ClientText text;
        internal SimulationRequest Draft => application.State.Simulation.Draft ?? EditorDraft.Empty;
        internal string DiagnosticUiState => !Active ? null : section == 0 ?
            modal != null ? modal.name == "Simulator selector" ? "Protection/Picker" : "Protection/Modal" :
            inspections.Count > 0 ? "Protection/Inspect" : "Protection" :
            section == 1 ? "Magazine" : "ReferenceTarget";
        internal string LifecycleState => $"Inspect windows={inspections.Count}, popup={modal != null}, parent popups={parents.Count}";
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

        internal SimulatorEditorView(RectTransform panel, GraphUi ui, ClientApplication application, Action<string> log, Action openMagazineSettings)
        {
            this.application = application;
            this.ui = ui;
            this.log = log;
            this.openMagazineSettings = openMagazineSettings;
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
            GraphUi.AddVerticalScrollbar(content);
            GraphUi.AddVerticalScrollbar(side);
        }

        internal void Tick()
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.EditorTick)) TickVisible();
        }

        void TickVisible()
        {
            if (!Active || disposed || application.State == null)
                return;
            if (application.Language != language || text == null || native != null && !native.IsCurrent)
            {
                language = application.Language;
                text = application.Text;
                native = null;
                protectionArtwork = null;
                protectionSkin = null;
                candidates.Clear();
                characteristicsCache = new System.Runtime.CompilerServices.ConditionalWeakTable<EquipmentSpec, ProtectionCharacteristics>();
                art.Clear();
                catalogFailed = rootScanFailed = targetFailed = targetsLoaded = false;
                zones = Array.Empty<HitZoneDescriptor>();
                observed = null;
                CloseAllModals();
                magazineFilter = default;
                dirty = true;
            }
            if (native == null && !catalogFailed && application.NativeAvailabilityIssue == null)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    native = application.GetEditorData();
                    serviceIssue = null;
                    RuntimeDiagnostics.Current?.Event("editor data acquired roots=" + (native.RootsReady ? "warm" : "cold-or-partial"), timer.Elapsed.TotalMilliseconds);
                    log?.Invoke(FormattableString.Invariant($"AmmoGraph editor data acquired in {timer.Elapsed.TotalMilliseconds:F1} ms"));
                }
                catch (Exception error)
                {
                    catalogFailed = true;
                    serviceIssue = NativeEditorData.Issue(error);
                }
                dirty = true;
            }

            if (section == 0 && native != null && !native.RootsReady && !rootScanFailed)
            {
                try
                {
                    bool ready;
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.RootSlice)) ready = native.AdvanceRoots();
                    if (ready)
                    {
                        var items = native.Roots();
                        log?.Invoke(FormattableString.Invariant(
                            $"AmmoGraph Protection catalog {items.Length} slots, {items.Sum(slot => slot.Choices.Length)} placements, {native.RootWorkMilliseconds:F1} ms total, {native.LongestRootSliceMilliseconds:F1} ms longest slice"));
                        dirty = true;
                    }
                }
                catch (Exception error)
                {
                    rootScanFailed = true;
                    serviceIssue = NativeEditorData.Issue(error);
                    dirty = true;
                }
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
                bool refreshCoverage = observed == null || draft == null || observed.HitZone != draft.HitZone ||
                    observed.Approach != draft.Approach || !observed.Equipment.SequenceEqual(draft.Equipment);
                observed = draft;
                if (refreshCoverage)
                {
                    coverage = null;
                    coverageIssue = null;
                }
                if (selectedPath.Length > 0 && EditorDraft.At(Draft.Equipment, selectedPath) == null)
                    selectedPath = Array.Empty<string>();
                equipmentIssue = native?.EquipmentIssue(Draft.Equipment, true);
                magazineIssue = native?.MagazineIssue(Draft);
                if (refreshCoverage && section == 2 && equipmentIssue == null && native != null &&
                    zones.Any(zone => zone.Id == Draft.HitZone) && application.NativeAvailabilityIssue == null)
                    CheckCoverage();
                dirty = true;
            }
            ConstrainInspections();
            art.Tick();
            if (!dirty) return;
            dirty = false;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionRebuild)) Render();
            RefreshInspections();
            if (magazinePopup != null) RenderMagazinePopup();
        }

        internal void Hide()
        {
            CloseAllModals();
            ClearTip();
            art.Clear();
            dirty = true;
        }

        internal void Section(int index)
        {
            section = index;
            inputIssue = null;
            CloseAllModals();
            content.verticalNormalizedPosition = 1;
            dirty = true;
        }

        internal void Commit(SimulationRequest request)
        {
            inputIssue = null;
            application.State.Simulation.SetDraft(request);
            application.QueueGraphSave();
            dirty = true;
        }

        void Error(EditorIssue issue)
        {
            inputIssue = issue;
            if (modal != null) ShowTip(issue.Text(text ?? application.Text));
            dirty = true;
        }

        void Render()
        {
            if (modal == null || inputIssue == null) ClearTip();
            title.text = T("Editor.Title");
            banner.text = T("Editor.Virtual");
            EditorFlow.Clear(nav);
            var navKeys = new[] { "Editor.Equipment", "Editor.Magazine", "Editor.Target" };
            for (int i = 0; i < navKeys.Length; i++)
            {
                int index = i;
                var button = ui.Button(nav, T(navKeys[i]), () =>
                {
                    Section(index);
                    if (index == 1 && native != null) OpenMagazinePopup();
                }, 18);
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
                        case 0:
                            if (native.RootsReady) DrawEquipment(flow);
                            else if (!rootScanFailed) flow.Text(T("Editor.CatalogLoading"), size: 20);
                            break;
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
                string condition = section == 0 ? ConditionCaption(piece) : "";
                flow.Text((item?.Name ?? piece.Template) + (condition.Length > 0 ? " · " + condition : ""),
                    51, 15, item == null ? GraphUi.Negative : GraphUi.Muted);
                if (section == 0)
                    foreach (var part in Descendants(piece).Skip(1).Where(child => ConditionCaption(child).Length > 0))
                        flow.Text("  " + (native?.Describe(part.Template)?.ShortName ?? part.Template) + " · " + ConditionCaption(part), 24, 13, GraphUi.Muted);
            }
            flow.End();
        }

        string ItemText(EditorItem item) => item.Name + (item.ArmorClass > 0 ? " · " + T("Editor.ArmorClass") + " " + item.ArmorClass : "") +
            (item.Durability > 0 ? " · " + item.Durability : "");

        internal bool SelectEquipment(string[] path, string id)
        {
            try
            {
                var baseline = Draft;
                var slot = SlotAt(baseline.Equipment, path);
                if (slot?.Locked != false)
                {
                    Error(new EditorIssue("Editor.SlotRejected", path.Last()));
                    return false;
                }
                var equipment = EditorDraft.Replace(baseline.Equipment, path, native.Default(path.Last(), id));
                var issue = native.EquipmentIssue(equipment, false);
                if (issue == null)
                {
                    InvalidateInspections(path);
                    Commit(EditorDraft.WithEquipment(baseline, equipment));
                    return true;
                }
                if (issue.Key == "Editor.Conflict" && ProposeConflict(baseline, equipment, path, id, issue)) return false;
                Error(issue);
                return false;
            }
            catch (Exception error)
            {
                Error(NativeEditorData.Issue(error));
                return false;
            }
        }

        EditorSlot SlotAt(IReadOnlyList<EquipmentSpec> equipment, string[] path)
        {
            if (path.Length == 1) return native.Roots().SingleOrDefault(candidate => candidate.Id == path[0]);
            var parent = EditorDraft.At(equipment, path.Take(path.Length - 1).ToArray());
            return parent == null ? null : native.Attachments(parent.Template).SingleOrDefault(candidate => candidate.Id == path.Last());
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
            if (EditorDraft.At(Draft.Equipment, path) == null) return false;
            InvalidateInspections(path);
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

        TMP_InputField Number(Transform row, float left, float right, double current, Action<double> edit, string issueKey)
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
            return input;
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
            frame.gameObject.AddComponent<EditorThumbnail>().Bind(art, image, template, true);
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
            ClearProtectionTip();
            if (tip != null) tip.gameObject.SetActive(false);
        }

        internal bool ModalVisible => modal != null || inspections.Count > 0;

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
            var panel = PushPopup("Simulator selector", .20f, .108f, .80f, .89f);
            var titleRow = GraphUi.Rect("Selector heading", panel);
            EditorFlow.Place(titleRow, 0, 1, 8, 42);
            RowLabel(titleRow, .015f, .83f, heading, 24, GraphUi.Accent);
            Button(titleRow, .84f, .985f, T("Graph.Close"), CloseModal);
            var scroll = GraphUi.Scroll(panel, "Choices", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 13, 14, -13, -106);
            var list = ContinuousRows.Attach(scroll, 44);
            var empty = ui.Label(panel, T("Editor.NoResults"));
            EditorFlow.Place(empty.rectTransform, .03f, .95f, 113, 42);
            empty.gameObject.SetActive(options.Count == 0);
            Action<string> bind = query =>
            {
                var filter = options.Select((choice, index) => new { choice, index })
                    .Where(item => GraphNumbers.Matches(query, item.choice.Label, item.choice.Search)).ToArray();
                empty.gameObject.SetActive(filter.Length == 0);
                list.Set(filter.Select(item => new ContinuousRows.Entry(item.index.ToString(CultureInfo.InvariantCulture), row =>
                {
                    var choice = item.choice;
                    if (choice.Template != null && choice.Supported) Icon(row, choice.Template, 33);
                    var button = Button(row, choice.Template == null ? 0 : .10f, 1, choice.Label, choice.Select,
                        choice.Supported ? choice.Label : T("Editor.Missing") + " · " + choice.Label);
                    button.interactable = choice.Supported;
                })), false);
            };
            var search = ui.Input(panel, T("Editor.Search"), bind);
            EditorFlow.Place(EditorFlow.Rect(search), .014f, .987f, 57, 39);
            bind("");
        }

        RectTransform PushPopup(string name, float left, float bottom, float right, float top)
        {
            ClearProtectionTip();
            if (modal != null)
            {
                parents.Push(modal);
                modal.GetComponent<CanvasGroup>().interactable = false;
                modal.GetComponent<CanvasGroup>().blocksRaycasts = false;
            }
            modal = GraphUi.Rect(name, root);
            GraphUi.Anchor(modal, 0, 0, 1, 1);
            modal.gameObject.AddComponent<CanvasGroup>();
            GraphUi.Glass(modal);
            var panel = GraphUi.Rect("Popup panel", modal);
            GraphUi.Anchor(panel, left, bottom, right, top);
            GraphUi.Paint(panel, GraphUi.Background, true);
            return panel;
        }

        internal void CloseModal()
        {
            if (modal == null)
            {
                if (inspections.Count > 0) CloseInspection(inspections.Last());
                return;
            }
            var closing = modal;
            if (magazinePopup != null && magazinePopup.IsChildOf(closing))
            {
                magazinePopup = null;
                magazineList = orderList = null;
            }
            closing.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(closing.gameObject);
            modal = parents.Count == 0 ? null : parents.Pop();
            if (modal != null)
            {
                var group = modal.GetComponent<CanvasGroup>();
                group.interactable = true;
                group.blocksRaycasts = true;
            }
            ClearTip();
        }

        void CloseAllModals()
        {
            DestroyPopup(modal);
            modal = null;
            while (parents.Count != 0) DestroyPopup(parents.Pop());
            magazinePopup = null;
            magazineList = orderList = null;
            foreach (var inspection in inspections.ToArray()) CloseInspection(inspection);
            DestroyPopup(inspectionLayer);
            inspectionLayer = null;
            ClearTip();
        }

        static void DestroyPopup(RectTransform window)
        {
            if (window == null) return;
            window.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(window.gameObject);
        }

        internal void SetReference(GraphCatalog current)
        {
            if (reference == current) return;
            reference = current;
            RefreshSettings();
        }

        internal void RefreshSettings()
        {
            magazineFilter = default;
            dirty = true;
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
