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
        readonly RectTransform root, chartRow, detailsHost;
        readonly ScrollRect timeline;
        readonly NativeSimulationPlot plot;
        readonly TMP_Text outdated, trialCaption, killMarker;
        readonly Button fullExtent, deathExtent;
        readonly TMP_Text[] hpAxis = new TMP_Text[5];
        readonly List<KeyValuePair<TMP_Text, TMP_Text>> labels = new List<KeyValuePair<TMP_Text, TMP_Text>>();
        readonly ContinuousRows details;
        RectTransform tooltip, menu;
        SimulationChartData data;
        int hover = -1;
        float viewportWidth, viewportHeight;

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
            var scroll = GraphUi.Scroll(root, "Simulation result sections", false, true);
            GraphUi.Anchor((RectTransform)scroll.transform, 0, 0, 1, 1);
            GraphUi.AddVerticalScrollbar(scroll);
            var flow = new EditorFlow(ui, scroll.content);
            flow.Text(T("Results.Summary", result.Runs.Count, result.SuccessfulKills, result.SurvivingTargets, N(result.KillPercent, "%")), 30, 18, GraphUi.Accent);
            flow.Text(T("Results.DeathStats", N(result.MeanDeathShot), N(result.MinimumDeathShot), N(result.MaximumDeathShot)), 28, 16);
            var notice = flow.Row(26);
            outdated = ui.Label(notice, "", 15);
            outdated.color = GraphUi.Muted;
            var controls = flow.Row(36);
            fullExtent = Control(controls, 0, .21f, T("Results.Full"), () => SetExtent(false));
            deathExtent = Control(controls, .21f, .45f, T("Results.UntilDeath"), () => SetExtent(true));
            var trial = Control(controls, .45f, .67f, "", TrialMenu);
            trialCaption = trial.GetComponentInChildren<TMP_Text>();
            var attributes = Control(controls, .67f, 1, T("Results.Attributes"), Attributes);
            var eye = EditorSymbol.Put((RectTransform)attributes.transform, EditorSymbol.Kind.Eye);
            GraphUi.Anchor(eye.rectTransform, 0, 0, 0, 1, 8, 0, 28, 0);
            chartRow = flow.Row(360, GraphUi.Background);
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
            killMarker = ui.Label(canvas, size: 13, alignment: TextAlignmentOptions.Center);
            killMarker.color = NativeSimulationPlot.DeathColor;
            AxisTitle(T("Results.PercentAxis"), false);
            AxisTitle(T("Results.HpAxis"), true);
            for (int i = 0; i <= 4; i++)
            {
                AxisLabel((i * 25).ToString(culture) + "%", i, false);
                hpAxis[i] = AxisLabel("", i, true);
            }
            var detailTabs = flow.Row(36);
            Control(detailTabs, 0, .5f, T("Results.Cartridges"), () => ShowDetailRows());
            Control(detailTabs, .5f, 1, T("Results.Inputs"), Inputs);
            detailsHost = flow.Row(250, GraphUi.Background);
            var detailList = GraphUi.Scroll(detailsHost, "Native result details", false, true);
            GraphUi.Anchor((RectTransform)detailList.transform, 0, 0, 1, 1, 5, 5, -4, -5);
            details = ContinuousRows.Attach(detailList, 32);
            flow.End();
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
            plot.Data = data;
            trialCaption.text = trial == null ? T("Results.AllTrials") : T("Results.Trial", trial.Index);
            ApplyChartPreferences();
            ShowDetailRows();
        }

        void SetExtent(bool untilDeath)
        {
            ClearTransient();
            preferences.UntilDeath = untilDeath;
            ApplyChartPreferences();
            application.QueueGraphSave();
        }

        void ApplyChartPreferences()
        {
            bool truncated = preferences.UntilDeath && data.DeathShot.HasValue;
            fullExtent.image.color = truncated ? GraphUi.Field : GraphUi.Selected;
            deathExtent.image.color = truncated ? GraphUi.Selected : GraphUi.Field;
            deathExtent.GetComponentInChildren<TMP_Text>().text = T(preferences.UntilDeath && !data.DeathShot.HasValue
                ? "Results.NoDeathExtent" : "Results.UntilDeath");
            plot.Extent = data.Extent(preferences.UntilDeath);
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
            float marker = data.DeathShot.HasValue ? (float)(data.DeathShot.Value - .5) * plot.Cell - plot.Offset : -1;
            bool showMarker = preferences.Visible(SimulationChartData.Death) && marker >= 0 && marker <= viewportWidth;
            killMarker.gameObject.SetActive(showMarker);
            if (showMarker)
            {
                marker = Mathf.Clamp(marker, 60, Mathf.Max(60, viewportWidth - 60));
                GraphUi.Anchor(killMarker.rectTransform, 0, 1, 0, 1, marker - 60, -18, marker + 60, 0);
                killMarker.text = T("Results.DeathMarker", N(data.DeathShot));
            }
        }

        internal void Tick()
        {
            if (viewportWidth != timeline.viewport.rect.width || viewportHeight != timeline.viewport.rect.height) LayoutChart();
        }

        internal void SetVisible(bool visible)
        {
            if (!visible) ClearTransient();
            root.gameObject.SetActive(visible);
        }

        internal void SetOutdated(bool value) => outdated.text = value ? text["Editor.Outdated"] : "";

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
            foreach (var line in DescribeShot(data.Shots[index])) AddWrapped(flow, line, width - 36);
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

        void AddWrapped(EditorFlow flow, string value, float width)
        {
            var row = flow.Row(18);
            var label = ui.Label(row, value, 15);
            label.enableWordWrapping = true;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 5, 0, -5, 0);
            float height = label.GetPreferredValues(value, Mathf.Max(width, 60), 10000).y + 3;
            if (height > 18) flow.ResizeLast(row, height - 18);
        }

        IEnumerable<string> DescribeShot(SimulationChartShot shot)
        {
            yield return T("Results.Shot", shot.Index, Name(shot.Template));
            yield return T("Results.Fired", shot.Fired, shot.Cohort);
            yield return T("Results.Stack", N(shot.Blunt, " HP"), N(shot.Impact, " HP"), N(shot.Damage, " HP"));
            yield return T("Results.CumulativeSample", N(shot.Cumulative, " HP"), shot.Cohort);
            yield return data.Trial == null
                ? T("Results.PenetrationSample", N(shot.Penetration, "%"), shot.Penetrations, shot.PenetrationSamples)
                : T("Results.TrialPenetration", T(shot.PenetrationSamples == 0 ? "Results.Missing" :
                    shot.Penetrations > 0 ? "Results.UnblockedBody" : "Results.NoUnblockedBody"));
            if (shot.Fired > 0) yield return T("Results.Projectiles", shot.Selected, shot.Roots, shot.Misses, shot.Fragments, shot.Contacts);
            foreach (var armor in data.Armor)
            {
                yield return Name(armor.Template) + " · " + slotPath(armor.Path) + " [" + armor.Path + "]";
                SimulationArmorSample condition;
                yield return shot.Armor.TryGetValue(armor.Id, out condition) ? Condition(condition) : T("Results.NoArmorSample");
            }
        }

        string Condition(SimulationArmorSample item) => T("Results.Condition", N(item.Percent, "%"), N(item.Durability),
            N(item.RepairMax), N(item.OriginalMax), item.Samples);

        RectTransform OpenMenu(string heading, float wantedWidth, float wantedHeight)
        {
            if (menu != null) { CloseMenu(); return null; }
            ClearTooltip();
            menu = GraphUi.Rect("Simulation result menu blocker", root);
            GraphUi.Anchor(menu, 0, 0, 1, 1);
            GraphUi.Paint(menu, new Color(0, 0, 0, .37f), true);
            menu.gameObject.AddComponent<Button>().onClick.AddListener(CloseMenu);
            var frame = GraphUi.Rect(heading, menu);
            GraphUi.Paint(frame, GraphUi.Panel, true);
            float width = Mathf.Min(wantedWidth, root.rect.width - 20);
            float height = Mathf.Min(wantedHeight, root.rect.height - 20);
            GraphUi.Top(frame, Mathf.Max(10, root.rect.width - width - 10), 10, width, height);
            var title = ui.Label(frame, heading, 20);
            GraphUi.Anchor(title.rectTransform, 0, 1, 1, 1, 10, -38, -90, -5);
            var close = ui.Button(frame, text["Graph.Close"], CloseMenu, 14);
            GraphUi.Anchor((RectTransform)close.transform, 1, 1, 1, 1, -82, -34, -6, -6);
            return frame;
        }

        void TrialMenu()
        {
            var frame = OpenMenu(T("Results.Trials"), 425, 440);
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            var rows = new[] { (MagazineResult)null }.Concat(result.Runs);
            foreach (var run in rows)
            {
                string caption = run == null ? T("Results.AllTrials") : T("Results.Trial", run.Index) + " · " + TrialOutcome(run);
                Control(flow.Row(32), 0, 1, caption, () => SetTrial(run));
            }
            flow.End();
        }

        void Attributes()
        {
            var frame = OpenMenu(T("Results.Attributes"), 500, 485);
            if (frame == null) return;
            var top = GraphUi.Rect("All series controls", frame);
            GraphUi.Anchor(top, 0, 1, 1, 1, 7, -77, -7, -42);
            var scroll = MenuScroll(frame, 82);
            var items = new List<SimulationSeriesChoice>
            {
                new SimulationSeriesChoice(SimulationChartData.Blunt, T("Results.Blunt"), NativeSimulationPlot.BluntColor),
                new SimulationSeriesChoice(SimulationChartData.Impact, T("Results.Impact"), NativeSimulationPlot.ImpactColor),
                new SimulationSeriesChoice(SimulationChartData.Cumulative, T("Results.Cumulative"), NativeSimulationPlot.DeathColor),
                new SimulationSeriesChoice(SimulationChartData.Penetration, T("Results.Penetration"), NativeSimulationPlot.PenetrationColor),
                new SimulationSeriesChoice(SimulationChartData.Death, T("Results.Death"), NativeSimulationPlot.DeathColor),
                new SimulationSeriesChoice(SimulationChartData.Names, T("Results.AmmoLabels"), GraphUi.Ink)
            };
            items.AddRange(data.Armor.Select(part => new SimulationSeriesChoice(part.Id,
                slotPath(part.Path) + " · " + Name(part.Template), NativeSimulationPlot.ArmorColor(part.Id))));
            var content = ContinuousRows.Attach(scroll, 39);
            Action refresh = () => content.Set(items.Select(item => new ContinuousRows.Entry(item.Id, row =>
            {
                var toggle = Control(row, 0, 1, (preferences.Visible(item.Id) ? "✓  " : "–  ") + item.Caption, () =>
                {
                    preferences.Set(item.Id, !preferences.Visible(item.Id));
                    var label = row.GetComponentInChildren<TMP_Text>();
                    label.text = (preferences.Visible(item.Id) ? "✓  " : "–  ") + item.Caption;
                    ApplyChartPreferences();
                    application.QueueGraphSave();
                });
                var caption = toggle.GetComponentInChildren<TMP_Text>();
                caption.enableWordWrapping = true;
                caption.color = item.Ink;
            })));
            Control(top, 0, .5f, text["Graph.ShowAll"], () => SetAll(true, refresh));
            Control(top, .5f, 1, T("Results.HideAll"), () => SetAll(false, refresh));
            refresh();
        }

        void SetAll(bool visible, Action refresh)
        {
            preferences.SetAll(visible);
            refresh();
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

        void ShowDetailRows()
        {
            var rows = new List<ContinuousRows.Entry>();
            if (data.Trial is MagazineResult run)
                rows.Add(TextDetail("trial", T("Results.Trial", run.Index) + " · " + TrialOutcome(run) + " · " + T("Results.TrialSeed", run.Seed)));
            rows.AddRange(data.Shots.Take(data.Trial?.Cartridges.Count ?? data.Shots.Length).Select(shot =>
                new ContinuousRows.Entry(shot.Index.ToString(), row => Control(row, 0, 1,
                    T("Results.Shot", shot.Index, Name(shot.Template)) + "   ·   " + T("Results.Fired", shot.Fired, shot.Cohort) + "   ·   " + N(shot.Damage, " HP"),
                    () => ShotDetails(shot.Index - 1)))));
            details.Set(rows, false);
        }

        ContinuousRows.Entry TextDetail(string id, string value) => new ContinuousRows.Entry(id, row =>
        {
            var caption = ui.Label(row, value, 15);
            caption.enableWordWrapping = true;
            GraphUi.Anchor(caption.rectTransform, 0, 0, 1, 1, 6, 0, -6, 0);
        });

        void ShotDetails(int index)
        {
            var shot = data.Shots[index];
            var frame = OpenMenu(T("Results.Shot", shot.Index, Name(shot.Template)), 755, 535);
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            foreach (var line in DescribeShot(shot).Skip(1)) AddWrapped(flow, line, scroll.GetComponent<RectTransform>().rect.width - 30);
            if (data.Trial is MagazineResult trial && index < trial.Cartridges.Count)
            {
                var observed = trial.Cartridges[index];
                flow.Text(T("Results.LoadedDamage", observed.LoadedDamage, N(observed.HealthBefore), N(observed.HealthAfter)), 27, 15, GraphUi.Accent);
                foreach (var body in observed.Body)
                    AddWrapped(flow, T("Results.Body", body.Part, N(body.Current, " HP")) + (body.Destroyed ? " · " + T("Results.Destroyed") : ""), 650);
                foreach (var projectile in observed.Projectiles)
                    AddWrapped(flow, T("Results.Projectile", projectile.Id, projectile.Root, projectile.Parent,
                        T("Results." + projectile.Disposition), projectile.Fragment ? T("Results.Fragment") : ""), 650);
                for (int i = 0; i < observed.Impacts.Count; i++)
                {
                    var hit = observed.Impacts[i];
                    bool continued = observed.Impacts.Skip(i + 1).Any(later => later.Projectile == hit.Projectile);
                    AddWrapped(flow, T("Results.ContactDetail", hit.Projectile, hit.PlateCollider ?? hit.BodyCollider, N(hit.IncomingDamage),
                        N(hit.AppliedHealthLoss), hit.Stopped ? T("Results.Stopped") : continued ? T("Results.Continued") :
                        hit.Forward ? T("Results.Forward") : T("Results.Backward")), 650);
                }
            }
            flow.End();
        }

        void Inputs()
        {
            var frame = OpenMenu(T("Results.Inputs"), 730, 570);
            if (frame == null) return;
            var scroll = MenuScroll(frame, 42);
            var flow = new EditorFlow(ui, scroll.content);
            var request = result.Request;
            AddWrapped(flow, T("Results.InputSummary", Name(request.MagazineTemplate), request.FiringOrder.Count,
                text["Editor.Zone." + request.HitZone], N(request.PelletHitPercent, "%"), request.Seed), 630);
            if (request.PreciseTarget is PreciseTargetSelection point)
                AddWrapped(flow, T("Results.PrecisePoint", point.FirstBodyShape, N(point.BodyLocalPoint.X), N(point.BodyLocalPoint.Y), N(point.BodyLocalPoint.Z)), 630);
            foreach (var part in EquipmentPaths(request.Equipment, ""))
            {
                AddWrapped(flow, slotPath(part.Key) + " · " + Name(part.Value.Template), 630);
                var armor = data.Armor.FirstOrDefault(series => series.Path == part.Key && series.Template == part.Value.Template);
                if (armor?.Initial != null) AddWrapped(flow, T("Results.Initial", Condition(armor.Initial)), 630);
                if (part.Value.Toggle.HasValue)
                    AddWrapped(flow, T(part.Value.Toggle.Value ? "Results.EquipmentOn" : "Results.EquipmentOff"), 630);
            }
            AddWrapped(flow, result.Adapter + " · " + result.ReferencePose, 630);
            AddWrapped(flow, result.LoadedDataProvenance, 630);
            foreach (var assumption in result.Assumptions) AddWrapped(flow, assumption, 630);
            flow.End();
        }

        static IEnumerable<KeyValuePair<string, EquipmentSpec>> EquipmentPaths(IEnumerable<EquipmentSpec> equipment, string prefix)
        {
            foreach (var item in equipment)
            {
                string path = prefix + item.Slot;
                yield return new KeyValuePair<string, EquipmentSpec>(path, item);
                foreach (var child in EquipmentPaths(item.Children, path + "/")) yield return child;
            }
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
            internal readonly Color Ink;
            internal SimulationSeriesChoice(string id, string caption, Color ink) { Id = id; Caption = caption; Ink = ink; }
        }
    }
}
