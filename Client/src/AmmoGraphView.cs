using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class AmmoGraphView : IDisposable
    {
        const float Sidebar = 295, DetailsWidth = 365;
        readonly ClientApplication application;
        readonly CharacterTabs owner;
        readonly RectTransform root, body, graphBody, center, plotPanel, tablePanel, resize, details, sidebar;
        readonly RectTransform simulatorPanel, statePanel, legendHeader;
        SimulatorEditorView editor;
        readonly TextMeshProUGUI status, saveStatus, graphEmpty, detailName, detailCaliber, stateText, tableTitle;
        readonly TextMeshProUGUI caliberTitle;
        readonly RectTransform tooltipFrame, tooltipRows;
        readonly Button graphTab, simulatorTab, settingsButton, referenceRetry, pinButton, filtersAll, filtersNone, pelletButton, labelButton;
        readonly Button xButton, yButton, resetButton, columnsButton;
        readonly RectTransform xArrow, yArrow;
        readonly TMP_InputField search, caliberSearch;
        readonly ScrollRect caliberScroll, detailsScroll;
        readonly NativeScatterPlot plot;
        readonly NativeAmmoTable table;
        readonly Image itemImage;
        readonly EditorThumbnail detailImage;
        readonly GraphItemArt art = new GraphItemArt();
        readonly List<CaliberRow> caliberRows = new List<CaliberRow>();
        readonly Action<string> announce;
        GraphCatalog catalog;
        ClientText text;
        GraphPreferences preferences;
        ReferenceState lastReference;
        string language;
        ReferenceAmmo[] entries = Array.Empty<ReferenceAmmo>();
        string[] columns = Array.Empty<string>();
        string navigationMessage;
#if AMMOGRAPH_DIAGNOSTICS
        string xAxis, yAxis;
#endif
        string currentIconId;
        ReferenceAmmo tooltipAmmo;
        string tooltipBaseline;
        int tooltipGroupSize;
        float tooltipWidth, tooltipHeight, tooltipAvailableWidth;
        float layoutHeight, layoutWidth;
        float rebuildAt = float.PositiveInfinity;
        RectTransform modal;
        Button axisOwner;
        string requestedScroll;
        int localChecks;
        internal GraphUi Ui { get; }
        internal bool Active => root != null && root.gameObject.activeInHierarchy;
        internal TabGraphMode Mode => owner.Mode;
        internal string CurrentRevision => catalog?.Reference.Data.Revision;
        internal string CurrentLanguage => language;
        internal string Selected => preferences?.SelectedVariant;
        internal int PlotCount => plot.PlotCount;
        internal int RowCount => table.Count;
        internal int PooledRows => table.VisibleRows;
        internal int LocalChecks => localChecks;
        internal bool HasCatalog => catalog != null;
        internal string[] VisibleIds => entries.Select(ammo => ammo.VariantId).ToArray();
        internal float VerticalPosition => table.VerticalPosition;

        internal AmmoGraphView(RectTransform panel, Tab style, ClientApplication application, CharacterTabs owner, Action<string> announce = null)
        {
            this.application = application;
            this.owner = owner;
            this.announce = announce;
            var nativeLabel = style.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(candidate => candidate.font != null);
            Ui = new GraphUi(nativeLabel?.font);
            root = panel;
            root.gameObject.SetActive(false);
            GraphUi.Anchor(root, 0, 0, 1, 1, 21, 51, -21, -48);
            GraphUi.Paint(root, GraphUi.Background, true);
            graphTab = Ui.Button(root, "Ammo Graph", () => Show(TabGraphMode.Graph), 20);
            simulatorTab = Ui.Button(root, "Ballistics Simulator", () => Show(TabGraphMode.Simulator), 20);
            settingsButton = Ui.Button(root, "Settings", () => OpenSettings(0), 19);
            GraphUi.Anchor(Rect(settingsButton), 1, 1, 1, 1, -166, -48, -12, -9);
            saveStatus = Ui.Label(root, size: 15, alignment: TextAlignmentOptions.MidlineRight);

            body = GraphUi.Rect("Workspace", root);
            GraphUi.Anchor(body, 0, 0, 1, 1, 12, 30, -12, -61);
            status = Ui.Label(root, size: 15);
            GraphUi.Anchor(status.rectTransform, 0, 0, 1, 0, 12, 2, -12, 27);
            status.color = GraphUi.Muted;

            simulatorPanel = GraphUi.Rect("Simulator editor", body);
            GraphUi.Anchor(simulatorPanel, 0, 0, 1, 1, 0, -23, 0, 0);

            statePanel = GraphUi.Rect("Reference status", body);
            GraphUi.Anchor(statePanel, 0, 0, 1, 1);
            GraphUi.Paint(statePanel, GraphUi.Panel);
            stateText = Ui.Label(statePanel, size: 25, alignment: TextAlignmentOptions.Center);
            stateText.enableWordWrapping = true;
            GraphUi.Anchor(stateText.rectTransform, 0.14f, 0.48f, 0.86f, 0.63f);
            referenceRetry = Ui.Button(statePanel, "Retry", () => application.RefreshReference(), 19);
            GraphUi.Anchor(Rect(referenceRetry), 0.5f, 0.45f, 0.5f, 0.45f, -118, -21, 118, 21);

            graphBody = GraphUi.Rect("Reference workspace", body);
            GraphUi.Anchor(graphBody, 0, 0, 1, 1);
            sidebar = GraphUi.Rect("Caliber filters", graphBody);
            GraphUi.Anchor(sidebar, 0, 0, 0, 1, 0, 0, Sidebar, 0);
            GraphUi.Paint(sidebar, GraphUi.Panel);
            caliberTitle = Ui.Label(sidebar, size: 23);
            GraphUi.Top(caliberTitle.rectTransform, 12, 7, Sidebar - 24, 35);
            caliberSearch = Ui.Input(sidebar, "Caliber search", QueryCalibers, search: true);
            GraphUi.Top(Rect(caliberSearch), 12, 48, Sidebar - 24, 35);
            filtersAll = Ui.Button(sidebar, "All", () => BulkCalibers(true), 17);
            filtersNone = Ui.Button(sidebar, "Clear", () => BulkCalibers(false), 17);
            GraphUi.Top(Rect(filtersAll), 12, 91, (Sidebar - 31) / 2, 33);
            GraphUi.Top(Rect(filtersNone), (Sidebar + 7) / 2, 91, (Sidebar - 31) / 2, 33);
            pelletButton = Ui.Button(sidebar, "Pellets", () =>
            {
                preferences.ShowPellets = !preferences.ShowPellets;
                Rebind(true);
            }, 17, false);
            GraphUi.Top(Rect(pelletButton), 12, 132, Sidebar - 24, 32);
            legendHeader = GraphUi.Rect("Caliber legend", sidebar);
            GraphUi.Anchor(legendHeader, 0, 0, 1, 1, 10, 9, -10, -172);
            caliberScroll = GraphUi.Scroll(legendHeader, "Caliber choices", false, true);
            GraphUi.Anchor(Rect(caliberScroll), 0, 0, 1, 1);

            details = GraphUi.Rect("Ammunition details", graphBody);
            GraphUi.Anchor(details, 1, 0, 1, 1, -DetailsWidth, 0, 0, 0);
            GraphUi.Paint(details, GraphUi.Panel);
            detailName = Ui.Label(details, size: 25);
            detailName.enableWordWrapping = true;
            GraphUi.Anchor(detailName.rectTransform, 0, 1, 1, 1, 78, -99, -13, -12);
            detailCaliber = Ui.Label(details, size: 15);
            GraphUi.Anchor(detailCaliber.rectTransform, 0, 1, 1, 1, 14, -130, -14, -102);
            var artFrame = GraphUi.Rect("Detached item sprite frame", details);
            GraphUi.Top(artFrame, 13, 23, 58, 61);
            GraphUi.Paint(artFrame, GraphUi.Field);
            var artRect = GraphUi.Rect("Detached item sprite", artFrame);
            GraphUi.Anchor(artRect, 0, 0, 1, 1, 3, 3, -3, -3);
            itemImage = GraphUi.Paint(artRect, Color.white);
            itemImage.preserveAspect = true;
            itemImage.enabled = false;
            detailImage = artRect.gameObject.AddComponent<EditorThumbnail>();
            var artLabel = Ui.Label(artFrame, "•", 27, TextAlignmentOptions.Center);
            artLabel.color = GraphUi.Accent;
            artRect.SetAsLastSibling();
            pinButton = Ui.Button(details, "Pin comparison", TogglePin, 17);
            GraphUi.Anchor(Rect(pinButton), 0, 1, 1, 1, 12, -173, -12, -137);
            detailsScroll = GraphUi.Scroll(details, "Details and comparison", false, true);
            GraphUi.Anchor(Rect(detailsScroll), 0, 0, 1, 1, 12, 12, -12, -185);

            center = GraphUi.Rect("Graph and table", graphBody);
            GraphUi.Anchor(center, 0, 0, 1, 1, Sidebar + 10, 0, -DetailsWidth - 10, 0);
            var searchbar = GraphUi.Rect("Graph toolbar", center);
            GraphUi.Anchor(searchbar, 0, 1, 1, 1, 0, -43, 0, 0);
            search = Ui.Input(searchbar, "Ammunition search", QueryAmmo, search: true);
            GraphUi.Anchor(Rect(search), 0, 0, 0.36f, 1, 0, 3, -7, -3);
            xButton = Ui.Dropdown(searchbar, "X axis", () => OpenAxis(true), out xArrow, 17);
            GraphUi.Anchor(Rect(xButton), 0.36f, 0, 0.68f, 1, 0, 3, -7, -3);
            yButton = Ui.Dropdown(searchbar, "Y axis", () => OpenAxis(false), out yArrow, 17);
            GraphUi.Anchor(Rect(yButton), 0.68f, 0, 1, 1, 0, 3, 0, -3);

            plotPanel = GraphUi.Rect("Native scatter plot", center);
            GraphUi.Paint(plotPanel, GraphUi.Panel);
            var plotRect = GraphUi.Rect("Point graph", plotPanel);
            GraphUi.Anchor(plotRect, 0, 0, 1, 1, 0, 40, 0, -3);
            plot = plotRect.gameObject.AddComponent<NativeScatterPlot>();
            plot.Initialize(Ui, PickGroup, Hover, Save);
            graphEmpty = Ui.Label(plotPanel, size: 20, alignment: TextAlignmentOptions.Center);
            GraphUi.Anchor(graphEmpty.rectTransform, 0.10f, 0.38f, 0.90f, 0.64f);
            graphEmpty.enableWordWrapping = true;
            resetButton = Ui.Button(plotPanel, "Reset view", ResetViewport, 16);
            GraphUi.Anchor(Rect(resetButton), 1, 0, 1, 0, -145, 5, -8, 36);
            var minus = Ui.Button(plotPanel, "−", () => plot.Zoom(0.8), 22);
            var plus = Ui.Button(plotPanel, "+", () => plot.Zoom(1.25), 22);
            GraphUi.Anchor(Rect(minus), 1, 0, 1, 0, -224, 5, -188, 36);
            GraphUi.Anchor(Rect(plus), 1, 0, 1, 0, -183, 5, -151, 36);
            labelButton = Ui.Button(plotPanel, "Labels", () =>
            {
                preferences.LabelsVisible = !preferences.LabelsVisible;
                Rebind(false);
            }, 16, false);
            GraphUi.Anchor(Rect(labelButton), 0, 0, 0, 0, 8, 5, 192, 36);
            tooltipFrame = GraphUi.Rect("Point tooltip", plotPanel);
            GraphUi.Tooltip(tooltipFrame);
            tooltipFrame.gameObject.AddComponent<RectMask2D>();
            GraphUi.Anchor(tooltipFrame, .45f, 1, 1, 1, 0, -117, -11, -9);
            tooltipRows = GraphUi.Rect("Point tooltip rows", tooltipFrame);
            GraphUi.InsetRow(tooltipRows, 0, 1, 6);
            tooltipFrame.gameObject.SetActive(false);

            resize = GraphUi.Rect("Resize comparison table", center);
            var resizeImage = GraphUi.Paint(resize, GraphUi.Field, true);
            var drag = resize.gameObject.AddComponent<GraphResize>();
            drag.Change = ResizeTable;
            drag.Color = resizeImage;
            var handle = Ui.Label(resize, "━━━━", 12, TextAlignmentOptions.Center);
            handle.color = GraphUi.Muted;

            tablePanel = GraphUi.Rect("Comparison table", center);
            tableTitle = Ui.Label(tablePanel, size: 20);
            GraphUi.Anchor(tableTitle.rectTransform, 0, 1, 1, 1, 0, -38, -160, -3);
            columnsButton = Ui.Button(tablePanel, "Columns", () => OpenSettings(GraphSettings.Columns), 17);
            GraphUi.Anchor(Rect(columnsButton), 1, 1, 1, 1, -153, -38, 0, -5);
            var tableRoot = GraphUi.Rect("Table content", tablePanel);
            GraphUi.Anchor(tableRoot, 0, 0, 1, 1, 0, 0, 0, -43);
            table = new NativeAmmoTable(tableRoot, Ui, Select, Sort);
        }

        static RectTransform Rect(Component component) => (RectTransform)component.transform;
        string T(string key) => (text ?? application.Text)[key];
        void Caption(Button button, string value) => button.GetComponentInChildren<TMP_Text>().text = value;
        void Hint(TMP_InputField input, string value) => ((TMP_Text)input.placeholder).text = value;

        internal void Show(TabGraphMode mode)
        {
            if (owner.Mode != mode) CloseModal();
            owner.Mode = mode;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            SyncChrome();
            Tick();
        }

        internal void Hide()
        {
            if (root == null) return;
            try { CloseModal(); }
            finally
            {
                try { editor?.Hide(); }
                finally { root.gameObject.SetActive(false); art.Clear(); }
            }
        }

        internal void Tick()
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.GraphTick)) TickVisible();
        }

        void TickVisible()
        {
            if (!Active) return;
            var state = application.Reference;
            if (sessionRevision != application.SessionRevision)
            {
                sessionRevision = application.SessionRevision;
                CloseModal();
            }
            if (lastReference != state || language != application.Language || preferences == null)
            {
                lastReference = state;
                language = application.Language;
                text = application.Text;
                preferences = application.State.Graph;
                if (state.Catalog == null)
                {
                    catalog = null;
                    tooltipAmmo = null;
                    tooltipFrame.gameObject.SetActive(false);
                    entries = Array.Empty<ReferenceAmmo>();
                    table.Clear();
                    plot.Clear();
                    detailImage.Bind(art, itemImage, null);
                    currentIconId = null;
                    art.Clear();
                    if (settings == null) CloseModal();
                }
                else if (catalog?.Reference != state.Catalog)
                {
                    var clock = Stopwatch.StartNew();
                    catalog = new GraphCatalog(state.Catalog);
                    catalog.Initialize(preferences);
                    art.Clear();
                    currentIconId = null;
                    Rebind(false);
                    if (settings == null) CloseModal();
                    announce?.Invoke(FormattableString.Invariant($"AmmoGraph bound {catalog.Reference.Data.Ammunition.Count} variants in {clock.Elapsed.TotalMilliseconds:F1} ms"));
                }
                settings?.UpdateSources(catalog, text);
                SyncChrome();
            }

            var request = application.State.PendingNavigation;
            if (request != null && (catalog != null || request.VariantId == null && request.MagazineCaliberTemplate == null))
            {
                application.State.TakeNavigation();
                if (request.VariantId != null)
                    Navigate(request.VariantId);
                else if (request.MagazineCaliberTemplate != null)
                    NavigateMagazineCalibers(request.MagazineCaliberTemplate);
                else if (request.Protection != null || request.Simulation != null || request.Magazine != null)
                {
                    Show(TabGraphMode.Simulator);
                    if (request.Protection != null) editor.ImportProtection(request.Protection);
                    else application.QueueGraphSave();
                }
            }

            if (Mode == TabGraphMode.Simulator)
            {
                editor?.SetReference(catalog);
                editor?.Tick();
                RefreshSaveStatus();
                return;
            }
            if (catalog == null) return;
            if (Time.unscaledTime >= rebuildAt)
            {
                rebuildAt = float.PositiveInfinity;
                Rebind(true, false);
            }
            if (Mathf.Abs(center.rect.height - layoutHeight) > 0.1f || Mathf.Abs(center.rect.width - layoutWidth) > 0.1f)
                Layout();
            if (requestedScroll != null && table.Count > 0)
            {
                table.ScrollTo(requestedScroll);
                requestedScroll = null;
            }
            table.Render();
            art.Tick();
            RefreshSaveStatus();
        }

        void RefreshSaveStatus()
        {
            var storage = application.GraphSaveStatus;
            string storageText = application.GraphSavePending ? T("Graph.Saving") : storage.HasValue ? T("Storage." + storage.Value) :
                application.InitialStorageStatus.HasValue && application.InitialStorageStatus.Value != StorageStatus.Ready
                    ? T("Storage." + application.InitialStorageStatus.Value) : "";
            if (saveStatus.text != storageText) saveStatus.text = storageText;
        }

        void SyncChrome()
        {
            bool simulator = Mode == TabGraphMode.Simulator;
            bool available = catalog != null;
            simulatorPanel.gameObject.SetActive(simulator);
            if (simulator && editor == null)
                editor = new SimulatorEditorView(simulatorPanel, Ui, application, announce);
            if (!simulator) editor?.Hide();
            graphBody.gameObject.SetActive(!simulator && available);
            statePanel.gameObject.SetActive(!simulator && !available);
            settingsButton.interactable = preferences != null;
            GraphUi.SetToggle(graphTab, !simulator);
            GraphUi.SetToggle(simulatorTab, simulator);
            Caption(graphTab, T("Graph.Title"));
            Caption(simulatorTab, T("Graph.Simulator"));
            float graphWidth = TabWidth(graphTab, 187);
            float simulatorLeft = 12 + graphWidth + 4;
            float simulatorWidth = TabWidth(simulatorTab, 270);
            GraphUi.Top(Rect(graphTab), 12, 9, graphWidth, 39);
            GraphUi.Top(Rect(simulatorTab), simulatorLeft, 9, simulatorWidth, 39);
            GraphUi.Anchor(saveStatus.rectTransform, 0, 1, 1, 1, simulatorLeft + simulatorWidth + 12, -47, -179, -9);
            Caption(settingsButton, T("Graph.Settings"));
            Caption(referenceRetry, T("Graph.Retry"));
            Caption(columnsButton, T("Graph.Columns"));
            Caption(resetButton, T("Graph.ResetView"));
            Caption(filtersAll, T("Graph.All"));
            Caption(filtersNone, T("Graph.Clear"));
            Hint(search, T("Graph.SearchAmmo"));
            Hint(caliberSearch, T("Graph.SearchCaliber"));
            stateText.text = T("Reference." + application.Reference.Status);
            referenceRetry.interactable = application.Reference.Status != ReferenceStatus.Loading;
            UpdateFooter();
        }

        static float TabWidth(Button button, float minimum) =>
            Mathf.Max(minimum, Mathf.Ceil(button.GetComponentInChildren<TMP_Text>().GetPreferredValues().x) + 24);

        void UpdateFooter()
        {
            status.text = Mode == TabGraphMode.Simulator ? "" : navigationMessage ?? (catalog == null ? "" : T("Graph.ReferenceExplanation") +
                "    ·    " + catalog.Reference.Data.Revision.Substring(0, 12));
        }

        void Layout()
        {
            if (axisOwner != null && (Mathf.Abs(center.rect.height - layoutHeight) > .1f ||
                Mathf.Abs(center.rect.width - layoutWidth) > .1f)) CloseModal();
            layoutHeight = center.rect.height;
            layoutWidth = center.rect.width;
            float tableHeight = Mathf.Clamp(preferences.TableHeight, 154, Mathf.Max(155, layoutHeight - 250));
            GraphUi.Anchor(tablePanel, 0, 0, 1, 0, 0, 0, 0, tableHeight);
            GraphUi.Anchor(resize, 0, 0, 1, 0, 0, tableHeight, 0, tableHeight + 13);
            GraphUi.Anchor(plotPanel, 0, 0, 1, 1, 0, tableHeight + 15, 0, -45);
        }

        internal void ResizeTable(float amount)
        {
            preferences.TableHeight = (int)Mathf.Clamp(preferences.TableHeight + amount, 154, Mathf.Max(155, center.rect.height - 250));
            Layout();
            Save();
        }

        internal void ResetViewport()
        {
            preferences.Viewport = new GraphViewport();
            Rebind(true);
        }

        internal void SetAxis(bool horizontal, string metric)
        {
            if (horizontal) preferences.XAxis = metric;
            else preferences.YAxis = metric;
            preferences.Viewport = new GraphViewport();
            CloseModal();
            Rebind(true);
        }

        void OpenAxis(bool horizontal)
        {
            var trigger = horizontal ? xButton : yButton;
            bool wasOpen = axisOwner == trigger;
            CloseModal();
            if (wasOpen || catalog == null) return;
            var keys = catalog.AxisChoices(preferences).ToArray();
            if (keys.Length == 0) return;

            var corners = new Vector3[4];
            Rect(trigger).GetWorldCorners(corners);
            Vector3 upper = root.InverseTransformPoint(corners[1]);
            Vector3 lower = root.InverseTransformPoint(corners[3]);
            const float rowHeight = 34, margin = 4;
            float width = Mathf.Min(Mathf.Max(215, lower.x - upper.x), root.rect.width - margin * 2);
            float left = Mathf.Clamp(upper.x - root.rect.xMin, margin, root.rect.width - width - margin);
            float below = lower.y - root.rect.yMin - margin;
            float above = root.rect.yMax - upper.y - margin;
            float idealHeight = keys.Length * rowHeight + 4;
            bool opensBelow = below >= idealHeight || below >= above;
            float height = Mathf.Min(idealHeight, opensBelow ? below : above);
            if (width <= 0 || height < rowHeight) return;

            tooltipFrame.gameObject.SetActive(false);
            axisOwner = trigger;
            GraphUi.DropdownOpen(horizontal ? xArrow : yArrow, true);
            modal = GraphUi.Rect("Axis dropdown", root);
            GraphUi.Anchor(modal, 0, 0, 1, 1);
            GraphUi.Paint(modal, Color.clear, true);
            modal.gameObject.AddComponent<ProtectionBackdrop>().Pressed = pointer =>
            {
                var other = horizontal ? yButton : xButton;
                if (RectTransformUtility.RectangleContainsScreenPoint(Rect(other), pointer.position, pointer.pressEventCamera))
                    OpenAxis(!horizontal);
                else CloseModal();
            };
            var panel = GraphUi.Rect("Axis choices", modal);
            GraphUi.Top(panel, left, root.rect.yMax - (opensBelow ? lower.y : upper.y + height), width, height);
            GraphUi.Frame(panel, GraphUi.Background, true);
            panel.gameObject.AddComponent<ProtectionCardInput>(); // Blank space within the list stays inside the popup.
            var scroll = GraphUi.Scroll(panel, "Available metrics", false, true);
            GraphUi.Anchor(Rect(scroll), 0, 0, 1, 1, 2, 2, -2, -2);
            if (height < idealHeight) GraphUi.AddVerticalScrollbar(scroll);
            string selected = catalog.FirstAxis(horizontal ? preferences.XAxis : preferences.YAxis, keys);
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                var option = Ui.Button(scroll.content, catalog.MetricLabel(key, text), () => SetAxis(horizontal, key), 17, false, styled: false);
                EditorFlow.Place(Rect(option), 0, 1, i * rowHeight, rowHeight - 2);
                if (key == selected) option.image.color = GraphUi.Selected;
            }
            scroll.content.sizeDelta = new Vector2(0, keys.Length * rowHeight);
        }

        internal void QueryAmmo(string query)
        {
            preferences.Search = query;
            application.State.TemporaryGraphReveal = null;
            navigationMessage = null;
            rebuildAt = Time.unscaledTime + 0.12f;
            Save();
        }

        internal void QueryCalibers(string query)
        {
            preferences.CaliberSearch = query;
            RebuildCalibers(catalog.Selector(preferences));
            Save();
        }

        internal void BulkCalibers(bool all)
        {
            preferences.Calibers = all ? FilteredCalibers(catalog.Selector(preferences)).Select(item => item.Id).ToArray() : Array.Empty<string>();
            preferences.CaliberSelectionInitialized = true;
            application.State.TemporaryGraphReveal = null;
            navigationMessage = null;
            Rebind(true);
        }

        internal void Caliber(string id, bool exclusive)
        {
            preferences.Calibers = exclusive ? new[] { id } :
                preferences.Calibers.Contains(id) ? preferences.Calibers.Where(value => value != id).ToArray() : preferences.Calibers.Concat(new[] { id }).ToArray();
            preferences.CaliberSelectionInitialized = true;
            application.State.TemporaryGraphReveal = null;
            navigationMessage = null;
            Rebind(true);
        }

        GraphCaliber[] FilteredCalibers(GraphSelection filter) => filter.AvailableCalibers()
            .Where(item => GraphNumbers.Matches(preferences.CaliberSearch, item.Name, catalog.CaliberName(item, preferences, text), GraphCatalog.NameKey(item.Id)))
            .OrderBy(item => catalog.CaliberName(item, preferences, text), StringComparer.OrdinalIgnoreCase).ToArray();

        void RebuildCalibers(GraphSelection filter)
        {
            var matches = FilteredCalibers(filter);
            caliberTitle.text = T("Graph.Calibers") + "  " + preferences.Calibers.Length;
            while (caliberRows.Count < matches.Length)
                caliberRows.Add(new CaliberRow(caliberScroll.content, Ui, Caliber));
            for (int i = 0; i < caliberRows.Count; i++)
            {
                var row = caliberRows[i];
                row.Root.gameObject.SetActive(i < matches.Length);
                if (i < matches.Length) row.Bind(matches[i], catalog.CaliberName(matches[i], preferences, text), filter.Selected(matches[i].Id), T("Graph.Only"), i);
            }
            caliberScroll.content.sizeDelta = new Vector2(0, matches.Length * 39 + 6);
        }

        internal void Rebind(bool save, bool resetTable = false)
        {
            if (catalog == null) return;
            tooltipAmmo = null;
            tooltipFrame.gameObject.SetActive(false);
            var timer = Stopwatch.StartNew();
            var filter = catalog.Selector(preferences);
            string reveal = application.State.TemporaryGraphReveal;
            entries = filter.Visible(text, reveal);
            columns = catalog.Columns.Where(preferences.Columns.Contains).ToArray();
            if (columns.Length == 0) columns = new[] { "Name" };
            string sort = columns.Contains(preferences.SortKey) ? preferences.SortKey : columns[0];
            table.Bind(catalog, preferences, text, filter.Sort(entries, text, sort), columns, resetTable);
            var choices = catalog.AxisChoices(preferences);
            var axisX = catalog.FirstAxis(preferences.XAxis, choices);
            var axisY = catalog.FirstAxis(preferences.YAxis, choices);
#if AMMOGRAPH_DIAGNOSTICS
            xAxis = axisX;
            yAxis = axisY;
#endif
            var plotted = entries.Where(ammo => GraphCatalog.Value(ammo, axisX).HasValue && GraphCatalog.Value(ammo, axisY).HasValue).ToArray();
            var domain = preferences.DynamicAxes ? plotted : catalog.Reference.Data.Ammunition
                .Where(ammo => ammo.VariantId == reveal || filter.Allowed(ammo) && filter.VariantVisible(ammo));
            plot.Bind(catalog, plotted, domain, axisX, axisY, preferences.Viewport, preferences.LabelsVisible);
            plot.SetSelection(preferences.SelectedVariant, preferences.ComparisonVariant);
            graphEmpty.text = plotted.Length != 0 ? "" : entries.Length != 0 ? T("Graph.NoMetrics")
                : preferences.Calibers.Length == 0 ? T("Graph.NoCalibers")
                : !catalog.Reference.Data.Ammunition.Any(ammo => filter.Selected(ammo.CaliberId) && filter.Allowed(ammo) && filter.VariantVisible(ammo))
                    ? T("Graph.Hidden") : T("Graph.NoMatches");
            Caption(xButton, "X   " + catalog.MetricLabel(axisX, text));
            Caption(yButton, "Y   " + catalog.MetricLabel(axisY, text));
            Caption(pelletButton, Check(preferences.ShowPellets) + T("Graph.Pellets"));
            Caption(labelButton, Check(preferences.LabelsVisible) + T("Graph.Labels"));
            GraphUi.SetToggle(pelletButton, preferences.ShowPellets);
            GraphUi.SetToggle(labelButton, preferences.LabelsVisible);
            tableTitle.text = T("Graph.Table") + "   " + entries.Length;
            search.SetTextWithoutNotify(preferences.Search);
            caliberSearch.SetTextWithoutNotify(preferences.CaliberSearch);
            RebuildCalibers(filter);
            UpdateDetails();
            Layout();
            UpdateFooter();
            if (save) Save();
            LastRebindMilliseconds = timer.Elapsed.TotalMilliseconds;
        }

        internal double LastRebindMilliseconds { get; private set; }

        internal static string Check(bool enabled) => enabled ? "✓  " : "□  ";

        internal void Sort(string key)
        {
            preferences.Descending = preferences.SortKey == key && !preferences.Descending;
            preferences.SortKey = key;
            var filter = catalog.Selector(preferences);
            table.Bind(catalog, preferences, text, filter.Sort(entries, text, key), columns, true);
            table.RefreshSort();
            Save();
        }

        void PickGroup(IReadOnlyList<ReferenceAmmo> group)
        {
            if (group.Count == 1) Select(group[0]);
            else if (group.Count > 1)
                OpenList(T("Graph.Overlap"), group.Select(ammo => new GraphChoice(
                    catalog.CaliberName(ammo, preferences, text) + "  ·  " + ammo.Name, () =>
                    {
                        CloseModal();
                        Select(ammo);
                    })));
        }

        internal void Select(string id)
        {
            var ammo = catalog?.Reference.FindVariant(id);
            if (ammo != null) Select(ammo);
        }

        void Select(ReferenceAmmo ammo)
        {
            if (ammo == null) return;
            preferences.SelectedVariant = ammo.VariantId;
            plot.SetSelection(preferences.SelectedVariant, preferences.ComparisonVariant);
            table.SelectionChanged();
            requestedScroll = ammo.VariantId;
            UpdateDetails();
            Save();
        }

        void NavigateMagazineCalibers(string template)
        {
            owner.Mode = TabGraphMode.Graph;
            try
            {
                using (var native = new NativeEditorData())
                {
                    var found = catalog.Selector(preferences).NavigateCalibers(native.MagazineCalibers(template));
                    navigationMessage = found ? null : T("Import.NoCompatibleCalibers");
                }
                application.State.TemporaryGraphReveal = null;
                requestedScroll = null;
                SyncChrome();
                Rebind(true, true);
            }
            catch (Exception error)
            {
                navigationMessage = T("Import.NoCompatibleCalibers");
                NativeItemMenus.Warn("Import.NoCompatibleCalibers", error.Message);
                SyncChrome();
                Rebind(false);
            }
        }

        internal void Navigate(string id)
        {
            if (catalog == null) return;
            owner.Mode = TabGraphMode.Graph;
            var filter = catalog.Selector(preferences);
            var ammo = filter.Navigate(id);
            if (ammo == null)
            {
                navigationMessage = T("Graph.NavigationMissing");
            }
            else
            {
                bool hidden = !filter.Allowed(ammo);
                application.State.TemporaryGraphReveal = hidden ? ammo.VariantId : null;
                navigationMessage = hidden ? T("Graph.TemporaryReveal") : null;
                requestedScroll = ammo.VariantId;
            }
            SyncChrome();
            Rebind(ammo != null);
        }

        internal void TogglePin()
        {
            if (preferences.SelectedVariant == null) return;
            preferences.ComparisonVariant = preferences.ComparisonVariant == preferences.SelectedVariant ? null : preferences.SelectedVariant;
            plot.SetSelection(preferences.SelectedVariant, preferences.ComparisonVariant);
            table.SelectionChanged();
            UpdateDetails();
            Save();
        }

        void Hover(IReadOnlyList<ReferenceAmmo> options, Vector2? point = null)
        {
            Rect visible = plot.PlotBounds;
            if (catalog == null || options.Count == 0 || visible.width <= 38 || visible.height <= 4)
            {
                tooltipFrame.gameObject.SetActive(false);
                return;
            }
            float availableWidth = visible.width - 8;
            if (tooltipAmmo != options[0] || tooltipBaseline != preferences.ComparisonVariant ||
                tooltipGroupSize != options.Count || Mathf.Abs(tooltipAvailableWidth - availableWidth) > .1f)
            {
                tooltipAmmo = options[0];
                tooltipBaseline = preferences.ComparisonVariant;
                tooltipGroupSize = options.Count;
                tooltipAvailableWidth = availableWidth;
                EditorFlow.Clear(tooltipRows);
                var flow = new EditorFlow(Ui, tooltipRows, rowSpacing: 2);
                float contentWidth = flow.TooltipHeading(tooltipAmmo.Name, availableWidth - 12);
                tooltipWidth = contentWidth + 12;
                if (options.Count > 1)
                    flow.Wrapped(string.Format(catalog.Culture, T("Graph.GroupHint"), options.Count), contentWidth, GraphUi.Muted);
                flow.ReferenceMetrics(catalog, tooltipAmmo, preferences, text, contentWidth);
                tooltipHeight = flow.ContentHeight + 12;
            }
            float width = tooltipWidth;
            float height = Mathf.Min(visible.height - 4, tooltipHeight);
            Vector2 marker = point ?? new Vector2(visible.xMax, visible.yMax);
            float left = marker.x + 14 + width <= visible.xMax ? marker.x + 14 : marker.x - width - 14;
            float bottom = marker.y + height + 12 <= visible.yMax ? marker.y + 12 : marker.y - height - 12;
            left = Mathf.Clamp(left, visible.xMin, visible.xMax - width);
            bottom = Mathf.Clamp(bottom, visible.yMin, visible.yMax - height);
            var origin = plotPanel.InverseTransformPoint(plot.rectTransform.TransformPoint(new Vector3(left, bottom)));
            GraphUi.Anchor(tooltipFrame, plotPanel.pivot.x, plotPanel.pivot.y, plotPanel.pivot.x, plotPanel.pivot.y,
                origin.x, origin.y, origin.x + width, origin.y + height);
            tooltipFrame.gameObject.SetActive(true);
        }

        void UpdateDetails()
        {
            var ammo = catalog.Reference.FindVariant(preferences.SelectedVariant);
            var baseline = catalog.Reference.FindVariant(preferences.ComparisonVariant);
            detailName.text = ammo?.Name ?? T("Graph.SelectAmmo");
            detailCaliber.text = ammo == null ? "" : catalog.CaliberName(ammo, preferences, text) +
                (ammo.ProjectileCount > 1 ? "  ·  " + string.Format(catalog.Culture, T("Graph.ProjectileCount"), ammo.ProjectileCount) : "");
            pinButton.interactable = ammo != null;
            Caption(pinButton, ammo != null && ammo == baseline ? T("Graph.Unpin") : T("Graph.Pin"));
            GraphUi.SetToggle(pinButton, ammo != null && ammo == baseline);
            if (ammo?.TemplateId != currentIconId)
            {
                currentIconId = ammo?.TemplateId;
                detailImage.Bind(art, itemImage, currentIconId);
                localObservation = ammo == null ? null : LocalTemplateData.Observe(catalog.Reference, ammo.TemplateId);
                if (ammo != null) localChecks++;
            }

            EditorFlow.Clear(detailsScroll.content);
            if (ammo == null)
            {
                detailsScroll.content.sizeDelta = Vector2.zero;
                return;
            }

            var stats = preferences.DetailAttributes.Length == 0 ? GraphCatalog.DefaultDetails.Concat(catalog.Reference.Data.Metrics
                .Where(metric => metric.Representation == "referenceStk").Select(metric => metric.Id))
                : preferences.DetailAttributes;
            var flow = new EditorFlow(Ui, detailsScroll.content);
            float width = Mathf.Max(150, details.rect.width - 26);
            if (baseline != null) flow.Wrapped(T("Graph.Pinned") + " " + baseline.Name, width, GraphUi.Ink);
            flow.ReferenceMetrics(catalog, ammo, preferences, text, width,
                stats.Distinct().Where(key => catalog.Metric(key) != null), showUnits: true);
            if (localObservation != null && localObservation.Status == LocalTemplateStatus.Different)
            {
                var values = new Dictionary<string, object>
                {
                    ["Caliber"] = localObservation.Caliber, ["ProjectileCount"] = localObservation.ProjectileCount,
                    ["Damage"] = localObservation.DamagePerProjectile, ["PenetrationPower"] = localObservation.Penetration,
                    ["InitialSpeed"] = localObservation.InitialSpeed, ["ArmorDamage"] = localObservation.ArmorDamage
                };
                flow.Wrapped(T("Graph.EffectiveValues"), width, GraphUi.Accent);
                foreach (string key in localObservation.DifferingFields)
                {
                    string effective = values.TryGetValue(key, out var value) && value != null
                        ? Convert.ToString(value, catalog.Culture) : "—";
                    if (key == "Damage") effective += " " + T("Graph.PerProjectile");
                    flow.Metric(catalog.MetricLabel(key, text), effective, width);
                }
            }
            else if (localObservation?.Status == LocalTemplateStatus.Missing || localObservation?.Status == LocalTemplateStatus.Unavailable)
                flow.Wrapped(T("Graph.Local." + localObservation.Status), width, GraphUi.Muted);
            flow.End();
            detailsScroll.verticalNormalizedPosition = 1;
        }

        LocalAmmoObservation localObservation;

        GraphSettings settings;
        int sessionRevision = -1;

        internal void OpenSettings(int category)
        {
            if (preferences == null) return;
            CloseModal();
            var frame = CreateModal(T("Graph.Settings"), 1100, 700);
            settings = new GraphSettings(frame, Ui, application, catalog, preferences, text, () =>
            {
                if (catalog != null) Rebind(true);
                else Save();
                editor?.RefreshSettings();
            }, category);
        }

        void OpenList(string title, IEnumerable<GraphChoice> choices)
        {
            CloseModal();
            var frame = CreateModal(title, 720, 585);
            var scroll = GraphUi.Scroll(frame, "Available entries", false, true);
            GraphUi.Anchor(Rect(scroll), 0, 0, 1, 1, 12, 12, -12, -57);
            var options = choices.ToArray();
            for (int i = 0; i < options.Length; i++)
            {
                var option = options[i];
                var button = Ui.Button(scroll.content, option.Label, option.Activate, 18, false, styled: false);
                GraphUi.Anchor(Rect(button), 0, 1, 1, 1, 0, -i * 43 - 39, 0, -i * 43);
            }
            scroll.content.sizeDelta = new Vector2(0, options.Length * 43 + 4);
        }

        RectTransform CreateModal(string title, float width, float height)
        {
            modal = GraphUi.Rect("AmmoGraph modal", root);
            GraphUi.Anchor(modal, 0, 0, 1, 1);
            GraphUi.Glass(modal);
            var frame = GraphUi.Rect(title, modal);
            GraphUi.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f,
                -width / 2, -height / 2, width / 2, height / 2);
            GraphUi.Paint(frame, GraphUi.Background, true);
            var heading = Ui.Label(frame, title, 26);
            GraphUi.Anchor(heading.rectTransform, 0, 1, 1, 1, 12, -49, -133, -6);
            var close = Ui.Button(frame, T("Graph.Close"), CloseModal, 17);
            GraphUi.Anchor(Rect(close), 1, 1, 1, 1, -120, -46, -12, -9);
            return frame;
        }

        internal void CloseModal()
        {
            if (axisOwner != null)
            {
                GraphUi.DropdownOpen(axisOwner == xButton ? xArrow : yArrow, false);
                axisOwner = null;
            }
            if (modal != null)
            {
                modal.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(modal.gameObject);
            }
            modal = null;
            settings = null;
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal RectTransform ProbeRoot => root;
        internal RectTransform ProbeSettings => modal;
        internal RectTransform ProbeTooltip => tooltipFrame;
        internal Vector2 ProbePoint(string variant) => plot.ProbePoint(variant);
        internal void ZoomForProbe() => plot.Zoom(1.7);
        internal void ClearReferenceForProbe() => lastReference = null;
        internal double LastPlotMilliseconds => plot.LastRebuildMilliseconds;
        internal int OwnedTransforms => root.GetComponentsInChildren<Transform>(true).Length;
        internal void ScrollForProbe()
        {
            for (int i = 0; i < 10; i++) table.ScrollTo(entries[i * (entries.Length - 1) / 9].VariantId);
            table.ScrollToEnd();
        }

        internal void ClickColumnForProbe(string key)
        {
            string label = catalog.MetricLabel(key, text);
            var button = modal.GetComponentsInChildren<Button>().Single(control =>
                control.GetComponentInChildren<TMP_Text>().text.EndsWith(label, StringComparison.Ordinal));
            button.onClick.Invoke();
        }
        internal void BindForProbe(ReferenceCatalog source)
        {
            catalog = new GraphCatalog(source);
            Rebind(false);
        }

        internal bool ModalVisible => modal != null;
        internal void OpenOverlapForProbe()
        {
            var overlap = entries.Where(ammo => GraphCatalog.Value(ammo, xAxis).HasValue && GraphCatalog.Value(ammo, yAxis).HasValue)
                .GroupBy(ammo => new { X = GraphCatalog.Value(ammo, xAxis), Y = GraphCatalog.Value(ammo, yAxis) })
                .FirstOrDefault(group => group.Count() > 1);
            if (overlap != null) PickGroup(overlap.ToArray());
        }

#endif

        void Save() => application.QueueGraphSave();

        internal SimulatorEditorView Editor => editor;
        internal string DiagnosticUiState => !Active ? null : Mode == TabGraphMode.Graph ? "Graph" : editor?.DiagnosticUiState;

        public void Dispose()
        {
            try { Hide(); }
            finally
            {
                try { editor?.Dispose(); }
                finally
                {
                    art.Clear();
                    if (root != null) UnityEngine.Object.Destroy(root.gameObject);
                }
            }
        }

        sealed class CaliberRow
        {
            internal readonly RectTransform Root;
            readonly Button toggle, only;
            string id;

            internal CaliberRow(Transform parent, GraphUi ui, Action<string, bool> select)
            {
                Root = GraphUi.Rect("Caliber row", parent);
                toggle = ui.Button(Root, "", () => select(id, false), 17, false);
                only = ui.Button(Root, "", () => select(id, true), 14);
                GraphUi.Anchor(Rect(toggle), 0, 0, 1, 1, 0, 0, -56, 0);
                GraphUi.Anchor(Rect(only), 1, 0, 1, 1, -53, 0, 0, 0);
            }

            internal void Bind(GraphCaliber caliber, string name, bool selected, string exclusive, int index)
            {
                id = caliber.Id;
                GraphUi.Anchor(Root, 0, 1, 1, 1, 0, -39 * index - 35, 0, -39 * index);
                var label = toggle.GetComponentInChildren<TMP_Text>();
                label.text = NativeScatterPlot.CaliberSymbol(caliber.ColorIndex) + " " + name;
                label.color = NativeScatterPlot.CaliberColor(caliber.ColorIndex);
                toggle.GetComponent<Image>().color = selected ? GraphUi.Selected : GraphUi.Field;
                only.GetComponentInChildren<TMP_Text>().text = exclusive;
            }
        }
    }

    internal sealed class GraphChoice
    {
        internal readonly string Label;
        internal readonly Action Activate;
        internal GraphChoice(string label, Action activate) { Label = label; Activate = activate; }
    }

    internal sealed class GraphResize : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal Action<float> Change { get; set; }
        internal Image Color { get; set; }
        Vector2 previous;
        public void OnBeginDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent, e.position, e.pressEventCamera, out previous);
            Color.color = GraphUi.Selected;
        }
        public void OnDrag(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent, e.position, e.pressEventCamera, out var next))
                return;
            Change?.Invoke(next.y - previous.y);
            previous = next;
        }
        public void OnEndDrag(PointerEventData e) { Color.color = GraphUi.Field; }
    }
}
