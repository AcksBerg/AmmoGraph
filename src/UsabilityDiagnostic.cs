#if AMMOGRAPH_DIAGNOSTICS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class UsabilityDiagnostic
    {
        const string Pso = "58864a4f2459770fcc257101";
        const string Luger = "5a3c16fe86f77452b62de32a";
        const string Carrier = "5c0e51be86f774598e797894";
        const string Rig = "5ab8dced86f774646209ec87";
        const string Plate = "656f603f94b480b8a500c0d6";
        const string MP5 = "5926c3b286f774640d189b6b";
        const string ResearchPreset = "Asymmetric fixture";
        static readonly string[] Torso = { "ArmorVest" }, RigPath = { "TacticalVest" }, Front = { "ArmorVest", "Front_plate" };
        readonly Action<object> info, error;
        readonly string workspace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AmmoGraph.Usability." + Guid.NewGuid());
        int step;
        float next, until;
        TMP_InputField search;
        RectTransform settings;
        ReferenceState requested, automatic;
        SimulationRequest untouched;
        SimulationResult result;
        Dictionary<string, string> before;
        float scrollOffset;
        bool realInput;
        string readiness;
        Action afterCapture;
        readonly bool inputOnly = Environment.GetCommandLineArgs().Contains("-ammograph-phase411-input-only");
        readonly bool shortRun = Environment.GetCommandLineArgs().Contains("-ammograph-phase411-short");
        internal string Workspace => workspace;

        UsabilityDiagnostic(Action<object> info, Action<object> error)
        { this.info = info; this.error = error; }

        internal static UsabilityDiagnostic Create(Action<object> info, Action<object> error) =>
            Environment.GetCommandLineArgs().Any(arg => arg == "-ammograph-phase411" || arg == "-ammograph-phase411-short" || arg == "-ammograph-phase411-input-only") ? new UsabilityDiagnostic(info, error) : null;

        internal void Tick(ClientApplication application, CharacterTabs tabs)
        {
            if (step < 0 || Time.unscaledTime < next || tabs == null || application.State == null) return;
            try
            {
                if (afterCapture != null)
                {
                    var action = afterCapture;
                    afterCapture = null;
                    action();
                    next = Time.unscaledTime + .42f;
                    return;
                }
                var app = application.State;
                var view = tabs.View;
                var editor = view?.Editor;
                switch (step)
                {
                    case 0:
                        var status = application.Game.Context + " / " + application.Reference.Status + " " + application.Reference.Diagnostic;
                        if (readiness != status)
                        {
                            readiness = status;
                            info("Phase 4.1 test context " + status);
                        }
                        if (application.Game.Context != ClientGameContext.MainMenu || application.Reference.Status != ReferenceStatus.Ready) return;
                        before = Audit();
                        app.Navigate(new NavigationRequest(Pso));
                        break;
                    case 1:
                        if (view == null || !view.HasCatalog || !view.Active || view.PlotCount == 0) return;
                        var point = view.ProbePoint(Pso);
                        info(FormattableString.Invariant($"Phase 4.1 input hover {point.x:F0} {point.y:F0}"));
                        until = Time.unscaledTime + 4;
                        break;
                    case 2:
                        if (!view.ProbeTooltip.gameObject.activeSelf && Time.unscaledTime < until) return;
                        if (!view.ProbeTooltip.gameObject.activeSelf)
                        {
                            var plot = view.ProbeRoot.GetComponentInChildren<NativeScatterPlot>();
                            plot.OnPointerMove(Pointer(view.ProbePoint(Pso)));
                        }
                        Check(view.ProbeTooltip.gameObject.activeSelf && view.Selected == Pso, "rendered marker hover and persistent selection");
                        Capture("graph-tooltip");
                        break;
                    case 3:
                        view.OpenSettings(GraphSettings.Columns);
                        settings = view.ProbeSettings;
                        search = settings.GetComponentInChildren<TMP_InputField>();
                        var input = ScreenPoint(search.GetComponent<RectTransform>());
                        info(FormattableString.Invariant($"Phase 4.1 input type {input.x:F0} {input.y:F0}"));
                        until = Time.unscaledTime + 5;
                        break;
                    case 4:
                        if (search.text != "speed" && Time.unscaledTime < until) return;
                        realInput = search.text == "speed" && search.isFocused;
                        if (!realInput)
                        {
                            var hits = new List<RaycastResult>();
                            EventSystem.current.RaycastAll(Pointer(Input.mousePosition), hits);
                            info("Phase 4.1 input diagnostic mouse " + Input.mousePosition + ", app focus " + UnityEngine.Application.isFocused +
                                ", selected " + EventSystem.current.currentSelectedGameObject?.name + ", text " + search.text +
                                ", ray " + string.Join(", ", hits.Take(3).Select(hit => hit.gameObject.name)));
                            if (inputOnly) throw new InvalidOperationException("The operating-system keyboard check did not reach the field");
                            search.text = "speed";
                        }
                        info("Phase 4.1 OS keyboard and focus " + realInput);
                        if (inputOnly) Capture("input-focus");
                        requested = application.Reference;
                        Check(application.RefreshReference(), "forced reference refresh started");
                        break;
                    case 5:
                        if (application.Reference == requested) return;
                        Check(ReferenceEquals(requested.Catalog, application.Reference.Catalog) && view.ProbeSettings == settings &&
                            search.text == "speed", "HTTP revalidation retains selected category, input and window");
                        if (realInput) Check(search.isFocused, "keyboard focus survives the 304");
                        if (inputOnly) { info("Phase 4.1 usability passed"); step = -1; return; }
                        Click(FindButton(settings, "Excluded ammunition"));
                        break;
                    case 6:
                        var scrolling = settings.GetComponentInChildren<ScrollRect>();
                        scrolling.verticalNormalizedPosition = .16f;
                        scrollOffset = scrolling.content.anchoredPosition.y;
                        Capture("exclusions");
                        break;
                    case 7:
                        var list = settings.GetComponentInChildren<ScrollRect>();
                        var entry = list.GetComponentsInChildren<Button>(false).Last();
                        int excludedBefore = app.Graph.ExcludedTemplates.Length + app.Graph.IncludedDefaultTemplates.Length;
                        Click(entry);
                        Check(excludedBefore != app.Graph.ExcludedTemplates.Length + app.Graph.IncludedDefaultTemplates.Length &&
                            list.content.anchoredPosition.y > scrollOffset * .65f, "exclusion toggle preserves the nearby scroll anchor");
                        Click(FindButton(settings, "Personal caliber names"));
                        Capture("personal-names");
                        break;
                    case 8:
                        var different = JObject.Parse(ClientJson.Write(application.Reference.Catalog.Data));
                        different["Revision"] = new string('a', 64);
                        var changed = new ReferenceCatalog(different.ToObject<ReferenceDataset>(ClientJson.Create()));
                        var kept = application.Reference;
                        Reference(application, new ReferenceState(ReferenceStatus.Ready, application.Language, changed));
                        view.Tick();
                        Check(view.ProbeSettings == settings, "changed catalog rebinds the existing settings");
                        Reference(application, new ReferenceState(ReferenceStatus.TransportFailure, application.Language));
                        view.Tick();
                        Check(view.ProbeSettings == settings && !view.HasCatalog, "failed reference disables the unavailable catalog and keeps settings open");
                        Reference(application, kept);
                        view.Tick();
                        Check(view.ProbeSettings == settings && view.HasCatalog, "reference recovery retains the settings window");
                        view.CloseModal();
                        app.Graph.ExcludedTemplates = Array.Empty<string>();
                        app.Graph.IncludedDefaultTemplates = Array.Empty<string>();
                        app.Navigate(new NavigationRequest(simulation: EditorDraft.Empty));
                        break;
                    case 9:
                        if (editor == null || !editor.Active || editor.Native == null) return;
                        Check(editor.SelectEquipment(Torso, Carrier), "detached carrier selected");
                        editor.Inspect(Torso);
                        break;
                    case 10:
                        var inspect = Area(editor, "Native Inspect");
                        ProbePassiveItem(inspect, "Inspect");
                        var locked = editor.Native.Attachments(Carrier).Where(slot => slot.Locked).ToArray();
                        Check(locked.Length > 0 && locked.All(slot => inspect.GetComponentsInChildren<RectTransform>(false)
                            .Single(row => row.name == "Attachment slot " + slot.Id).GetComponentsInChildren<Button>(false)
                            .All(button => button.name == "Inspect")), "locked integrated slots expose inspection without an edit or removal action");
                        Capture("native-inspect");
                        afterCapture = () => Click(inspect.GetComponentsInChildren<RectTransform>(false)
                            .Single(row => row.name == "Attachment slot Front_plate").GetComponentsInChildren<Button>(false).First());
                        break;
                    case 11:
                        Capture("plate-picker");
                        afterCapture = () =>
                        {
                            Click(FindButton(Area(editor, "Simulator selector"), "Close"));
                            Check(Area(editor, "Native Inspect").activeInHierarchy, "canceling the component picker keeps Inspect open");
                            Click(Area(editor, "Native Inspect").GetComponentsInChildren<RectTransform>(false)
                                .Single(row => row.name == "Attachment slot Front_plate").GetComponentsInChildren<Button>(false).First());
                        };
                        break;
                    case 12:
                        var plateName = editor.Native.Describe(Plate).Name;
                        Click(FindButton(Area(editor, "Simulator selector"), plateName, false));
                        Check(EditorDraft.At(editor.Draft.Equipment, Front)?.Template == Plate &&
                            Area(editor, "Native Inspect").activeInHierarchy, "selecting a native slot candidate refreshes Inspect");
                        afterCapture = () =>
                        {
                            Capture("inspect-return");
                            afterCapture = () =>
                            {
                                var branch = Area(editor, "Native Inspect").GetComponentsInChildren<RectTransform>(false)
                                    .Single(row => row.name == "Attachment slot Front_plate");
                                Click(FindButton(branch, "Inspect"));
                                Check(editor.SelectedPath.SequenceEqual(Front), "nested component inspection uses the full slot path");
                                var pristine = EditorDraft.At(editor.Draft.Equipment, Front);
                                editor.SetCondition(Front, 17, 26);
                                var worn = EditorDraft.At(editor.Draft.Equipment, Front);
                                Check(worn.Durability == 17 && worn.MaxDurability == 26 && worn.OriginalMaxDurability == pristine.OriginalMaxDurability,
                                    "nested condition preserves the original durability limit");
                                Click(FindButton(Area(editor, "Native Inspect"), "Close"));
                            };
                        };
                        break;
                    case 13:
                        untouched = editor.Draft;
                        Check(!editor.SelectEquipment(RigPath, Rig), "native torso conflict requires confirmation");
                        Capture("conflict");
                        afterCapture = () =>
                        {
                            Click(FindButton(Area(editor, "AmmoGraph confirmation"), "Cancel"));
                            Check(ReferenceEquals(untouched, editor.Draft), "conflict cancellation preserves the snapshot");
                            editor.SelectEquipment(RigPath, Rig);
                            Click(FindButton(Area(editor, "AmmoGraph confirmation"), "Confirm"));
                            Check(EditorDraft.At(editor.Draft.Equipment, RigPath) != null &&
                                EditorDraft.At(editor.Draft.Equipment, Torso) == null, "confirmed conflict applies validated removals atomically");
                            editor.Remove(RigPath);
                            editor.SelectEquipment(Torso, Carrier);
                            editor.SelectEquipment(Front, Plate);
                            editor.SetCondition(Front, 17, 26);
                            app.Navigate(new NavigationRequest(new MagazineImport(MP5, 30, new[] { Pso, Luger, Pso })));
                        };
                        break;
                    case 14:
                        editor.Section(1);
                        editor.OpenMagazinePopup();
                        break;
                    case 15:
                        var magazine = Area(editor, "Native Magazine Presets");
                        ProbePassiveItem(magazine, "Magazine");
                        Capture("partial-firing-order");
                        untouched = editor.Draft;
                        afterCapture = () =>
                        {
                            Click(FindButton(magazine, "Edit repeating pattern"));
                            Check(editor.Draft.FiringOrder.SequenceEqual(untouched.FiringOrder), "entering pattern mode retains exact partial order");
                        };
                        break;
                    case 16:
                        var presetWindow = Area(editor, "Native Magazine Presets");
                        Capture("native-magazine");
                        afterCapture = () => Click(FindButton(presetWindow, "Game presets"));
                        break;
                    case 17:
                        var source = ItemUiContext.Instance.Session.MagBuildsStorage.Presets.Single(value => value.Name == ResearchPreset);
                        var virtualMag = (Magazine)editor.Native.Create(MP5);
                        var oracle = source.GetMagTemplate(virtualMag).SelectMany(part => Enumerable.Repeat(part.TemplateId.ToString(), part.Count)).Reverse().ToArray();
                        Click(FindButton(Area(editor, "Simulator selector"), ResearchPreset));
                        Click(FindButton(Area(editor, "AmmoGraph confirmation"), "Confirm"));
                        Check(editor.Draft.FiringOrder.SequenceEqual(oracle) && editor.Draft.EditorPattern == null &&
                            virtualMag.Cartridges.Count == 0, "populated session import matches every native firing position");
                        var snapshots = application.ReadGameMagazinePresets();
                        var second = ItemUiContext.Instance.Session.MagBuildsStorage.Presets.Single(value => value.Name == "Two bottom fixture");
                        var reverse = second.GetMagTemplate(virtualMag).SelectMany(part => Enumerable.Repeat(part.TemplateId.ToString(), part.Count)).Reverse().ToArray();
                        Check(snapshots.Single(preset => preset.Name == second.Name).Import(editor.Native, MP5).FiringOrder.SequenceEqual(reverse),
                            "alternate Top and Bottom arrangement matches all native firing positions");
                        bool guard = false;
                        try { snapshots.Single(preset => preset.Name == "Empty loop fixture").Import(editor.Native, MP5); }
                        catch (EquipmentPlacementException) { guard = true; }
                        Check(guard, "empty native loop rejected before any expansion");
                        app.Navigate(new NavigationRequest(new MagazineImport(MP5, 30, untouched.FiringOrder)));
                        break;
                    case 18:
                        app.Graph.ExcludedMagazines = new[] { MP5 };
                        Check(!editor.Native.AvailableMagazines(new GraphCatalog(application.Reference.Catalog), app.Graph).Any(mag => mag.Id == MP5) &&
                            editor.Draft.MagazineTemplate == MP5, "magazine blacklist filters selection and preserves configured magazine");
                        view.OpenSettings(GraphSettings.MagazineExclusions);
                        Capture("magazine-blacklist");
                        break;
                    case 19:
                        view.CloseModal();
                        app.Graph.ExcludedMagazines = Array.Empty<string>();
                        editor.Section(2);
                        break;
                    case 20:
                        var body = editor.OwnedRoot.GetComponentInChildren<HitZoneProjection>();
                        body.OnPointerClick(Pointer(body.ProbePoint("RibcageUp")));
                        Check(editor.Draft.HitZone == "RibcageUp", "clicking the projected torso selects its native region");
                        break;
                    case 21:
                        var target = editor.OwnedRoot;
                        var disable = target.GetComponentsInChildren<Button>(false).Single(button => button.name == "100%");
                        Check(!disable.interactable, "single-projectile magazine disables pellet controls");
                        Capture("full-body-pellets");
                        afterCapture = () => Click(FindButton(target.gameObject, "Head detail"));
                        break;
                    case 22:
                        var head = editor.OwnedRoot.GetComponentInChildren<HitZoneProjection>();
                        head.OnPointerClick(Pointer(head.ProbePoint("Eyes")));
                        Check(editor.Draft.HitZone == "Eyes", "clicking the projected head selects Eyes");
                        break;
                    case 23:
                        Capture("head-detail");
                        afterCapture = () =>
                        {
                            editor.SetTarget("RibcageUp", ImpactApproach.Front, 50);
                            Check(app.Simulation.Start(), "start ten-run native simulation from editor draft");
                        };
                        break;
                    case 24:
                        if (app.Simulation.Running) return;
                        result = app.Simulation.MostRecentResult;
                        Check(result?.Status == SimulationStatus.Completed && result.Runs.Count == 10 &&
                            result.Request.FiringOrder.SequenceEqual(new[] { Pso, Luger, Pso }), "ten native runs keep exact partial order");
                        editor.SetTarget("RibcageUp", ImpactApproach.Front, 75);
                        Check(result.Request.PelletHitPercent == 50 && app.Simulation.ResultOutdated, "draft edit preserves historical snapshot");
                        view.Show(TabGraphMode.Graph);
                        view.OpenSettings(1);
                        settings = view.ProbeSettings;
                        automatic = application.Reference;
                        info("Phase 4.1 waiting for scheduled reference refresh");
                        break;
                    case 25:
                        if (!shortRun)
                        {
                            if (ReferenceEquals(application.Reference, automatic)) return;
                            Check(view.ProbeSettings == settings && ReferenceEquals(automatic.Catalog, application.Reference.Catalog),
                                "complete scheduled refresh interval reused reference data and retained settings");
                        }
                        view.CloseModal();
                        application.SelectReferenceLocaleForProbe("de");
                        break;
                    case 26:
                        if (application.Reference.RequestedLanguage != "de" || !view.HasCatalog) return;
                        view.OpenSettings(GraphSettings.MagazineExclusions);
                        Capture("german-settings");
                        break;
                    case 27:
                        view.CloseModal();
                        Resources.FindObjectsOfTypeAll<MenuTaskBar>().First(bar => bar.isActiveAndEnabled)
                            .TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);
                        break;
                    case 28:
                        if (application.Game.Context != ClientGameContext.MainMenu || tabs.Attached) return;
                        Check(Audit().All(pair => before.TryGetValue(pair.Key, out var value) && value == pair.Value),
                            "live inventory, native presets, health, skills and native contexts matched");
                        Check(!Resources.FindObjectsOfTypeAll<PassiveEftVisuals>().Any(), "all passive native windows released");
                        info("Phase 4.1 usability passed");
                        step = -1;
                        return;
                }
                step++;
                next = Time.unscaledTime + .42f;
            }
            catch (Exception problem)
            {
                error("Phase 4.1 usability failed step " + step + " " + problem);
                step = -1;
            }
        }

        static Dictionary<string, string> Audit()
        {
            var fields = EditorUiDiagnostic.Audit();
            var ui = ItemUiContext.Instance;
            fields["presets"] = ClientJson.Write(ui.Session.MagBuildsStorage.Presets.ToArray());
            foreach (var name in new[] { "_registeredViews", "_windows", "_currentItemContext", "_dragItemContext" })
            {
                var field = typeof(ItemUiContext).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var value = field.GetValue(ui);
                fields[name] = value is IEnumerable collection ? string.Join(",", collection.Cast<object>().Select(item =>
                    System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item)).OrderBy(id => id)) : value?.ToString();
            }
            return fields;
        }

        static void Reference(ClientApplication app, ReferenceState state) => typeof(ClientApplication).GetProperty(nameof(ClientApplication.Reference))
            .GetSetMethod(true).Invoke(app, new object[] { state });

        static GameObject Area(SimulatorEditorView editor, string name) =>
            editor.OwnedRoot.GetComponentsInChildren<RectTransform>(false).Last(value => value.name == name).gameObject;

        static Button FindButton(Component root, string caption, bool exact = true) => FindButton(root.gameObject, caption, exact);
        static Button FindButton(GameObject root, string caption, bool exact = true) => root.GetComponentsInChildren<Button>(false)
            .Last(button => exact ? button.name == caption : button.name.StartsWith(caption, StringComparison.Ordinal));

        static Vector2 ScreenPoint(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
        }

        static PointerEventData Pointer(Vector2 position) => new PointerEventData(EventSystem.current)
        { position = position, button = PointerEventData.InputButton.Left };

        void ProbePassiveItem(GameObject popup, string name)
        {
            var thumbnail = popup.GetComponentInChildren<EditorThumbnail>();
            var pointer = Pointer(ScreenPoint((RectTransform)thumbnail.transform));
            pointer.pointerDrag = thumbnail.gameObject;
            ExecuteEvents.ExecuteHierarchy(thumbnail.gameObject, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.ExecuteHierarchy(thumbnail.gameObject, pointer, ExecuteEvents.endDragHandler);
            pointer.button = PointerEventData.InputButton.Right;
            var context = ExecuteEvents.ExecuteHierarchy(thumbnail.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Check(context == null && !ExecuteEvents.CanHandleEvent<ISubmitHandler>(thumbnail.gameObject) &&
                popup.GetComponentsInChildren<MonoBehaviour>(false).All(component => !(component is ItemView) &&
                    !(component is SlotView) && !(component is GridView) && !(component is IDropHandler)),
                name + " thumbnail has no native context-menu, submit or receiving item handler");
        }
        static void Click(Button button)
        {
            if (!button.interactable || !ExecuteEvents.Execute(button.gameObject, Pointer(ScreenPoint((RectTransform)button.transform)),
                ExecuteEvents.pointerClickHandler)) throw new InvalidOperationException("Button did not accept click " + button.name);
        }

        static void Capture(string name) => ScreenCapture.CaptureScreenshot("phase411-" + name + ".png");
        void Check(bool success, string text)
        {
            if (!success) throw new InvalidOperationException(text);
            info("Phase 4.1 verified " + text);
        }
    }
}
#endif
