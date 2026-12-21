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
        readonly RectTransform root, gearPanel, magazinePanel;
        readonly ScrollRect content, targetScroll;
        readonly TextMeshProUGUI title;
        Vector2 layoutSize;
        float layoutHeaderHeight;
        float gearHeight, magazineHeight;
        bool gearDirty, magazineDirty, targetDirty;
        readonly GraphItemArt art = new GraphItemArt();
        readonly Action<string> log;
        NativeEditorData native;
        bool rootScanFailed;
        string language;
        GraphCatalog reference;
        readonly Stack<RectTransform> parents = new Stack<RectTransform>();
        PassiveEftVisuals.Artwork magazineArt;
        string[] selectedPath = Array.Empty<string>();
        RectTransform modal, tip;
        TextMeshProUGUI tipText;
        SimulationRequest observed;
        EditorIssue equipmentIssue, magazineIssue, inputIssue, serviceIssue, coverageIssue;
        int issuePanel;
        NativeProtectionPreview coverage;
        IReadOnlyList<HitZoneDescriptor> zones = Array.Empty<HitZoneDescriptor>();
        bool dirty = true, catalogFailed, targetFailed, targetsLoaded, disposed;
        ClientText text;
        internal SimulationRequest Draft => application.State.Simulation.Draft ?? EditorDraft.Empty;
        internal string DiagnosticUiState => !Active ? null : modal != null ? "Simulator/Picker" :
            inspections.Count > 0 ? "Simulator/Inspect" : "Simulator";
        internal string LifecycleState => $"Inspect windows={inspections.Count}, popup={modal != null}, parent popups={parents.Count}";
        internal bool Active => root != null && root.gameObject.activeInHierarchy;
        internal EditorIssue EquipmentIssue => equipmentIssue;
        internal EditorIssue MagazineIssue => patternIssue ?? magazineIssue;
        internal NativeProtectionPreview Coverage => coverage;
        internal int RootCount => native?.Roots().Length ?? 0;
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
            content = GraphUi.Scroll(root, "Protection and magazine", false, true);
            targetScroll = GraphUi.Scroll(root, "Reference target scroll", false, true);
            GraphUi.AddVerticalScrollbar(content);
            content.onValueChanged.AddListener(_ =>
            {
                if (protectionTipOwner != null && protectionTipOwner.IsChildOf(magazinePanel)) ClearProtectionTip();
                CloseFiringOrder();
            });
            GraphUi.AddVerticalScrollbar(targetScroll);
            gearPanel = GraphUi.Rect("Protection panel", content.content);
            magazinePanel = GraphUi.Rect("Native Magazine Presets", content.content);
            EditorFlow.Place(gearPanel, 0, 1, 0, 0);
            EditorFlow.Place(magazinePanel, 0, 1, 0, 0);
            BuildExecutionControls();
        }

        void LayoutPanels()
        {
            var size = root.rect.size;
            float header = ExecutionHeaderHeight;
            if (size == layoutSize && header == layoutHeaderHeight) return;
            if (size.x != layoutSize.x) magazineDirty = true;
            layoutSize = size;
            layoutHeaderHeight = header;
            if (size.x < 730)
            {
                float split = Mathf.Clamp01(.53f - Mathf.Max(0, header - 74) * .53f / Mathf.Max(1, size.y));
                GraphUi.Anchor(EditorFlow.Rect(content), 0, split, 1, 1, 10, 4, -10, -header);
                GraphUi.Anchor(EditorFlow.Rect(targetScroll), 0, 0, 1, split, 10, 9, -10, -4);
            }
            else
            {
                float width = Mathf.Clamp(size.x * .41f, 362, 515);
                GraphUi.Anchor(EditorFlow.Rect(content), 0, 0, 0, 1, 10, 9, width, -header);
                GraphUi.Anchor(EditorFlow.Rect(targetScroll), 0, 0, 1, 1, width + 15, 9, -10, -header);
            }
            resultView?.SetHeaderHeight(header);
            gearDirty = targetDirty = true;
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
                magazineArt = null;
                InvalidateMagazineCatalog();
                candidates.Clear();
                characteristicsCache = new System.Runtime.CompilerServices.ConditionalWeakTable<EquipmentSpec, ProtectionCharacteristics>();
                art.Clear();
                catalogFailed = rootScanFailed = targetFailed = targetsLoaded = false;
                zones = Array.Empty<HitZoneDescriptor>();
                observed = null;
                CloseAllModals();
                CloseReferenceCharacter();
                dirty = true;
                presentedResult = null;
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

            ResolveSimulatorCaliber();
            var draft = application.State.Simulation.Draft;
            if (native != null && !targetsLoaded && !targetFailed)
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    zones = native.Zones();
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
            LayoutPanels();
            if (!ReferenceEquals(draft, observed))
            {
                var previous = observed;
                var current = Draft;
                observed = draft;
                bool gearChanged = previous == null || !previous.Equipment.SequenceEqual(current.Equipment);
                bool loadChanged = previous == null || !SameLoading(previous, current);
                bool aimChanged = previous == null || previous.HitZone != current.HitZone || previous.Approach != current.Approach ||
                    previous.TargetKind != current.TargetKind || previous.PreciseTarget != current.PreciseTarget;
                bool geometryChanged = previous == null || previous.Equipment.Count != current.Equipment.Count ||
                    previous.Equipment.Zip(current.Equipment, (first, second) => EquipmentSpec.SameCoverage(first, second, Mathf.Epsilon))
                        .Any(same => !same);
                if (geometryChanged || aimChanged)
                    InvalidateCoverage();
                if (selectedPath.Length > 0 && EditorDraft.At(current.Equipment, selectedPath) == null)
                    selectedPath = Array.Empty<string>();
                if (gearChanged)
                {
                    equipmentIssue = native?.EquipmentIssue(current.Equipment, true);
                    gearDirty = true;
                    RefreshInspections();
                }
                if (loadChanged)
                {
                    magazineIssue = native?.MagazineIssue(current);
                    magazineDirty = true;
                }
                if (current.Approach == ImpactApproach.Left || current.Approach == ImpactApproach.Right)
                    application.State.SimulatorRightSide = current.Approach == ImpactApproach.Right;
                targetDirty |= gearChanged || loadChanged || aimChanged || previous?.PelletHitPercent != current.PelletHitPercent;
            }
            TickExecutionControls();
            if (showingResults)
            {
                resultView?.Tick();
                return;
            }
            ConstrainInspections();
            if (dirty || gearDirty || magazineDirty || targetDirty)
                using (RuntimeDiagnostics.Measure(DiagnosticWork.ProtectionRebuild)) Render();
            TickReferenceCharacter();
            TickFiringOrder();
            art.Tick();
            TickCoverage();
            AdvanceProtectionCatalog();
        }

        void AdvanceProtectionCatalog()
        {
            if (native == null || native.RootsReady || rootScanFailed) return;
            try
            {
                bool ready;
                using (RuntimeDiagnostics.Measure(DiagnosticWork.RootSlice)) ready = native.AdvanceRoots();
                if (!ready) return;
                var items = native.Roots();
                log?.Invoke(FormattableString.Invariant(
                    $"AmmoGraph Protection catalog {items.Length} slots, {items.Sum(slot => slot.Choices.Length)} placements, {native.RootWorkMilliseconds:F1} ms total, {native.LongestRootSliceMilliseconds:F1} ms longest slice"));
                gearDirty = true;
            }
            catch (Exception error)
            {
                rootScanFailed = true;
                serviceIssue = NativeEditorData.Issue(error);
                gearDirty = true;
            }
        }

        internal void Hide()
        {
            resultView?.ClearTransient();
            CloseAllModals();
            ClearTip();
            art.Clear();
            CloseReferenceCharacter();
            InvalidateCoverage();
            dirty = true;
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal void FocusPanel(int index)
        {
            CloseAllModals();
            if (index == 1) OpenMagazinePopup();
            else if (index == 0) content.verticalNormalizedPosition = 1;
            else targetScroll.verticalNormalizedPosition = 1;
        }
#endif

        internal void Commit(SimulationRequest request)
        {
            CloseFiringOrder();
            if (inputIssue != null) RefreshIssuePanel();
            inputIssue = null;
            application.State.Simulation.SetDraft(request);
            application.QueueGraphSave();
        }

        void Error(EditorIssue issue, int panel = 0)
        {
            if (inputIssue != null) RefreshIssuePanel();
            inputIssue = issue;
            issuePanel = panel;
            if (modal != null) ShowTip(issue.Text(text ?? application.Text));
            RefreshIssuePanel();
        }

        void RefreshIssuePanel()
        {
            if (issuePanel == 0) gearDirty = true;
            else if (issuePanel == 1) magazineDirty = true;
            else targetDirty = true;
        }

        void DrawLocalIssue(EditorFlow flow, int panel)
        {
            if (inputIssue != null && issuePanel == panel) flow.Wrapped(inputIssue.Text(text), GraphUi.Negative);
        }

        void Render()
        {
            title.text = T("Editor.Title");
            if (dirty || gearDirty)
                KeepProtectionArt(gearPanel, () => gearHeight = DrawPanel(gearPanel, flow =>
                {
                    DrawEquipment(flow);
                    if (equipmentIssue != null) flow.Wrapped(equipmentIssue.Text(text), GraphUi.Negative);
                    DrawLocalIssue(flow, 0);
                }));
            if (dirty || magazineDirty)
            {
                CloseFiringOrder();
                magazineHeight = DrawPanel(magazinePanel, flow => { DrawLocalIssue(flow, 1); if (native != null) DrawMagazine(flow); });
            }
            if (dirty || targetDirty)
            {
                if (referenceImage != null)
                {
                    if (native != null && ShowReferenceCharacter) referenceImage.transform.SetParent(root, false);
                    else CloseReferenceCharacter();
                }
                DrawPanel(targetScroll.content, flow => { DrawLocalIssue(flow, 2); DrawTarget(flow); });
            }
            EditorFlow.Place(gearPanel, 0, 1, 0, gearHeight);
            EditorFlow.Place(magazinePanel, 0, 1, gearHeight + 8, magazineHeight);
            content.content.sizeDelta = new Vector2(0, gearHeight + magazineHeight + 16);
            dirty = gearDirty = magazineDirty = targetDirty = false;
        }

        float DrawPanel(RectTransform panel, Action<EditorFlow> draw)
        {
            EditorFlow.Clear(panel);
            var flow = new EditorFlow(ui, panel);
            try { draw(flow); }
            catch (Exception error) { flow.Wrapped(NativeEditorData.Issue(error).Text(text), GraphUi.Negative, 16); }
            flow.End();
            return flow.Height + 8;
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
                return ApplyEquipment(baseline, path, native.Default(path.Last(), id), requireComplete: false);
            }
            catch (Exception error)
            {
                Error(NativeEditorData.Issue(error));
                return false;
            }
        }

        internal void ImportProtection(EquipmentSpec protection)
        {
            if (application.State.Simulation.Running)
            {
                NativeItemMenus.Warn("Import.SimulationRunning");
                return;
            }
            ShowResults(false);
            if (native == null)
            {
                Error(serviceIssue ?? new EditorIssue(application.NativeAvailabilityIssue ?? "Editor.CatalogLoading"));
                return;
            }
            try { ApplyEquipment(Draft, new[] { protection.Slot }, protection, requireComplete: true); }
            catch (Exception error) { Error(NativeEditorData.Issue(error)); }
        }

        bool ApplyEquipment(SimulationRequest baseline, string[] path, EquipmentSpec item, bool requireComplete)
        {
            var equipment = EditorDraft.Replace(baseline.Equipment, path, item);
            var issue = native.EquipmentIssue(equipment, requireComplete);
            if (issue != null)
            {
                if (issue.Key != "Editor.Conflict" || !ProposeConflict(baseline, equipment, path, item.Template, issue, requireComplete))
                    Error(issue);
                return false;
            }
            InvalidateInspections(path);
            Commit(EditorDraft.WithEquipment(baseline, equipment));
            return true;
        }

        EditorSlot SlotAt(IReadOnlyList<EquipmentSpec> equipment, string[] path)
        {
            if (path.Length == 1) return native.RootPresentation(path[0]);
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

        Button Button(Transform row, float left, float right, string label, Action click, string explanation = null, bool showTooltip = true)
        {
            var button = ui.Button(row, label, click, 16);
            GraphUi.InsetRow(EditorFlow.Rect(button), left, right);
            if (!showTooltip) return button;
            var hover = button.gameObject.AddComponent<GraphHover>();
            hover.Changed = over =>
            {
                if (over) ShowTip(explanation ?? label, EditorFlow.Rect(button));
                else ClearTip();
            };
            return button;
        }

        TMP_InputField Number(Transform row, float left, float right, double current, Action<double> edit, string issueKey)
        {
            var input = ui.Input(row, "", _ => { }, 10);
            GraphUi.InsetRow(EditorFlow.Rect(input), left, right);
            input.SetTextWithoutNotify(current.ToString("0.##", CultureInfo.CurrentCulture));
            input.onEndEdit.AddListener(value =>
            {
                if ((double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) ||
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) && GraphAxis.Finite(number))
                {
                    if (number != current) edit(number);
                }
                else Error(new EditorIssue(issueKey), issueKey == "Editor.PelletInvalid" ? 2 : 1);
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

        void ShowTip(string value, RectTransform owner = null)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (tip == null)
            {
                tip = GraphUi.Rect("Owned editor tooltip", root);
                GraphUi.Tooltip(tip);
                tipText = ui.Label(tip, size: 16);
                GraphUi.Anchor(tipText.rectTransform, 0, 0, 1, 1, 10, 5, -10, -5);
                tipText.enableWordWrapping = true;
                tipText.overflowMode = TextOverflowModes.Overflow;
            }
            tipText.text = value;
            if (owner == null || root.rect.width <= 40)
            {
                float height = Mathf.Ceil(tipText.GetPreferredValues(value, Mathf.Max(30, root.rect.width * .33f - 20), 10000).y) + 10;
                GraphUi.Anchor(tip, .46f, 0, .79f, 0, 0, 11, 0, 11 + Mathf.Max(54, height));
            }
            else
            {
                var bounds = PopupBounds(owner);
                float width = Mathf.Min(Mathf.Ceil(tipText.GetPreferredValues(value, float.PositiveInfinity, 10000).x) +
                    20, Mathf.Min(420, root.rect.width - 8));
                float height = Mathf.Ceil(tipText.GetPreferredValues(value, width - 20, 10000).y) + 10;
                float top = bounds.yMin - height - 4;
                if (top < 4) top = bounds.yMax + 4;
                PlaceWindow(tip, new Vector2(bounds.center.x - width * .5f, top), width, height);
            }
            tip.gameObject.SetActive(true);
            tip.SetAsLastSibling();
        }

        void ClearTip()
        {
            CloseFiringOrder();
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

        const float PopupInset = 6;

        static RectTransform PopupRow(RectTransform panel, string name, float top, float height)
        {
            var row = GraphUi.Rect(name, panel);
            GraphUi.Anchor(row, 0, 1, 1, 1, PopupInset, -top - height, -PopupInset, -top);
            return row;
        }

        void OpenChoices(string heading, IReadOnlyList<EditorChoice> options)
        {
            var panel = PushPopup("Simulator selector", .20f, .108f, .80f, .89f);
            var titleRow = PopupRow(panel, "Selector heading", PopupInset, 42);
            RowLabel(titleRow, 0, .83f, heading, 24, GraphUi.Accent);
            Button(titleRow, .84f, 1, T("Graph.Close"), CloseModal);
            var scroll = GraphUi.Scroll(panel, "Choices", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, PopupInset, PopupInset, -PopupInset, -106);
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
                    GraphUi.Anchor(EditorFlow.Rect(button), choice.Template == null ? 0 : .10f, 0, 1, 1, 0, 1, 0, -1);
                    button.interactable = choice.Supported;
                })), false);
            };
            var searchRow = PopupRow(panel, "Selector search", 57, 39);
            var search = ui.Input(searchRow, T("Editor.Search"), bind, search: true);
            GraphUi.Anchor(EditorFlow.Rect(search), 0, 0, 1, 1);
            bind("");
        }

        RectTransform PushPopup(string name, float left, float bottom, float right, float top, bool framed = true)
        {
            InterruptReferenceGesture();
            CloseFiringOrder();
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
            if (framed) GraphUi.Frame(panel, GraphUi.Background, true);
            else GraphUi.Paint(panel, GraphUi.Background, true);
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
            if (selectorModal == closing)
            {
                SetSelectorOpen(false);
                selectorModal = selectorCard = null;
            }
            if (presetModal == closing) presetModal = null;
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
            SetSelectorOpen(false);
            selectorModal = selectorCard = presetModal = null;
            while (parents.Count != 0) DestroyPopup(parents.Pop());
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
            InvalidateMagazineCatalog();
            magazineDirty = true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Hide();
            resultView?.Dispose();
        }
    }

    internal sealed class EditorChoice
    {
        internal readonly string Label, Search, Template;
        internal readonly Action Select;
        internal readonly bool Supported, Selected;
        internal readonly Color? Color;
        internal readonly ReferenceAmmo Ammo;
        internal readonly string Detail;
        internal EditorChoice(string label, string search, Action select, bool supported = true, string template = null,
            bool selected = false, Color? color = null, ReferenceAmmo ammo = null, string detail = null)
        {
            Label = label;
            Search = search;
            Select = select;
            Supported = supported;
            Template = template;
            Selected = selected;
            Color = color;
            Ammo = ammo;
            Detail = detail;
        }
    }
}
