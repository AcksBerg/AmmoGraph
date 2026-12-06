#if AMMOGRAPH_DIAGNOSTICS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using EFT;
using EFT.UI;
using EFT.UI.Screens;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class CharacterUiDiagnostic
    {
        const string ProbeAmmo = "58864a4f2459770fcc257101";
        static CharacterUiDiagnostic current;
        readonly Action<object> info, error;
        readonly bool missing;
        readonly int order;
        readonly int width, height;
        bool resolutionRequested;
        readonly List<CharacterTabs.TabLease> fixtures = new List<CharacterTabs.TabLease>();
        RectTransform fixturePanel;
        bool fixtureSelected, started, done, failed;
        int stage, rounds;
        float nextStep;
        string original, previousViewReference;
        string[] initial;
        ReferenceState referenceBeforeRefresh;
        string searchAtReopen;
        readonly List<float> frames = new List<float>();
        internal string Workspace { get; }

        CharacterUiDiagnostic(Action<object> info, Action<object> error, bool missing, int order)
        {
            this.info = info;
            this.error = error;
            this.missing = missing;
            this.order = order;
            var display = Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith("-ammograph-display=", StringComparison.Ordinal));
            var dimensions = display?.Substring("-ammograph-display=".Length).Split('x');
            if (dimensions?.Length == 2)
            {
                int.TryParse(dimensions[0], out width);
                int.TryParse(dimensions[1], out height);
            }
            Workspace = Path.Combine(Path.GetTempPath(), "AmmoGraph.CharacterProbe." + Guid.NewGuid().ToString("N"));
        }

        internal static CharacterUiDiagnostic Create(Action<object> info, Action<object> error)
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Any(arg => arg.StartsWith("-ammograph-phase3", StringComparison.Ordinal))) return null;
            current = new CharacterUiDiagnostic(info, error, args.Contains("-ammograph-phase3-missing"),
                args.Contains("-ammograph-phase3-order-before") ? -1 : args.Contains("-ammograph-phase3-order-after") ? 1 : 0);
            return current;
        }

        internal static void BeforeRegistration(CharacterTabs tabs)
        { if (current?.order == -1) current.AddFixtures(tabs); }
        internal static void AfterRegistration(CharacterTabs tabs)
        { if (current?.order == 1) current.AddFixtures(tabs); }

        void AddFixtures(CharacterTabs tabs)
        {
            for (int i = 0; i < 7; i++)
            {
                string name = "Fixture tab " + (i + 1);
                var fixture = tabs.Register((EInventoryTab)(0x41474610 + i), name, () =>
                {
                    if (fixturePanel != null) UnityEngine.Object.Destroy(fixturePanel.gameObject);
                    fixturePanel = GraphUi.Rect("Fixture owned content", tabs.Screen.transform);
                    GraphUi.Anchor(fixturePanel, .2f, .25f, .8f, .75f);
                    GraphUi.Paint(fixturePanel, GraphUi.Panel);
                    new GraphUi(null).Label(fixturePanel, name, 32, TMPro.TextAlignmentOptions.Center);
                    fixtureSelected = true;
                }, () =>
                {
                    if (fixturePanel != null) UnityEngine.Object.Destroy(fixturePanel.gameObject);
                    return Task.FromResult(true);
                });
                fixtures.Add(fixture);
            }
        }

        internal static void Detach(CharacterTabs tabs)
        {
            if (current == null) return;
            foreach (var fixture in current.fixtures) fixture.Dispose();
            current.fixtures.Clear();
            if (current.fixturePanel != null) UnityEngine.Object.Destroy(current.fixturePanel.gameObject);
        }

        internal void Tick(ClientApplication application, CharacterTabs tabs)
        {
            if (done || failed || application.State == null || tabs == null) return;
            try
            {
                var app = application.State;
                if (Time.unscaledTime < nextStep) return;
                if (!started)
                {
                    if (application.Game.Context != ClientGameContext.MainMenu) return;
                    if (!resolutionRequested && width >= 800 && height >= 600 && (Screen.width != width || Screen.height != height))
                    {
                        resolutionRequested = true;
                        Screen.SetResolution(width, height, FullScreenMode.Windowed);
                        nextStep = Time.unscaledTime + 1;
                        return;
                    }
                    info($"Phase 3 render resolution {Screen.width} × {Screen.height}");
                    original = Fingerprint();
                    started = true;
                    app.Navigate(new NavigationRequest(ProbeAmmo));
                    return;
                }
                frames.Add(Time.unscaledDeltaTime * 1000);
                if (Time.unscaledTime < nextStep) return;
                if (stage == 0)
                {
                    if (tabs.View == null || !tabs.View.Active) return;
                    Capture("character-tab");
                    stage++;
                    return;
                }
                if (missing)
                {
                    if (application.Reference.Status != ReferenceStatus.InterfaceMissing) return;
                    Capture("reference-unavailable");
                    if (rounds++ > 0) Finish(tabs);
                    return;
                }

                var view = tabs.View;
                if (stage != 14 && stage != 15 && stage < 18 && (view == null || !view.HasCatalog)) return;
                switch (stage)
                {
                    case 1:
                        Check(tabs.Attached && view.Active && view.Selected == ProbeAmmo && view.RowCount > 0 && view.PlotCount > 0, "native Character navigation and selected row/point/details");
                        initial = tabs.Screen._tabDictionary.Keys.Where(key => key.IsDefinedInventoryTab()).Select(key => key.ToString()).ToArray();
                        Check(initial.Contains("Gear") && initial.Contains("Health") && initial.Contains("Skills") && initial.Contains("Notes"), "stock tabs preserved");
                        var visible = tabs.Screen._tabDictionary.Values.Where(tab => tab.gameObject.activeSelf).ToArray();
                        var terminalEdges = visible.Select(tab => tab.GetComponentsInChildren<Image>(true)
                            .Any(image => image.sprite != null && image.sprite.name.EndsWith(" (AmmoGraph straight edge)", StringComparison.Ordinal))).ToArray();
                        Check(terminalEdges.Last() && terminalEdges.Count(straight => straight) == 1 &&
                            visible.Last() == (order == 1 ? fixtures.Last().Tab : tabs.AmmoTab), "only the effective last native tab has a straight edge");
                        var icons = tabs.AmmoTab.GetComponentsInChildren<Image>(true).Where(image => image.name == "Icon").ToArray();
                        Check(icons.Length > 0 && icons.All(image => image.sprite != null && image.sprite.name == "AmmoGraph cartridge"),
                            "native Icon slots display the cartridge artwork");
                        info("Phase 4.1 straight edge on " + visible.Last().name + "; fixture position " + order);
                        MarkerMeshes();
                        Capture("english-graph");
                        info(FormattableString.Invariant($"Phase 3 stock rows {view.RowCount}, points {view.PlotCount}, recycled rows {view.PooledRows}, bind {view.LastRebindMilliseconds:F1} ms"));
                        break;
                    case 2:
                        view.TogglePin();
                        var candidate = view.VisibleIds.FirstOrDefault(id => id != ProbeAmmo);
                        Check(candidate != null, "comparison candidate exists");
                        view.Select(candidate);
                        view.Sort("Damage");
                        Capture("comparison");
                        break;
                    case 3:
                        view.ResizeTable(190);
                        Capture("expanded-table");
                        break;
                    case 4:
                        view.QueryCalibers("9x18");
                        Capture("caliber-filter");
                        break;
                    case 5:
                        view.QueryCalibers("");
                        view.BulkCalibers(true);
                        view.SetAxis(false, "Damage");
                        view.ZoomForProbe();
                        view.OpenSettings(1);
                        Capture("graph-settings");
                        break;
                    case 6:
                        view.OpenSettings(GraphSettings.Columns);
                        bool wasVisible = app.Graph.Columns.Contains("InitialSpeed");
                        view.ClickColumnForProbe("InitialSpeed");
                        Check(app.Graph.Columns.Contains("InitialSpeed") != wasVisible, "native column settings update the table");
                        Capture("columns-settings");
                        break;
                    case 7:
                        view.CloseModal();
                        view.SetAxis(true, "Damage");
                        view.OpenOverlapForProbe();
                        Check(view.ModalVisible, "overlapping points open a selectable list");
                        Capture("overlapping-points");
                        break;
                    case 8:
                        view.CloseModal();
                        view.SetAxis(true, "Damage");
                        view.SetAxis(false, "PenetrationPower");
                        view.QueryAmmo("9x18");
                        break;
                    case 9:
                        Check(view.RowCount > 0 && view.HasCatalog, "localized search returns matches");
                        view.QueryAmmo("");
                        view.Navigate(ProbeAmmo);
                        if (fixtures.Count > 0)
                        {
                            Check(tabs.HasOverflow, "registered tabs overflow within the loaded Character bar");
                            fixtures.Last().Tab.HandlePointerClick(false);
                        }
                        else tabs.Screen._tabDictionary[EInventoryTab.Gear].HandlePointerClick(false);
                        break;
                    case 10:
                        Check(!view.Active && (order == 0 || fixtureSelected), "native tab and fixture selection hide the addon panel");
                        if (fixtures.Count > 0) Capture("tab-overflow");
                        tabs.Screen._tabDictionary[EInventoryTab.Health].HandlePointerClick(false);
                        break;
                    case 11:
                        tabs.Screen._tabDictionary[EInventoryTab.Skills].HandlePointerClick(false);
                        break;
                    case 12:
                        tabs.Screen._tabDictionary[EInventoryTab.Notes].HandlePointerClick(false);
                        break;
                    case 13:
                        tabs.Activate();
                        Check(view.Selected == ProbeAmmo, "selection retained across Character tabs");
                        app.Graph.Search = searchAtReopen = "PSO";
                        application.QueueGraphSave();
                        GoBack();
                        break;
                    case 14:
                        if (application.Game.Context != ClientGameContext.MainMenu) return;
                        Check(!tabs.Attached, "Character resources released on close");
                        app.Navigate(new NavigationRequest());
                        break;
                    case 15:
                        if (view == null || !view.Active) return;
                        Check(app.Graph.Search == searchAtReopen && app.Graph.SelectedVariant == ProbeAmmo, "state retained after rebuilding the Character view");
                        previousViewReference = application.Reference.Catalog?.Data.Revision;
                        application.SelectReferenceLocaleForProbe("ge");
                        break;
                    case 16:
                        if (view.CurrentLanguage != "de" || previousViewReference == view.CurrentRevision) return;
                        Capture("german-graph");
                        break;
                    case 17:
                        view.QueryAmmo("");
                        view.BulkCalibers(true);
                        view.BindForProbe(Enlarge(application.Reference.Catalog));
                        Check(view.RowCount > 1500 && view.PooledRows < 70, "large reference projection renders with a bounded row pool");
                        info(FormattableString.Invariant($"Phase 3 large rows {view.RowCount}, points {view.PlotCount}, recycled rows {view.PooledRows}, bind {view.LastRebindMilliseconds:F1} ms"));
                        Capture("large-catalog");
                        break;
                    case 18:
                        if (view == null) return;
                        var scrollWatch = System.Diagnostics.Stopwatch.StartNew();
                        view.ScrollForProbe();
                        info(FormattableString.Invariant($"Phase 3 large plot update {view.LastPlotMilliseconds:F1} ms; ten scroll updates {scrollWatch.Elapsed.TotalMilliseconds:F1} ms; {view.OwnedTransforms} view transforms"));
                        Check(view.PooledRows < 70 && view.VerticalPosition < 0.05f, "large table scroll retains its bounded row pool");
                        referenceBeforeRefresh = application.Reference;
                        view.ClearReferenceForProbe();
                        Check(application.RefreshReference(), "explicit reference refresh started");
                        break;
                    case 19:
                        if (view == null || !view.HasCatalog || application.Reference.Status != ReferenceStatus.Ready ||
                            ReferenceEquals(referenceBeforeRefresh, application.Reference)) return;
                        Check(app.Graph.SelectedVariant == ProbeAmmo && ReferenceEquals(referenceBeforeRefresh.Catalog, application.Reference.Catalog),
                            "conditional reference refresh reuses the dataset and retains selection");
                        GoBack();
                        break;
                    case 20:
                        if (application.Game.Context != ClientGameContext.MainMenu || tabs.Attached) return;
                        Check(Resources.FindObjectsOfTypeAll<NativeScatterPlot>().Length == 0, "owned plot objects released after Character closure");
                        var manager = EftScreenManager.Instance;
                        Check(manager.TryGetScreen(EEftScreenType.MainMenu, out var menu) && menu is MenuScreen, "native main menu available before matchmaking");
                        typeof(MenuScreen).GetMethod("Click", CharacterTabs.Instance).Invoke(menu, new object[] { EMenuType.Play });
                        break;
                    case 21:
                        if (application.Game.Context != ClientGameContext.Matchmaking) return;
                        Check(!application.Game.UiAvailable && !tabs.Attached, "no AmmoGraph panel in native raid-side selection");
                        Finish(tabs);
                        break;
                }
                stage++;
                nextStep = Time.unscaledTime + 0.32f;
            }
            catch (Exception problem)
            {
                failed = true;
                error("Phase 3 UI diagnostic failed at stage " + stage + " " + problem);
            }
        }

        static ReferenceCatalog Enlarge(ReferenceCatalog source)
        {
            var json = JObject.Parse(ClientJson.Write(source.Data));
            var ammo = (JArray)json["Ammunition"];
            var original = ammo.Where(token => (string)token["Variant"] == "cartridge").ToArray();
            for (int repeat = 1; repeat <= 15; repeat++)
            {
                foreach (var entry in original)
                {
                    var copy = (JObject)entry.DeepClone();
                    string id = (ammo.Count + 0x300000).ToString("x24", CultureInfo.InvariantCulture);
                    copy["VariantId"] = copy["TemplateId"] = id;
                    copy["Name"] = (string)copy["Name"] + " · " + repeat;
                    ammo.Add(copy);
                }
            }
            return new ReferenceCatalog(json.ToObject<ReferenceDataset>(ClientJson.Create()));
        }

        void Finish(CharacterTabs tabs)
        {
            Check(original == Fingerprint(), "live inventory, durability, ammunition, health and skills matched");
            if (!missing)
                Check(Directory.Exists(Workspace) && new WorkspaceStore(Workspace).Load().Workspace.Graph.SelectedVariant == ProbeAmmo,
                    "detached graph preferences restored from disk");
            info(FormattableString.Invariant($"Phase 3 UI diagnostic passed. Order {order}; {frames.Count} frames; p95 {frames.OrderBy(f => f).ElementAt((int)((frames.Count - 1) * .95f)):F1} ms; attached {tabs.Attached}"));
            done = true;
        }

        static void Capture(string name) => ScreenCapture.CaptureScreenshot("phase3-" + name + ".png");
        static void GoBack() => Resources.FindObjectsOfTypeAll<MenuTaskBar>()
            .First(bar => bar.isActiveAndEnabled).TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);

        static void MarkerMeshes()
        {
            var renderer = typeof(NativeScatterPlot);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var marker = renderer.GetMethod("Marker", flags);
            var ring = renderer.GetMethod("Ring", flags);
            var counts = new[] { 10, 5, 5, 4, 4, 8, 6, 7, 4 };
            var vertex = default(UIVertex);
            var white = (Color32)Color.white;
            bool matches = true;
            using (var mesh = new VertexHelper())
            {
                for (int i = 0; i < 72; i++)
                {
                    mesh.Clear();
                    var color = NativeScatterPlot.CaliberColor(i);
                    ring.Invoke(null, new object[] { mesh, Vector2.zero, 10.1f, 2.2f, white });
                    marker.Invoke(null, new object[] { mesh, Vector2.zero, 6.5f, i % counts.Length, color });
                    mesh.PopulateUIVertex(ref vertex, 0);
                    matches &= vertex.color.Equals(white) && mesh.currentVertCount == 32 + counts[i % counts.Length];
                    mesh.PopulateUIVertex(ref vertex, 32);
                    matches &= vertex.color.Equals(color) && !color.Equals(white);
                }
            }
            Check(matches && Enumerable.Range(0, 9).Select(NativeScatterPlot.CaliberSymbol).Distinct().Count() == 9 &&
                Enumerable.Range(0, 9).All(i => NativeScatterPlot.CaliberSymbol(i) != "◕"),
                "nine marker meshes and all eight fills remain distinct from the white selection ring");
        }

        static string Fingerprint()
        {
            var profile = ItemUiContext.Instance?.Session?.Profile;
            if (profile == null) return null;
            var builder = new StringBuilder(ClientJson.Write(profile.Health));
            if (typeof(ItemUiContext).GetField("_healthController", CharacterTabs.Instance)?.GetValue(ItemUiContext.Instance) is EFT.HealthSystem.IHealthController health)
            {
                builder.Append(health.IsAlive);
                foreach (var part in NativeBallisticsAdapter.Parts)
                    builder.Append(ClientJson.Write(health.GetBodyPartHealth(part, false))).Append(health.IsBodyPartDestroyed(part));
            }
            foreach (var item in profile.Inventory.GetPlayerItems().OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                var repair = item.GetItemComponent<EFT.InventoryLogic.RepairableComponent>();
                builder.Append(item.Id).Append(item.StringTemplateId).Append(item.CurrentAddress).Append(item.StackObjectsCount)
                    .Append(repair?.Durability).Append(repair?.MaxDurability);
            }
            foreach (var skill in profile.Skills.Skills) builder.Append(skill.Id).Append(skill.Current);
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        static void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            current.info("Phase 3 verified " + label);
        }
    }

    internal static class CharacterProbeEnums
    {
        internal static bool IsDefinedInventoryTab(this EInventoryTab key) => Enum.IsDefined(typeof(EInventoryTab), key);
    }
}
#endif
