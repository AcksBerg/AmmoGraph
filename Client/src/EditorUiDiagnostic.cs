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
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class EditorUiDiagnostic
    {
        const string Carrier = "5c0e51be86f774598e797894";
        const string Rig = "5ab8dced86f774646209ec87";
        const string Helmet = "5aa7e276e5b5b000171d0647";
        const string Shield = "5aa7e373e5b5b000137b76f0";
        const string Mask = "5b432b2f5acfc4771e1c6622";
        const string Front = "656f603f94b480b8a500c0d6";
        const string Back = "656efaf54772930db4031ff5";
        const string Side = "6557458f83942d705f0c4962";
        const string Pso = "58864a4f2459770fcc257101";
        const string Luger = "5a3c16fe86f77452b62de32a";
        const string Ap = "5e023d48186a883be655e551";
        const string Magazine = "5926c3b286f774640d189b6b";
        static readonly string[] Vest = { "ArmorVest" }, Head = { "Headwear" }, Face = { "FaceCover" },
            SideRig = { "TacticalVest" }, FaceShield = { "Headwear", "mod_equipment" };
        readonly Action<object> info, error;
        readonly bool changed, carrierProbe;
        readonly List<float> steadyFrames = new List<float>();
        Dictionary<string,string> initial;
        SimulationRequest saved;
        Task<StorageStatus> write;
        Action afterCapture;
        readonly List<GameObject> virtualSources = new List<GameObject>();
        float next, steadyStart, contextTimeout;
        int stage;
        bool done;
        internal string Workspace { get; }

        EditorUiDiagnostic(Action<object> info, Action<object> error, bool changed, bool carrierProbe)
        {
            this.info = info;
            this.error = error;
            this.changed = changed;
            this.carrierProbe = carrierProbe;
            Workspace = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AmmoGraph.EditorProbe." + Guid.NewGuid().ToString("N"));
        }

        internal static EditorUiDiagnostic Create(Action<object> info, Action<object> error)
        {
            var arguments = Environment.GetCommandLineArgs();
            bool stock = arguments.Contains("-ammograph-phase4");
            bool changed = arguments.Contains("-ammograph-phase4-changed");
            bool carrier = arguments.Contains("-ammograph-phase4-carrier");
            return stock || changed || carrier ? new EditorUiDiagnostic(info, error, changed, carrier) : null;
        }

        internal void Tick(ClientApplication application, CharacterTabs tabs)
        {
            if (done || application.State == null || tabs == null) return;
            if (stage == 40) steadyFrames.Add(Time.unscaledDeltaTime * 1000);
            if (Time.unscaledTime < next) return;
            try
            {
                if (afterCapture != null)
                {
                    var action = afterCapture;
                    afterCapture = null;
                    action();
                    next = Time.unscaledTime + .28f;
                    return;
                }
                var app = application.State;
                if (stage == 0)
                {
                    if (application.Game.Context != ClientGameContext.MainMenu) return;
                    info($"Phase 4 render resolution {Screen.width} × {Screen.height}");
                    initial = Audit();
                    app.Navigate(new NavigationRequest(simulation: EditorDraft.Empty));
                    stage++;
                    return;
                }
                var editor = tabs.View?.Editor;
                if (stage != 22 && stage != 23 && stage != 27 && stage != 28 && stage != 42 &&
                    (editor == null || !editor.Active || editor.Native == null || stage == 1 && !editor.Native.RootsReady))
                {
                    if (contextTimeout == 0) contextTimeout = Time.unscaledTime + 18;
                    if (Time.unscaledTime > contextTimeout) throw new InvalidOperationException("The visible editor did not resolve its native catalog");
                    return;
                }
                contextTimeout = 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                switch (stage)
                {
                    case 1:
                        Check(editor.RootCount >= 4, "effective protective equipment slots loaded");
                        CaptureThen("overview", () => editor.ProbeSlotPicker(Vest));
                        break;
                    case 2:
                        Check(editor.ModalVisible, "armor catalog opened through the slot picker");
                        CaptureThen("armor-catalog", () =>
                        {
                            editor.ProbeScrollCatalog(.55f);
                            CaptureThen("compact-scroll", () =>
                            {
                                editor.CloseModal();
                                Check(editor.SelectEquipment(Vest, Carrier), "carrier selected with loaded defaults");
                            });
                        });
                        break;
                    case 3:
                        Check(editor.Draft.Equipment.Single().Children.Any(part => part.Slot == "Soft_armor_front"),
                            "required integrated armor loaded from game preset or locked slot");
                        Check(editor.EquipmentIssue == null, "default carrier satisfies loaded required slots");
                        Check(!editor.Remove(Path(Vest, "Soft_armor_front")), "locked integrated equipment cannot be removed through the editor");
                        Check(editor.SelectEquipment(Path(Vest, "Front_plate"), Front), "native front plate selection");
                        Check(editor.SelectEquipment(Path(Vest, "Back_plate"), Back), "native back plate selection");
                        editor.Inspect(Vest);
                        break;
                    case 4:
                        Capture("carrier");
                        editor.SetCondition(Path(Vest, "Front_plate"), 17, 26);
                        editor.Inspect(Path(Vest, "Front_plate"));
                        break;
                    case 5:
                        var worn = EditorDraft.At(editor.Draft.Equipment, Path(Vest, "Front_plate"));
                        Check(worn.Durability == 17 && worn.MaxDurability == 26 && worn.OriginalMaxDurability > 26,
                            "current repair-limited and original durability verified separately");
                        Capture("damaged");
                        editor.SetCondition(Path(Vest, "Front_plate"), worn.OriginalMaxDurability.Value, worn.OriginalMaxDurability.Value);
                        Check(EditorDraft.At(editor.Draft.Equipment, Path(Vest, "Front_plate")).Durability == worn.OriginalMaxDurability,
                            "pristine condition restored on the selected virtual part");
                        editor.SetTarget("RibcageUp", ImpactApproach.Front, 50);
                        editor.FocusPanel(2);
                        break;
                    case 6:
                        editor.CheckCoverage();
                        Check(editor.Coverage?.Contacts.Any(contact => contact.Plate != null) == true, "front plate geometry resolved");
                        editor.SetTarget("SpineTop", ImpactApproach.Rear, 50);
                        break;
                    case 7:
                        editor.CheckCoverage();
                        Check(editor.Coverage?.Contacts.Any(contact => contact.Plate != null) == true, "rear plate geometry resolved");
                        bool stacked = editor.SelectEquipment(SideRig, Rig);
                        info("Phase 4 effective carrier and rig stacking " + (stacked ? "accepted" : "rejected"));
                        Check(stacked == changed && (!stacked || EditorDraft.At(editor.Draft.Equipment, Vest)?.Template == Carrier),
                            "effective conflict rule controls whether carrier and rig can coexist");
                        if (!stacked)
                        {
                            Check(EditorDraft.At(editor.Draft.Equipment, Vest)?.Template == Carrier, "rejected combination preserved existing equipment");
                            editor.Remove(Vest);
                            Check(editor.SelectEquipment(SideRig, Rig), "rig works after explicit removal");
                        }
                        editor.FocusPanel(0);
                        editor.Inspect(SideRig);
                        editor.ProbeSlotPicker(Path(SideRig, "Left_side_plate"));
                        break;
                    case 8:
                        CaptureThen("side-plate", () =>
                        {
                            editor.CloseModal();
                            Check(editor.SelectEquipment(Path(SideRig, "Left_side_plate"), Side), "compatible side plate selected");
                            editor.Inspect(SideRig);
                        });
                        break;
                    case 9:
                        Check(editor.EquipmentIssue == null, "optional empty slots and the selected side plate passed");
                        if (changed) Check(editor.Native.Describe(Shield).ArmorClass == 4, "editor read the fixture-modified shield class");
                        Check(editor.SelectEquipment(Head, Helmet), "native helmet selection with integrated children");
                        Check(editor.SelectEquipment(FaceShield, Shield), "native shield selection");
                        if (changed)
                        {
                            var shield = EditorDraft.At(editor.Draft.Equipment, FaceShield);
                            var characteristics = ProtectionCharacteristics.Read(editor.Native, shield);
                            Check(characteristics.Lines.Any(line => string.Equals(line.Name, "Armor Class", StringComparison.OrdinalIgnoreCase) &&
                                line.Value == "4"), "detached native characteristic displays the fixture-modified shield class");
                        }
                        editor.Toggle(FaceShield, true);
                        editor.Inspect(Head);
                        break;
                    case 10:
                        Capture("helmet");
                        editor.SetTarget("Eyes", ImpactApproach.Front, 50);
                        editor.FocusPanel(2);
                        break;
                    case 11:
                        editor.CheckCoverage();
                        Check(editor.Coverage?.Contacts.Any(contact => contact.MatchingSlots.Any(slot => slot.EndsWith("/mod_equipment"))) == true,
                            "lowered shield matched the Eyes contact");
                        editor.Tick();
                        CaptureThen("head-coverage", () =>
                        {
                            editor.OpenZonePicker("Head");
                            CaptureThen("head-zones", () =>
                            {
                                editor.CloseModal();
                                editor.Toggle(FaceShield, false);
                            });
                        });
                        break;
                    case 12:
                        editor.CheckCoverage();
                        Check(editor.Coverage?.Contacts.Any(contact => contact.MatchingSlots.Any(slot => slot.EndsWith("/mod_equipment"))) == false,
                            "raised shield did not match the Eyes contact");
                        editor.SetTarget("Eyes", ImpactApproach.Rear, 50);
                        break;
                    case 13:
                        editor.CheckCoverage();
                        Check(editor.CoverageIssue != null, "unresolved approach reports unsupported geometry");
                        editor.Remove(Head);
                        Check(editor.SelectEquipment(Face, Mask), "armored mask selected");
                        editor.SetTarget("NeckFront", ImpactApproach.Front, 50);
                        Check(editor.Zones.Any(zone => zone.Id.StartsWith("Neck", StringComparison.Ordinal) && zone.BodyPart == "Chest"),
                            "loaded neck collider maps to chest health");
                        editor.FocusPanel(2);
                        editor.OpenZonePicker("Chest");
                        break;
                    case 14:
                        CaptureThen("body-zones", () =>
                        {
                            editor.FocusPanel(1);
                            editor.ProbePattern(Magazine, "Caliber9x19PARA", new NativeMagazinePattern(
                                new[] { null, null, new CartridgeGroup(Ap, 1), null, null }, 1, 1));
                        });
                        break;
                    case 15:
                        Check(editor.MagazineIssue?.Key == "Editor.PresetIncompatible" && editor.Draft.FiringOrder.Count == 0,
                            "physical magazine rejected incompatible ammo without publishing a firing order");
                        CaptureThen("invalid", () => app.Navigate(new NavigationRequest(
                            new MagazineImport(Magazine, editor.Native.Capacity(Magazine), Array.Empty<string>()))));
                        break;
                    case 16:
                        Check(editor.Draft.FiringOrder.Count == 0 && app.Simulation.ValidateDraft() == "Native.InvalidDraft", "empty detached import remains empty and invalid");
                        editor.ProbePattern(Magazine, "Caliber9x19PARA", new NativeMagazinePattern(
                            new[] { new CartridgeGroup(Luger, 1), new CartridgeGroup(Pso, 1), null,
                                new CartridgeGroup(Luger, 2), new CartridgeGroup(Pso, 1) }, 1, 1));
                        break;
                    case 17:
                        Check(editor.Draft.FiringOrder.Count == editor.Native.Capacity(Magazine) &&
                            editor.Draft.FiringOrder[0] == Pso && editor.Draft.FiringOrder.Last() == Luger &&
                            editor.Draft.NativePattern.Cells[2] == null,
                            "native repeating magazine fills capacity and retains an empty cell");
                        CaptureThen("pattern", () => app.Navigate(new NavigationRequest(
                            new MagazineImport(Magazine, editor.Native.Capacity(Magazine), new[] { Pso, Luger, Pso }))));
                        break;
                    case 18:
                        Check(editor.Draft.EditorPattern == null && editor.Draft.FiringOrder.SequenceEqual(new[] { Pso, Luger, Pso }) &&
                            editor.Draft.FiringOrder.Count < editor.Native.Capacity(Magazine) && editor.MagazineIssue == null,
                            "partial detached import retained exact mixed firing order");
                        Capture("magazine");
                        editor.SetTarget("RibcageUp", ImpactApproach.Front, 50);
                        break;
                    case 19:
                        Check(editor.Draft.PelletHitPercent == 50 && editor.EquipmentIssue == null &&
                            app.Simulation.ValidateDraft() == null, "editor request passes equipment, magazine, hit zone and pellet checks");
                        Check(app.Simulation.Start(), "diagnostic started editor-generated request through the application service");
                        break;
                    case 20:
                        if (app.Simulation.Running) return;
                        var result = app.Simulation.MostRecentResult;
                        Check(result?.Status == SimulationStatus.Completed && result.Runs.Count == 10 &&
                            result.Request.FiringOrder.SequenceEqual(new[] { Pso, Luger, Pso }) && result.Runs.All(run =>
                                run.Cartridges.Count > 0 && run.Cartridges[0].Template == Pso), "ten native runs completed with editor-generated configuration");
                        app.KeepResult("phase4-proof", result);
                        editor.FocusPanel(2);
                        editor.SetTarget("RibcageUp", ImpactApproach.Front, 35);
                        break;
                    case 21:
                        Check(app.Simulation.ResultOutdated, "editing preserved the completed snapshot and marked it outdated");
                        CaptureThen("pellets", () =>
                        {
                            ExerciseIsolation(editor);
                            tabs.View.Show(TabGraphMode.Graph);
                        });
                        break;
                    case 22:
                        Check(!editor.Active, "graph navigation hides virtual equipment without clearing the draft");
                        tabs.View.Show(TabGraphMode.Simulator);
                        Check(editor.Draft.FiringOrder.SequenceEqual(new[] { Pso, Luger, Pso }), "simulator navigation retained the draft");
                        tabs.Screen._tabDictionary[EInventoryTab.Gear].HandlePointerClick(false);
                        break;
                    case 23:
                        Check(!editor.Active && !editor.ModalVisible, "native Gear owns the screen after switching from a virtual interaction");
                        ExerciseCrossContext(editor, tabs);
                        tabs.Activate();
                        break;
                    case 24:
                        Check(editor.Active && editor.Draft.PelletHitPercent == 35, "Gear round trip retained the configuration");
                        application.SelectReferenceLocaleForProbe("ge");
                        break;
                    case 25:
                        if (application.Language != "de") return;
                        Capture("german");
                        saved = editor.Draft;
                        write = application.SaveLocal();
                        break;
                    case 26:
                        if (!write.IsCompleted) return;
                        Check(write.Result == StorageStatus.Saved, "editor snapshot saved atomically");
                        GoBack();
                        break;
                    case 27:
                        if (tabs.Attached || application.Game.Context != ClientGameContext.MainMenu) return;
                        Check(Resources.FindObjectsOfTypeAll<EditorThumbnail>().Length == 0, "editor thumbnails destroyed on Character closure");
                        var stored = new WorkspaceStore(Workspace).Load().Workspace;
                        Check(stored?.Draft != null && stored.Draft.FiringOrder.SequenceEqual(saved.FiringOrder) &&
                            stored.Draft.PelletHitPercent == 35 && stored.Results.Single().Result.Request.PelletHitPercent == 50,
                            "persistence restored the detached configuration and unchanged historical result");
                        app.Navigate(new NavigationRequest(simulation: stored.Draft));
                        break;
                    case 28:
                        if (editor == null || !editor.Active || editor.Zones.Count == 0) return;
                        Check(editor.Draft.PelletHitPercent == 35 && editor.Draft.Equipment.Count == saved.Equipment.Count,
                            "editor reconstructed with the same detached values");
                        steadyStart = Time.unscaledTime;
                        stage = 40;
                        return;
                    case 40:
                        if (Time.unscaledTime - steadyStart < 2) return;
                        info(FormattableString.Invariant($"Phase 4 steady-state {steadyFrames.Count} frames p95 {steadyFrames.OrderBy(value => value).ElementAt((int)((steadyFrames.Count - 1) * .95f)):F1} ms"));
                        GoBack();
                        stage = 42;
                        return;
                    case 42:
                        if (tabs.Attached || application.Game.Context != ClientGameContext.MainMenu) return;
                        Check(UnityEngine.SceneManagement.SceneManager.sceneCount > 0 && !SceneNames().Any(name => name.StartsWith("AmmoGraph ", StringComparison.Ordinal)),
                            "all owned coverage and trajectory scenes released");
                        var after = Audit();
                        Check(initial.All(pair => after.TryGetValue(pair.Key, out string value) && value == pair.Value),
                            "live audit unchanged for " + string.Join(", ", initial.Keys));
                        info("Phase 4 editor diagnostic passed" + (changed ? " · changed loaded data" : ""));
                        done = true;
                        break;
                }
                if (stage == 3 || stage == 7 || stage == 9 || stage == 16 || stage == 21)
                    info(FormattableString.Invariant($"Phase 4 scripted interaction step {stage}: {clock.Elapsed.TotalMilliseconds:F1} ms"));
                stage++;
                next = Time.unscaledTime + .28f;
            }
            catch (Exception problem)
            {
                done = true;
                error("Phase 4 editor diagnostic failed at stage " + stage + " " + problem);
            }
        }

        void ExerciseIsolation(SimulatorEditorView editor)
        {
            editor.Inspect(SideRig);
            editor.Tick();
            ProbeThumbnail(editor, editor.OwnedRoot, "equipment");
            editor.Inspect(Path(SideRig, "Left_side_plate"));
            editor.Tick();
            var root = editor.OwnedRoot;
            ProbeThumbnail(editor, root, "plate");
            editor.FocusPanel(1);
            editor.Tick();
            ProbeThumbnail(editor, root, "magazine");
            editor.OpenCartridgePickerForProbe();
            ProbeThumbnail(editor, root, "ammunition");
            editor.CloseModal();
            editor.FocusPanel(2);
        }

        void ProbeThumbnail(SimulatorEditorView editor, Transform root, string source)
        {
            var photo = root.GetComponentsInChildren<EditorThumbnail>(false).Last();
            var components = root.GetComponentsInChildren<MonoBehaviour>(false);
            var inventoryHandlers = components.Where(component => component is IBeginDragHandler || component is IDropHandler)
                .Where(component => !(component is ScrollRect) && !(component is Scrollbar) && !(component is TMPro.TMP_InputField)).ToArray();
            Check(components.All(component => !(component is ItemView) && !(component is GridView) && !(component is SlotView)) &&
                inventoryHandlers.Length == 0 && !photo.GetComponent<Image>().raycastTarget, "passive thumbnail and Unity-only input handlers for " + source +
                (inventoryHandlers.Length == 0 ? "" : " · " + string.Join(", ", inventoryHandlers.Select(item => item.GetType().FullName))));
            info("Phase 4 visible native sprites for " + source + " " + root.GetComponentsInChildren<EditorThumbnail>(false).Count(item => item.HasSprite));
            var events = EventSystem.current;
            if (events == null) throw new InvalidOperationException("Native event system unavailable");
            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left, pointerDrag = photo.gameObject };
            ExecuteEvents.ExecuteHierarchy(photo.gameObject, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.ExecuteHierarchy(photo.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.ExecuteHierarchy(photo.gameObject, pointer, ExecuteEvents.endDragHandler);
            pointer.button = PointerEventData.InputButton.Right;
            var contextAction = ExecuteEvents.ExecuteHierarchy(photo.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            bool reducedContext = contextAction != null && contextAction.GetComponent<ProtectionCardInput>() != null;
            if (reducedContext)
            {
                var menu = GameObject.Find("Virtual equipment actions");
                Check(menu != null && menu.GetComponentsInChildren<UnityEngine.UI.Button>(false).All(button =>
                    button.name == "Inspect" || button.name == "Remove"), "only detached actions are present for " + source);
                editor.CloseModal();
            }
            Check((contextAction == null || reducedContext) && ItemUiContext.Instance.CurrentItemContext == null &&
                !ExecuteEvents.CanHandleEvent<ISubmitHandler>(photo.gameObject),
                "virtual thumbnail drag, context and submit have no native item dispatch for " + source);
            if (source == "equipment")
            {
                var native = ItemUiContext.Instance;
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var hover = typeof(ItemUiContext).GetProperty("CurrentItemContext", flags);
                var drag = typeof(ItemUiContext).GetField("_dragItemContext", flags);
                var command = typeof(ItemUiContext).GetMethod("TranslateCommand", flags);
                ExecuteEvents.ExecuteHierarchy(photo.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                Check(hover != null && drag != null && command != null && hover.GetValue(native) == null && drag.GetValue(native) == null,
                    "native inventory hover and drag contexts remain empty over virtual equipment");
                var discard = command.Invoke(native, new object[] { EFT.InputSystem.ECommand.ThrowItem });
                command.Invoke(native, new object[] { EFT.InputSystem.ECommand.SelectFastSlot4 });
                Check(discard?.ToString() == "Block" && hover.GetValue(native) == null && drag.GetValue(native) == null,
                    "native discard and fast-slot input did not acquire a virtual item");
            }
            var token = new GameObject("Detached " + source + " pointer", typeof(RectTransform));
            token.transform.SetParent(root, false);
            virtualSources.Add(token);
        }

        void ExerciseCrossContext(SimulatorEditorView editor, CharacterTabs tabs)
        {
            try
            {
                var panel = tabs.Screen;
                var gear = panel.GetComponentsInChildren<SlotView>(false).FirstOrDefault();
                var stash = panel.GetComponentsInChildren<GridView>(false).FirstOrDefault();
                var realItems = panel.GetComponentsInChildren<ItemView>(false);
                Check(gear != null && stash != null && realItems.Length != 0, "native Gear and stash drop destinations identified");
                var magazineViews = realItems.Count(view => view.Item is Magazine);
                var carrierViews = realItems.Count(view => view.Item is CompoundItem carrier &&
                    carrier.Slots.Any(slot => slot.ArmorPlateColliderMask != 0 || slot.Filters?.Any(filter => filter?.Plate != null) == true));
                info($"Phase 4 real drop targets {realItems.Length} item views, {magazineViews} magazines, {carrierViews} items with plate slots");
                if (carrierProbe)
                    Check(magazineViews > 0 && carrierViews > 0, "disposable real magazine and carrier were both present among the inspected drop destinations");
                var destinations = new[] { gear.gameObject, stash.gameObject }.Concat(realItems.Select(item => item.gameObject)).ToArray();
                foreach (var source in virtualSources)
                {
                    var pointer = new PointerEventData(EventSystem.current) { pointerDrag = source };
                    Check(destinations.All(target => ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.dropHandler) == null),
                        "Gear, stash and visible real item drop destinations rejected " + source.name);
                }
                var reversed = new PointerEventData(EventSystem.current) { pointerDrag = realItems[0].gameObject };
                Check(ExecuteEvents.ExecuteHierarchy(editor.OwnedRoot.gameObject, reversed, ExecuteEvents.dropHandler) == null &&
                    editor.OwnedRoot.GetComponentsInChildren<MonoBehaviour>(true).All(item => !(item is IDropHandler)),
                    "real item had no virtual receiving handler");
            }
            finally
            {
                foreach (var source in virtualSources) UnityEngine.Object.Destroy(source);
                virtualSources.Clear();
            }
        }

        static string[] Path(string[] path, string segment) => path.Concat(new[] { segment }).ToArray();
        static void Capture(string name) => ScreenCapture.CaptureScreenshot("phase4-" + name + ".png");

        void CaptureThen(string name, Action action)
        {
            Capture(name);
            afterCapture = action;
        }
        static IEnumerable<string> SceneNames() => Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
            .Select(index => UnityEngine.SceneManagement.SceneManager.GetSceneAt(index).name);
        static void GoBack() => Resources.FindObjectsOfTypeAll<MenuTaskBar>()
            .First(bar => bar.isActiveAndEnabled).TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);

        internal static Dictionary<string,string> Audit()
        {
            var context = ItemUiContext.Instance;
            var profile = context?.Session?.Profile ?? throw new InvalidOperationException("No disposable menu profile");
            var items = profile.Inventory.GetPlayerItems().OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
            var native = new EftBindings();
            var health = native.MenuHealth.GetValue(context) as IHealthController;
            return new Dictionary<string,string>
            {
                ["inventory"] = Hash(items.Select(item => item.Id + "|" + item.StringTemplateId + "|" + ClientJson.Write(Singleton<ItemFactory>.Instance.GetDiff(item)))),
                ["addresses"] = Hash(items.Select(item => item.Id + "|" + item.CurrentAddress + "|" + item.CurrentAddress?.Container.ParentItem?.Id)),
                ["stacks"] = Hash(items.Select(item => item.Id + "|" + item.StackObjectsCount)),
                ["condition"] = Hash(items.Select(item => item.Id + "|" +
                    (item.GetItemComponent<RepairableComponent>() is RepairableComponent repair
                        ? repair.Durability + "|" + repair.MaxDurability + "|" + repair.TemplateDurability : ""))),
                ["health"] = Hash(new[] { ClientJson.Write(profile.Health), (health != null).ToString() }.Concat(health == null ? Array.Empty<string>() :
                    NativeBallisticsAdapter.Parts.Select(part => ClientJson.Write(health.GetBodyPartHealth(part, false)) + health.IsBodyPartDestroyed(part)))),
                ["skills"] = Hash(profile.Skills.Skills.Select(skill => skill.Id + "|" + skill.Current))
            };
        }

        static string Hash(IEnumerable<string> values)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", values))));
        }

        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            info("Phase 4 verified " + label);
        }
    }
}
#endif
