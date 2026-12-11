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
        readonly ClientText text;
        readonly CultureInfo culture;
        readonly RectTransform root, chartRow, legend;
        readonly ScrollRect legendScroll;
        readonly Button trialButton;
        readonly float chartTop;
        readonly ScrollRect timeline;
        readonly NativeSimulationPlot plot;
        readonly TMP_Text trialCaption;
        readonly TMP_Text[] killMarkers = new TMP_Text[3];
        readonly List<SimulationSeriesChoice> series = new List<SimulationSeriesChoice>();
        readonly TMP_Text[] hpAxis = new TMP_Text[5];
        readonly List<KeyValuePair<TMP_Text, TMP_Text>> labels = new List<KeyValuePair<TMP_Text, TMP_Text>>();
        RectTransform tooltip, menu;
        SimulationChartData data;
        int hover = -1;
        float viewportWidth, viewportHeight, viewWidth, viewHeight;
        int legendColumns;

        internal SimulationResultView(RectTransform parent, GraphUi ui, ClientApplication application, SimulationResult result,
            Func<string, EditorItem> describe, Func<string, string> slotPath)
        {
            this.ui = ui;
            this.application = application;
            this.result = result;
            this.describe = describe;
            this.slotPath = slotPath;
            preferences = application.State.SimulationChart;
            text = application.Text;
            culture = application.Language == "de" ? CultureInfo.GetCultureInfo("de-DE") : CultureInfo.InvariantCulture;
            root = GraphUi.Rect("Simulation results", parent);
            GraphUi.Anchor(root, 0, 0, 1, 1, 11, 7, -11, -74);
            var flow = new EditorFlow(ui, root);
            flow.Text(T("Results.Summary", result.Runs.Count, result.SuccessfulKills, result.SurvivingTargets, N(result.KillPercent, "%")), 28, 18, GraphUi.Accent);
            flow.Text(T("Results.DeathStats", N(result.MeanDeathShot), N(result.MinimumDeathShot), N(result.MaximumDeathShot)), 25, 16);
            if (!result.MeasuredArmorContacts)
                flow.Text(T("Results.RerunArmor"), 30, 14, GraphUi.Muted);
            var controls = flow.Row(34);
            trialButton = ui.Button(controls, "", TrialMenu, 16);
            GraphUi.Anchor((RectTransform)trialButton.transform, 0, 0, 0, 1, 0, 0, 250, 0);
            trialCaption = trialButton.GetComponentInChildren<TMP_Text>();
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
            plot.Inspect = ShotDetails;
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

        Button Control(RectTransform row, float left, float right, string caption, Action action)
        {
            var button = ui.Button(row, caption, action);
            GraphUi.Anchor((RectTransform)button.transform, left, 0, right, 1, 3, 0, -3, 0);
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
            float space = Mathf.Clamp((viewHeight - chartTop) * .29f, 86, 220);
            float legendHeight = Mathf.Min(space, legendScroll.content.sizeDelta.y + 47);
            GraphUi.Anchor(chartRow, 0, 0, 1, 1, 0, legendHeight + 8, 0, -chartTop);
            GraphUi.Anchor(legend, 0, 0, 1, 0, 0, 0, 0, legendHeight);
        }

        internal void SetVisible(bool visible)
        {
            if (!visible) ClearTransient();
            root.gameObject.SetActive(visible);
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
            if (index == hover || menu != null) return;
            if (index < 0 && tooltip != null && RectTransformUtility.RectangleContainsScreenPoint(tooltip, pointer.position, pointer.enterEventCamera)) return;
            ClearTooltip();
            if (index < 0) return;
            hover = index;
            plot.Selected = index;
            plot.SetVerticesDirty();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, pointer.enterEventCamera, out var point);
            float width = Mathf.Min(620, root.rect.width - 18);
            float maxHeight = Mathf.Max(80, root.rect.height - 18);
            tooltip = GraphUi.Rect("Cartridge tooltip", root);
            GraphUi.Paint(tooltip, GraphUi.Background, true);
            var content = GraphUi.Scroll(tooltip, "Cartridge tooltip details", false, true);
            GraphUi.Anchor((RectTransform)content.transform, 0, 0, 1, 1, 6, 5, -6, -5);
            var flow = new EditorFlow(ui, content.content);
            AddWrapped(flow, T("Results.Shot", data.Shots[index].Index, Name(data.Shots[index].Template)), width - 36, GraphUi.Accent);
            AddMetrics(flow, data.Shots[index], width - 36);
            flow.End();
            float height = Mathf.Min(maxHeight, flow.Height + 19);
            float x = point.x - root.rect.xMin + 12;
            if (x + width > root.rect.width - 5) x -= width + 24;
            float y = Mathf.Clamp(root.rect.yMax - point.y - 7, 5, root.rect.height - height - 5);
            GraphUi.Top(tooltip, Mathf.Clamp(x, 5, root.rect.width - width - 5), y, width, height);
            if (flow.Height + 14 > height) GraphUi.AddVerticalScrollbar(content);
            var exit = tooltip.gameObject.AddComponent<GraphHover>();
            exit.Changed = over => { if (!over) ClearTooltip(); };
        }

        void AddWrapped(EditorFlow flow, string value, float width, Color? color = null)
        {
            var row = flow.Row(18);
            var label = ui.Label(row, value, 15);
            if (color.HasValue) label.color = color.Value;
            label.enableWordWrapping = true;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 5, 0, -5, 0);
            float height = label.GetPreferredValues(value, Mathf.Max(width, 60), 10000).y + 3;
            if (height > 18) flow.ResizeLast(row, height - 18);
        }

        void Metric(EditorFlow flow, string name, string value, float width)
        {
            const float division = .63f;
            var row = flow.Row(17);
            var left = ui.Label(row, name, 15, TextAlignmentOptions.MidlineLeft);
            var right = ui.Label(row, value, 15, TextAlignmentOptions.MidlineRight);
            left.enableWordWrapping = right.enableWordWrapping = true;
            GraphUi.Anchor(left.rectTransform, 0, 0, division, 1, 6, 0, -8, 0);
            GraphUi.Anchor(right.rectTransform, division, 0, 1, 1, 4, 0, -6, 0);
            float needed = Mathf.Max(left.GetPreferredValues(name, Mathf.Max(30, width * division - 14), 10000).y,
                right.GetPreferredValues(value, Mathf.Max(30, width * (1 - division) - 12), 10000).y) + 2;
            if (needed > 17) flow.ResizeLast(row, needed - 17);
        }

        void AddMetrics(EditorFlow flow, SimulationChartShot shot, float width, bool detailed = false)
        {
            if (data.Trial == null)
                Metric(flow, T("Results.FiredTrials"), T("Results.OutOf", shot.Fired, shot.Cohort), width);
            Metric(flow, T("Results.Blunt"), N(shot.Blunt, " HP"), width);
            Metric(flow, T("Results.Impact"), N(shot.Impact, " HP"), width);
            Metric(flow, T("Results.TotalDamage"), N(shot.Damage, " HP"), width);
            Metric(flow, T("Results.Cumulative"), N(shot.Cumulative, " HP"), width);
            string penetration = T("Results.Missing");
            if (shot.PenetrationSamples > 0)
            {
                string outcome = data.Trial == null ? N(shot.Penetration, "%") :
                    T(shot.Penetrations > 0 ? "Results.UnblockedBody" : "Results.NoUnblockedBody");
                penetration = outcome + " · " + T("Results.OutOf", shot.Penetrations, shot.PenetrationSamples);
            }
            Metric(flow, T(data.Trial == null ? "Results.Penetration" : "Results.ObservedPenetration"), penetration, width);
            Metric(flow, T("Results.RootsSelected"), T("Results.OutOf", shot.Selected, shot.Roots), width);
            if (detailed)
            {
                Metric(flow, T("Results.RootMisses"), shot.Misses.ToString(culture), width);
                Metric(flow, T("Results.Fragments"), shot.Fragments.ToString(culture), width);
                Metric(flow, T("Results.Contacts"), shot.Contacts.ToString(culture), width);
            }
            foreach (var armor in data.Armor)
            {
                bool observed = shot.Armor.TryGetValue(armor.Id, out var item);
                string condition = observed ? N(item.Durability) + "/" + N(item.OriginalMax) + " (" + N(item.Percent, "%") + ")" :
                    T("Results.Missing");
                Metric(flow, ArmorName(armor.Path, armor.Template), condition, width);
                if (!detailed || !observed) continue;
                Metric(flow, T("Results.Condition"), N(item.Durability) + " / " + N(item.RepairMax), width);
                Metric(flow, T("Results.OriginalMax"), N(item.OriginalMax), width);
                if (data.Trial == null) Metric(flow, T("Results.ConditionSamples"), item.Samples.ToString(culture), width);
            }
        }

        string ArmorName(string path, string template) => slotPath(path) + " · " + Name(template);

        RectTransform OpenMenu(string heading, float wantedWidth, float wantedHeight, RectTransform anchor = null)
        {
            if (menu != null) { CloseMenu(); return null; }
            ClearTooltip();
            menu = GraphUi.Rect("Simulation result menu blocker", root);
            GraphUi.Anchor(menu, 0, 0, 1, 1);
            GraphUi.Paint(menu, anchor == null ? new Color(0, 0, 0, .37f) : Color.clear, true);
            menu.gameObject.AddComponent<Button>().onClick.AddListener(CloseMenu);
            var frame = GraphUi.Rect(heading, menu);
            GraphUi.Paint(frame, GraphUi.Panel, true);
            float width = Mathf.Min(wantedWidth, root.rect.width - 20);
            float height = Mathf.Min(wantedHeight, root.rect.height - 20);
            float left = root.rect.width - width - 10;
            float top = 10;
            if (anchor != null)
            {
                var corners = new Vector3[4];
                anchor.GetWorldCorners(corners);
                var edge = root.InverseTransformPoint(corners[0]);
                left = Mathf.Clamp(edge.x - root.rect.xMin, 6, root.rect.width - width - 6);
                top = Mathf.Clamp(root.rect.yMax - edge.y + 4, 6, root.rect.height - height - 6);
            }
            GraphUi.Top(frame, left, top, width, height);
            var title = ui.Label(frame, heading, 20);
            GraphUi.Anchor(title.rectTransform, 0, 1, 1, 1, 10, -38, -90, -5);
            var close = ui.Button(frame, text["Graph.Close"], CloseMenu, 14);
            GraphUi.Anchor((RectTransform)close.transform, 1, 1, 1, 1, -82, -34, -6, -6);
            return frame;
        }

        void TrialMenu()
        {
            var frame = OpenMenu(T("Results.Trials"), 425, 440, (RectTransform)trialButton.transform);
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            var rows = new[] { (MagazineResult)null }.Concat(result.Runs);
            foreach (var run in rows)
            {
                string caption = run == null ? T("Results.AllTrials") : T("Results.Trial", run.Index) + " · " + TrialOutcome(run);
                var item = Control(flow.Row(32), 0, 1, caption, () => SetTrial(run));
                item.image.color = ReferenceEquals(run, data.Trial) ? GraphUi.Selected : GraphUi.Field;
            }
            flow.End();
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
                    var sample = GraphUi.Rect("Series sample", tile.transform);
                    GraphUi.Anchor(sample, 0, .5f, 0, .5f, 7, -11, 38, 11);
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
                item.Button.image.color = visible ? GraphUi.Selected : GraphUi.Field;
                item.Label.color = visible ? GraphUi.Ink : GraphUi.Muted;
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
            GraphUi.Anchor((RectTransform)scroll.transform, 0, 0, 1, 1, 8, 7, -8, -top);
            GraphUi.AddVerticalScrollbar(scroll);
            return scroll;
        }

        string TrialOutcome(MagazineResult trial) => trial.DeathShot.HasValue ? T("Results.KillAt", trial.DeathShot) : T("Results.Survived");

        void ShotDetails(int index)
        {
            var shot = data.Shots[index];
            var frame = OpenMenu(T("Results.Shot", shot.Index, Name(shot.Template)), 755, 535);
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            float width = Mathf.Min(755, root.rect.width - 20) - 45;
            AddMetrics(flow, shot, width, detailed: true);
            if (data.Trial is MagazineResult trial && index < trial.Cartridges.Count)
            {
                var observed = trial.Cartridges[index];
                AddWrapped(flow, T("Results.Trial", trial.Index) + " · " + TrialOutcome(trial) + " · " +
                    T("Results.TrialSeed", trial.Seed), width, GraphUi.Accent);
                flow.Text(T("Results.LoadedDamage", observed.LoadedDamage, N(observed.HealthBefore), N(observed.HealthAfter)), 27, 15, GraphUi.Accent);
                foreach (var body in observed.Body)
                    AddWrapped(flow, T("Results.Body", body.Part, N(body.Current, " HP")) + (body.Destroyed ? " · " + T("Results.Destroyed") : ""), width);
                foreach (var projectile in observed.Projectiles)
                    AddWrapped(flow, T("Results.Projectile", projectile.Id, projectile.Root, projectile.Parent,
                        T("Results." + projectile.Disposition), projectile.Fragment ? T("Results.Fragment") : ""), width);
                for (int i = 0; i < observed.Impacts.Count; i++)
                {
                    var hit = observed.Impacts[i];
                    bool continued = observed.Impacts.Skip(i + 1).Any(later => later.Projectile == hit.Projectile);
                    AddWrapped(flow, T("Results.ContactDetail", hit.Projectile, hit.PlateCollider ?? hit.BodyCollider, N(hit.IncomingDamage),
                        N(hit.AppliedHealthLoss), hit.Stopped ? T("Results.Stopped") : continued ? T("Results.Continued") :
                        hit.Forward ? T("Results.Forward") : T("Results.Backward")), width);
                    if (hit.Applied && data.MeasuredArmorContacts)
                        foreach (var part in hit.Armor.Where(piece => piece.ContactOrder > 0).OrderBy(piece => piece.ContactOrder))
                            Metric(flow, ArmorName(part.SlotPath, part.Template),
                                N(part.Before) + " → " + N(part.After), width);
                }
            }
            flow.End();
        }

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
