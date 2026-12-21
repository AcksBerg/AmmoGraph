using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class SimulationResultView : IDisposable
    {
        readonly GraphUi ui;
        readonly ClientApplication application;
        readonly SimulationResult result;
        readonly SimulationChartPreferences preferences;
        readonly Func<string, EditorItem> describe;
        readonly Func<string, string> slotPath;
        readonly Func<GraphCatalog> reference;
        readonly ClientText text;
        readonly CultureInfo culture;
        readonly RectTransform root, chartRow, legend;
        readonly ScrollRect legendScroll;
        readonly Button trialButton;
        readonly RectTransform trialArrow;
        readonly float chartTop;
        readonly ScrollRect timeline;
        readonly NativeSimulationPlot plot;
        readonly TMP_Text trialCaption, deathStatistics;
        readonly TMP_Text[] killMarkers = new TMP_Text[3];
        readonly List<SimulationSeriesChoice> series = new List<SimulationSeriesChoice>();
        readonly TMP_Text[] hpAxis = new TMP_Text[5];
        readonly List<KeyValuePair<TMP_Text, TMP_Text>> labels = new List<KeyValuePair<TMP_Text, TMP_Text>>();
        RectTransform tooltip, menu;
        SimulationChartData data;
        GraphCatalog tooltipCatalog;
        int hover = -1;
        float viewportWidth, viewportHeight, viewWidth, viewHeight;
        int legendColumns;

        internal SimulationResultView(RectTransform parent, GraphUi ui, ClientApplication application, SimulationResult result,
            Func<string, EditorItem> describe, Func<string, string> slotPath, Func<GraphCatalog> reference)
        {
            this.ui = ui;
            this.application = application;
            this.result = result;
            this.describe = describe;
            this.slotPath = slotPath;
            this.reference = reference;
            preferences = application.State.SimulationChart;
            text = application.Text;
            culture = application.Language == "de" ? CultureInfo.GetCultureInfo("de-DE") : CultureInfo.InvariantCulture;
            root = GraphUi.Rect("Simulation results", parent);
            GraphUi.Anchor(root, 0, 0, 1, 1, 11, 7, -11, -74);
            var flow = new EditorFlow(ui, root);
            flow.Text(T("Results.Summary", result.Runs.Count, result.SuccessfulKills, result.SurvivingTargets, N(result.KillPercent, "%")), 28, 18, GraphUi.Accent);
            var deathRow = flow.Row(28);
            deathStatistics = ui.Label(deathRow, T("Results.DeathStats", N(result.MeanDeathShot), N(result.MinimumDeathShot), N(result.MaximumDeathShot)), 16);
            deathStatistics.enableAutoSizing = true;
            deathStatistics.fontSizeMin = 12;
            deathStatistics.fontSizeMax = 16;
            deathStatistics.enableWordWrapping = true;
            trialButton = ui.Dropdown(deathRow, "", TrialMenu, out trialArrow);
            trialCaption = trialButton.GetComponentInChildren<TMP_Text>();
            trialCaption.enableAutoSizing = true;
            trialCaption.fontSizeMin = 12;
            trialCaption.fontSizeMax = 16;
            if (!result.MeasuredArmorContacts)
                flow.Text(T("Results.RerunArmor"), 30, 14, GraphUi.Muted);
            chartTop = flow.Height;
            chartRow = GraphUi.Rect("Combined chart panel", root);
            GraphUi.Paint(chartRow, GraphUi.Background);
            timeline = GraphUi.Scroll(chartRow, "Shot timeline", true, false);
            GraphUi.Anchor((RectTransform)timeline.transform, 0, 0, 1, 1, 50, 20, -58, -22);
            timeline.inertia = false;
            var track = GraphUi.Rect("Shot scrollbar", chartRow);
            GraphUi.Anchor(track, 0, 0, 1, 0, 50, 3, -58, 15);
            PaintScrollbar(track);
            var canvas = GraphUi.Rect("Combined ballistics chart", timeline.viewport);
            GraphUi.Anchor(canvas, 0, 0, 1, 1);
            plot = canvas.gameObject.AddComponent<NativeSimulationPlot>();
            plot.Preferences = preferences;
            plot.Hover = Hover;
            timeline.onValueChanged.AddListener(_ => { ClearTooltip(); RepositionChart(); });
            for (int i = 0; i < killMarkers.Length; i++)
                killMarkers[i] = ui.Label(canvas, size: 13, alignment: TextAlignmentOptions.Center);
            AxisTitle(T("Results.PercentAxis"), false);
            AxisTitle(T("Results.HpAxis"), true);
            for (int i = 0; i <= 4; i++)
            {
                AxisLabel((i * 25).ToString(culture) + "%", i, false);
                hpAxis[i] = AxisLabel("", i, true);
            }
            legend = GraphUi.Rect("Permanent simulation legend", root);
            var legendHeader = GraphUi.Rect("Legend heading and actions", legend);
            GraphUi.Anchor(legendHeader, 0, 1, 1, 1, 0, -28, 0, 0);
            var heading = ui.Label(legendHeader, T("Results.Legend"), 16);
            GraphUi.Anchor(heading.rectTransform, 0, 0, .45f, 1, 5, 0, 0, 0);
            var showAll = ui.Button(legendHeader, text["Graph.ShowAll"], () => SetAll(true), 14);
            GraphUi.Anchor((RectTransform)showAll.transform, 1, 0, 1, 1, -304, 0, -154, 0);
            var hideAll = ui.Button(legendHeader, T("Results.HideAll"), () => SetAll(false), 14);
            GraphUi.Anchor((RectTransform)hideAll.transform, 1, 0, 1, 1, -150, 0, 0, 0);
            legendScroll = MenuScroll(legend, 33);
            SetTrial(null);
        }

        string T(string key, params object[] args) => args.Length == 0 ? text[key] : string.Format(culture, text[key], args);
        string N(double? value, string unit = "") => value.HasValue ? value.Value.ToString("0.##", culture) + unit : T("Results.Missing");
        string Name(string id, bool abbreviated = false)
        {
            if (string.IsNullOrEmpty(id)) return T("Results.Missing");
            var item = describe(id);
            return (abbreviated ? item?.ShortName : item?.Name) ?? id;
        }

        Button Control(RectTransform row, float left, float right, string caption, Action action, bool styled = true)
        {
            var button = ui.Button(row, caption, action, styled: styled);
            GraphUi.Anchor((RectTransform)button.transform, left, 0, right, 1, left == 0 ? 0 : 2, 0, right == 1 ? 0 : -2, 0);
            return button;
        }

        void PaintScrollbar(RectTransform track)
        {
            GraphUi.Paint(track, GraphUi.Field, true);
            var area = GraphUi.Rect("Track", track);
            GraphUi.Anchor(area, 0, 0, 1, 1, 2, 2, -2, -2);
            var thumb = GraphUi.Rect("Thumb", area);
            GraphUi.Anchor(thumb, 0, 0, 1, 1);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = thumb;
            scrollbar.targetGraphic = GraphUi.Paint(thumb, GraphUi.Muted, true);
            timeline.horizontalScrollbar = scrollbar;
            timeline.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        void AxisTitle(string title, bool right)
        {
            var label = ui.Label(chartRow, title, 13, right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left);
            GraphUi.Anchor(label.rectTransform, 0, 1, 1, 1, 6, -22, -6, -2);
            label.color = GraphUi.Muted;
        }

        TMP_Text AxisLabel(string value, int i, bool right)
        {
            var label = ui.Label(chartRow, value, 13, right ? TextAlignmentOptions.Left : TextAlignmentOptions.Right);
            float y = i / 4f;
            float pixel = 20 + NativeSimulationPlot.Bottom - y * (42 + NativeSimulationPlot.Bottom + NativeSimulationPlot.Top);
            float edge = right ? 1 : 0;
            GraphUi.Anchor(label.rectTransform, edge, y, edge, y, right ? -52 : 0, pixel - 8,
                right ? -1 : 44, pixel + 9);
            label.color = GraphUi.Muted;
            return label;
        }

        void SetTrial(MagazineResult trial)
        {
            ClearTransient();
            data = new SimulationChartData(result, trial);
            if (plot.Data == null) plot.AssignArmorColors(data.Armor);
            plot.Data = data;
            trialCaption.text = trial == null ? T("Results.AllTrials") : T("Results.Trial", trial.Index);
            ApplyChartPreferences();
            RebuildLegend();
        }

        void ApplyChartPreferences()
        {
            plot.Extent = data.Shots.Length;
            plot.Hp = data.HpMaximum(preferences);
            for (int i = 0; i <= 4; i++) hpAxis[i].text = N(plot.Hp * i / 4);
            LayoutChart();
        }

        void LayoutChart()
        {
            viewportWidth = timeline.viewport.rect.width;
            viewportHeight = timeline.viewport.rect.height;
            if (viewportWidth <= 0 || plot.Extent == 0) return;
            plot.Cell = Mathf.Max(76, viewportWidth / plot.Extent);
            timeline.StopMovement();
            timeline.content.sizeDelta = new Vector2(plot.Cell * plot.Extent, viewportHeight);
            timeline.content.anchoredPosition = new Vector2(-Mathf.Clamp(plot.Offset, 0, Mathf.Max(0, timeline.content.rect.width - viewportWidth)), 0);
            RepositionChart();
        }

        void RepositionChart()
        {
            if (data == null || plot.Cell <= 0) return;
            plot.Offset = Mathf.Max(0, -timeline.content.anchoredPosition.x);
            plot.SetVerticesDirty();
            UpdateLabels();
        }

        void UpdateLabels()
        {
            int first = Math.Max(0, Mathf.FloorToInt(plot.Offset / plot.Cell));
            int last = Math.Min(plot.Extent, Mathf.CeilToInt((plot.Offset + viewportWidth) / plot.Cell));
            while (labels.Count < last - first)
            {
                var name = ui.Label(plot.transform, size: 13, alignment: TextAlignmentOptions.Bottom);
                name.enableWordWrapping = true;
                var number = ui.Label(plot.transform, size: 13, alignment: TextAlignmentOptions.Center);
                labels.Add(new KeyValuePair<TMP_Text, TMP_Text>(name, number));
            }
            for (int i = 0; i < labels.Count; i++)
            {
                var row = labels[i];
                int index = first + i;
                bool visible = index < last;
                row.Key.gameObject.SetActive(visible && preferences.Visible(SimulationChartData.Names));
                row.Value.gameObject.SetActive(visible);
                if (!visible) continue;
                var shot = data.Shots[index];
                float left = plot.Center(index) - plot.Cell / 2 + 3;
                float bottom = NativeSimulationPlot.Bottom + plot.HeightOf(plot.VisibleStack(shot)) + 4;
                GraphUi.Anchor(row.Key.rectTransform, 0, 0, 0, 0, left, bottom, left + plot.Cell - 6, bottom + 37);
                GraphUi.Anchor(row.Value.rectTransform, 0, 0, 0, 0, left, 0, left + plot.Cell - 6, 24);
                row.Key.text = Name(shot.Template, true);
                row.Key.color = shot.Fired > 0 ? GraphUi.Ink : GraphUi.Muted;
                row.Value.text = (index + 1).ToString(culture);
                row.Value.color = GraphUi.Muted;
            }
            for (int i = 0; i < killMarkers.Length; i++)
            {
                var label = killMarkers[i];
                bool applicable = i < data.LethalMarkers.Length;
                float position = applicable ? plot.MarkerX(data.LethalMarkers[i].Shot) : -1;
                bool visible = applicable && preferences.Visible(data.LethalMarkers[i].Id) &&
                    position >= 0 && position <= viewportWidth;
                label.gameObject.SetActive(visible);
                if (!visible) continue;
                var marker = data.LethalMarkers[i];
                float half = Mathf.Min(126, viewportWidth / 2);
                float center = Mathf.Clamp(position, half, viewportWidth - half);
                float y = -17 * i;
                GraphUi.Anchor(label.rectTransform, 0, 1, 0, 1, center - half, y - 17, center + half, y);
                label.color = plot.SeriesColor(marker.Id);
                label.text = MarkerLabel(marker.Id) + " · " + N(marker.Shot);
            }
        }

        string MarkerLabel(string id)
        {
            switch (id)
            {
                case SimulationChartData.EarliestDeath: return T("Results.EarliestLethal");
                case SimulationChartData.MeanDeath: return T("Results.AverageLethal");
                case SimulationChartData.LatestDeath: return T("Results.LatestLethal");
                default: return T("Results.Lethal");
            }
        }

        internal void Tick()
        {
            if (viewWidth != root.rect.width || viewHeight != root.rect.height)
            {
                bool widthChanged = viewWidth != root.rect.width;
                viewWidth = root.rect.width;
                viewHeight = root.rect.height;
                int columns = Mathf.Clamp(Mathf.FloorToInt(viewWidth / 320), 1, 4);
                if (widthChanged || columns != legendColumns)
                {
                    legendColumns = columns;
                    RebuildLegend();
                }
                else LayoutPanels();
            }
            if (viewportWidth != timeline.viewport.rect.width || viewportHeight != timeline.viewport.rect.height) LayoutChart();
        }

        void LayoutPanels()
        {
            float trialWidth = Mathf.Min(250, Mathf.Max(0, viewWidth * .32f));
            GraphUi.Anchor(deathStatistics.rectTransform, 0, 0, 1, 1, 8, 0, -trialWidth - 8, 0);
            GraphUi.Anchor((RectTransform)trialButton.transform, 1, 0, 1, 1, -trialWidth, 0, 0, 0);
            float space = Mathf.Clamp((viewHeight - chartTop) * .29f, 86, 220);
            float legendHeight = Mathf.Min(space, legendScroll.content.sizeDelta.y + 47);
            GraphUi.Anchor(chartRow, 0, 0, 1, 1, 0, legendHeight + 8, 0, -chartTop);
            GraphUi.Anchor(legend, 0, 0, 1, 0, 0, 0, 0, legendHeight);
            GraphUi.FitVerticalScrollbar(legendScroll);
        }

        internal void SetVisible(bool visible)
        {
            if (!visible) ClearTransient();
            root.gameObject.SetActive(visible);
        }

        internal void SetHeaderHeight(float height)
        {
            var offset = root.offsetMax;
            if (offset.y != -height)
                root.offsetMax = new Vector2(offset.x, -height);
        }

        internal void ClearTransient()
        {
            ClearTooltip();
            CloseMenu();
        }

        void CloseMenu()
        {
            if (menu != null)
            {
                menu.gameObject.SetActive(false);
                Object.Destroy(menu.gameObject);
            }
            menu = null;
            GraphUi.DropdownOpen(trialArrow, false);
        }

        internal void ClearTooltip()
        {
            if (tooltip != null)
            {
                tooltip.gameObject.SetActive(false);
                Object.Destroy(tooltip.gameObject);
            }
            tooltip = null;
            hover = -1;
            plot.Selected = -1;
            plot.SetVerticesDirty();
        }

        void Hover(int index, PointerEventData pointer)
        {
            var catalog = reference();
            if (menu != null || index == hover && catalog == tooltipCatalog) return;
            if (index < 0 && tooltip != null && RectTransformUtility.RectangleContainsScreenPoint(tooltip, pointer.position, pointer.enterEventCamera)) return;
            ClearTooltip();
            if (index < 0) return;
            hover = index;
            tooltipCatalog = catalog;
            plot.Selected = index;
            plot.SetVerticesDirty();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, pointer.enterEventCamera, out var point);
            float width = Mathf.Min(620, root.rect.width - 18);
            float maxHeight = Mathf.Max(80, root.rect.height - 18);
            tooltip = GraphUi.Rect("Cartridge tooltip", root);
            GraphUi.Tooltip(tooltip, true);
            var content = GraphUi.Scroll(tooltip, "Cartridge tooltip details", false, true);
            const float inset = 6;
            GraphUi.InsetRow((RectTransform)content.transform, 0, 1, inset);
            float contentWidth = width - 2 * inset;
            float height = DrawCartridgeTooltip(content.content, data.Shots[index], catalog, contentWidth) + 2 * inset;
            if (height > maxHeight)
            {
                GraphUi.AddVerticalScrollbar(content);
                EditorFlow.Clear(content.content);
                DrawCartridgeTooltip(content.content, data.Shots[index], catalog, contentWidth + content.viewport.offsetMax.x);
                height = maxHeight;
            }
            float x = point.x - root.rect.xMin + 12;
            if (x + width > root.rect.width - 5) x -= width + 24;
            float y = Mathf.Clamp(root.rect.yMax - point.y - 7, 5, root.rect.height - height - 5);
            GraphUi.Top(tooltip, Mathf.Clamp(x, 5, root.rect.width - width - 5), y, width, height);
            var exit = tooltip.gameObject.AddComponent<GraphHover>();
            exit.Changed = over => { if (!over) ClearTooltip(); };
        }

        float DrawCartridgeTooltip(RectTransform content, SimulationChartShot shot, GraphCatalog catalog, float width)
        {
            var flow = new EditorFlow(ui, content, rowSpacing: 2);
            var ammo = catalog?.Reference.FindCartridge(shot.Template);
            var settings = application.State.Graph;
            string penetration = GraphCatalog.AmmoPickerStat(catalog, ammo, "PenetrationPower", "Editor.PenetrationAbbreviation", settings, text);
            string damage = GraphCatalog.AmmoPickerStat(catalog, ammo, "Damage", "Editor.DamageAbbreviation", settings, text);
            flow.Wrapped(T("Results.Shot", shot.Index, Name(shot.Template)) + " · " + penetration + " · " + damage +
                " (" + T("Results.ReferenceAmmoStats") + ")", width, GraphUi.Accent);
            AddMetrics(flow, shot, width);
            content.sizeDelta = new Vector2(0, flow.ContentHeight);
            return flow.ContentHeight;
        }

        void AddMetrics(EditorFlow flow, SimulationChartShot shot, float width)
        {
            if (data.Trial == null)
                flow.Metric(T("Results.FiredTrials"), T("Results.OutOf", shot.Fired, shot.Cohort), width);
            flow.Metric(T("Results.Blunt"), N(shot.Blunt, " HP"), width);
            flow.Metric(T("Results.Impact"), N(shot.Impact, " HP"), width);
            flow.Metric(T("Results.TotalDamage"), N(shot.Damage, " HP"), width);
            flow.Metric(T("Results.Cumulative"), N(shot.Cumulative, " HP"), width);
            string penetration = T("Results.Missing");
            if (shot.PenetrationSamples > 0)
            {
                string outcome = data.Trial == null ? N(shot.Penetration, "%") :
                    T(shot.Penetrations > 0 ? "Results.UnblockedBody" : "Results.NoUnblockedBody");
                penetration = outcome + " · " + T("Results.OutOf", shot.Penetrations, shot.PenetrationSamples);
            }
            flow.Metric(T(data.Trial == null ? "Results.Penetration" : "Results.ObservedPenetration"), penetration, width);
            flow.Metric(T("Results.RootsSelected"), T("Results.OutOf", shot.Selected, shot.Roots), width);
            foreach (var armor in data.Armor)
            {
                bool observed = shot.Armor.TryGetValue(armor.Id, out var item);
                string condition = observed ? N(item.Durability) + "/" + N(item.OriginalMax) + " (" + N(item.Percent, "%") + ")" :
                    T("Results.Missing");
                flow.Metric(ArmorName(armor.Path, armor.Template), condition, width);
            }
        }

        string ArmorName(string path, string template) => slotPath(path) + " · " + Name(template);

        RectTransform OpenTrialMenu()
        {
            if (menu != null) { CloseMenu(); return null; }
            ClearTooltip();
            menu = GraphUi.Rect("Simulation result menu blocker", root);
            GraphUi.Anchor(menu, 0, 0, 1, 1);
            GraphUi.Paint(menu, Color.clear, true);
            menu.gameObject.AddComponent<Button>().onClick.AddListener(CloseMenu);
            var frame = GraphUi.Rect("Trial selector", menu);
            GraphUi.Frame(frame, GraphUi.Panel, true);
            GraphUi.DropdownOpen(trialArrow, true);
            float width = Mathf.Min(425, root.rect.width - 20);
            float height = Mathf.Min(440, root.rect.height - 20);
            var corners = new Vector3[4];
            ((RectTransform)trialButton.transform).GetWorldCorners(corners);
            var edge = root.InverseTransformPoint(corners[3]);
            float left = Mathf.Clamp(edge.x - root.rect.xMin - width, 6, root.rect.width - width - 6);
            float top = Mathf.Clamp(root.rect.yMax - edge.y + 4, 6, root.rect.height - height - 6);
            GraphUi.Top(frame, left, top, width, height);
            var title = ui.Label(frame, T("Results.Trials"), 20);
            var close = ui.Button(frame, text["Graph.Close"], CloseMenu, 14);
            var caption = close.GetComponentInChildren<TMP_Text>();
            float closeWidth = Mathf.Min(width * .48f, Mathf.Max(92, caption.GetPreferredValues().x + 24));
            GraphUi.Anchor((RectTransform)close.transform, 1, 1, 1, 1, -closeWidth - 6, -34, -6, -6);
            GraphUi.Anchor(title.rectTransform, 0, 1, 1, 1, 10, -38, -closeWidth - 14, -5);
            return frame;
        }

        void TrialMenu()
        {
            var frame = OpenTrialMenu();
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            var rows = new[] { (MagazineResult)null }.Concat(result.Runs);
            foreach (var run in rows)
            {
                string caption = run == null ? T("Results.AllTrials") : T("Results.Trial", run.Index) + " · " + TrialOutcome(run);
                var item = Control(flow.Row(32), 0, 1, caption, () => SetTrial(run), styled: false);
                item.image.color = ReferenceEquals(run, data.Trial) ? GraphUi.Selected : GraphUi.Field;
            }
            scroll.content.sizeDelta = new Vector2(0, flow.ContentHeight);
            GraphUi.FitVerticalScrollbar(scroll);
        }

        void RebuildLegend()
        {
            EditorFlow.Clear(legendScroll.content);
            series.Clear();
            if (legendColumns < 1) return;
            AddSeries(SimulationChartData.Blunt, T("Results.Blunt"));
            AddSeries(SimulationChartData.Impact, T("Results.Impact"));
            AddSeries(SimulationChartData.Cumulative, T("Results.Cumulative"));
            AddSeries(SimulationChartData.Penetration, T("Results.Penetration"));
            foreach (var marker in data.LethalMarkers) AddSeries(marker.Id, MarkerLabel(marker.Id));
            AddSeries(SimulationChartData.Names, T("Results.AmmoLabels"));
            foreach (var part in data.Armor) AddSeries(part.Id, ArmorName(part.Path, part.Template));

            var flow = new EditorFlow(ui, legendScroll.content);
            float captionWidth = Mathf.Max(110, (viewWidth - 35) / legendColumns - 62);
            for (int start = 0; start < series.Count; start += legendColumns)
            {
                var row = flow.Row(27);
                float height = 27;
                for (int column = 0; column < legendColumns && start + column < series.Count; column++)
                {
                    var item = series[start + column];
                    var tile = Control(row, (float)column / legendColumns, (float)(column + 1) / legendColumns, item.Caption,
                        () => ChangeSeries(item.Id));
                    item.Button = tile;
                    item.Label = tile.GetComponentInChildren<TMP_Text>();
                    item.Label.fontSize = 14;
                    item.Label.alignment = TextAlignmentOptions.MidlineLeft;
                    item.Label.enableWordWrapping = true;
                    GraphUi.Anchor(item.Label.rectTransform, 0, 0, 1, 1, 45, 0, -5, 0);
                    var swatchBackground = GraphUi.Rect("Series sample background", tile.transform);
                    GraphUi.Anchor(swatchBackground, 0, .5f, 0, .5f, 6, -10, 39, 10);
                    GraphUi.Paint(swatchBackground, GraphUi.Panel);
                    var sample = GraphUi.Rect("Series sample", swatchBackground);
                    GraphUi.Anchor(sample, 0, 0, 1, 1, 2, 0, -2, 0);
                    if (item.Id == SimulationChartData.Names)
                        item.Sample = ui.Label(sample, "Aa", 15, TextAlignmentOptions.Center);
                    else
                    {
                        var swatch = sample.gameObject.AddComponent<SimulationSeriesSwatch>();
                        swatch.Series = item.Id;
                        swatch.raycastTarget = false;
                        item.Sample = swatch;
                    }
                    height = Mathf.Max(height, item.Label.GetPreferredValues(item.Caption, captionWidth, 10000).y + 6);
                }
                if (height > 27) flow.ResizeLast(row, height - 27);
            }
            flow.End();
            UpdateLegendVisibility();
            LayoutPanels();
        }

        void AddSeries(string id, string caption) => series.Add(new SimulationSeriesChoice(id, caption));

        void UpdateLegendVisibility()
        {
            foreach (var item in series)
            {
                bool visible = preferences.Visible(item.Id);
                Color ink = plot.SeriesColor(item.Id);
                item.Sample.color = visible ? ink : new Color(ink.r, ink.g, ink.b, .64f);
                GraphUi.SetToggle(item.Button, visible);
                if (!visible) item.Label.color = GraphUi.Muted;
            }
        }

        void ChangeSeries(string id)
        {
            preferences.Set(id, !preferences.Visible(id));
            ChartPresentationChanged();
        }

        void SetAll(bool visible)
        {
            preferences.SetAll(series.Select(item => item.Id), visible);
            ChartPresentationChanged();
        }

        void ChartPresentationChanged()
        {
            ClearTooltip();
            UpdateLegendVisibility();
            ApplyChartPreferences();
            application.QueueGraphSave();
        }

        ScrollRect MenuScroll(RectTransform frame, int top)
        {
            var scroll = GraphUi.Scroll(frame, "Result options", false, true);
            GraphUi.Anchor((RectTransform)scroll.transform, 0, 0, 1, 1, 6, 6, -6, -top);
            GraphUi.AddVerticalScrollbar(scroll);
            return scroll;
        }

        string TrialOutcome(MagazineResult trial) => trial.DeathShot.HasValue ? T("Results.KillAt", trial.DeathShot) : T("Results.Survived");

        public void Dispose()
        {
            ClearTransient();
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }

        sealed class SimulationSeriesChoice
        {
            internal readonly string Id, Caption;
            internal Button Button;
            internal TMP_Text Label;
            internal Graphic Sample;
            internal SimulationSeriesChoice(string id, string caption) { Id = id; Caption = caption; }
        }
    }
}
