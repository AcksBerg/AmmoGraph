using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using EFT.UI.Screens;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

[BepInPlugin("com.acksberg.ammograph.client.tests.package", "AmmoGraph packaged Character probe", "0.1.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class PackagedCharacterProbe : BaseUnityPlugin
{
    const string Guid = "com.acksberg.ammograph.client";
    const string CharacterView = "AmmoGraph Character view";
    const string ProbeVariant = "58864a4f2459770fcc257101";
    const string EditorPanel = "Simulator editor";
    const string Magazine = "5926c3b286f774640d189b6b";
    const string Helmet = "5aa7e276e5b5b000171d0647";
    const string Shield = "5aa7e373e5b5b000137b76f0";
    static readonly string[] Order = { ProbeVariant, "5a3c16fe86f77452b62de32a", ProbeVariant };
    BaseUnityPlugin addon;
    InventoryScreen character;
    Tab selectedAmmoTab;
    string[] stockTabs;
    string previous;
    int stage;
    bool resolutionSet;
    bool editor, restart, passiveWindows, stability, protection44, diskFixture, invalidDiskFixture, steadySamples;
    bool gearChecked;
    int reconstructions;
    Task editorSave;
    float next, protectionDeadline;

    void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        restart = args.Contains("-ammograph-phase4-package-restart");
        protection44 = args.Contains("-ammograph-phase44-package");
        diskFixture = args.Contains("-ammograph-phase44-disk-fixture");
        invalidDiskFixture = args.Contains("-ammograph-phase44-invalid-disk-fixture");
        steadySamples = args.Contains("-ammograph-phase44-steady");
        stability = protection44 || args.Contains("-ammograph-phase43-package");
        passiveWindows = stability || args.Contains("-ammograph-phase411-package") || args.Contains("-ammograph-phase42-package");
        editor = passiveWindows || restart || args.Contains("-ammograph-phase4-package");
        Logger.LogInfo("Packaged Character probe initialized");
    }

    void Update()
    {
        if (stage < 0 || Time.unscaledTime < next)
            return;
        try { Advance(); }
        catch (Exception error)
        {
            Logger.LogError((editor ? "Phase 4 editor" : "Phase 3 UI") + " diagnostic failed " + error);
            stage = -1;
        }
    }

    void Advance()
    {
        if (addon == null && Chainloader.PluginInfos.TryGetValue(Guid, out var plugin))
            addon = plugin.Instance;
        if (addon == null) return;

        // Leave assembly loading to BepInEx and exercise only the packaged plugin's public application API.
        object app = Read(addon, "Application"), state = Read(app, "State"), game = Read(app, "Game");
        string context = Read(game, "Context")?.ToString();
        string reference = Read(Read(app, "Reference"), "Status")?.ToString();
        string currentStatus = context + " / " + reference;
        if (currentStatus != previous)
        {
            previous = currentStatus;
            Logger.LogInfo("Packaged Character probe state " + currentStatus);
        }
        if (state == null)
            return;
        if (stage == 0)
        {
            if (context != "MainMenu" || reference != "Ready")
                return;
            if (!resolutionSet)
            {
                resolutionSet = true;
                var display = Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith("-ammograph-display=", StringComparison.Ordinal));
                var dimensions = display?.Substring("-ammograph-display=".Length).Split('x');
                if (dimensions?.Length == 2 && int.TryParse(dimensions[0], out int width) && int.TryParse(dimensions[1], out int height)
                    && width >= 800 && height >= 600 && (Screen.width != width || Screen.height != height))
                {
                    Screen.SetResolution(width, height, FullScreenMode.Windowed);
                    next = Time.unscaledTime + 1;
                    return;
                }
            }
            Logger.LogInfo($"Phase {(editor ? 4 : 3)} packaged render resolution {Screen.width} × {Screen.height}");
            if (Environment.GetCommandLineArgs().Contains("-ammograph-phase3-package-restart"))
            {
                var graph = Read(state, "Graph");
                if ((string)Read(graph, "SelectedVariant") != ProbeVariant ||
                    !(Read(graph, "Calibers") is string[] calibers) || !calibers.SequenceEqual(new[] { "Caliber9x19PARA" }))
                    throw new InvalidOperationException("The graph workspace was not loaded after the game restarted");
                Logger.LogInfo("Phase 3 packaged workspace loaded before navigation after restart");
            }
            if (stability && !gearChecked)
            {
                ToggleInventory();
                stage = 30;
                return;
            }
            var requestType = addon.GetType().Assembly.GetType("AmmoGraph.Client.NavigationRequest", true);
            object request;
            if (editor)
            {
                if (restart)
                {
                    CheckEditorDraft(state);
                    Logger.LogInfo("Phase 4 packaged editor draft restored before navigation after restart");
                }
                else PrepareEquipmentAndTarget(app, state, requestType);
                var importType = addon.GetType().Assembly.GetType("AmmoGraph.Client.MagazineImport", true);
                var import = Activator.CreateInstance(importType, new object[] { Magazine, 30, Order });
                request = Activator.CreateInstance(requestType, new[] { import });
            }
            else request = Activator.CreateInstance(requestType, new object[] { ProbeVariant, null });
            state.GetType().GetMethod("Navigate").Invoke(state, new[] { request });
            stage++;
            return;
        }
        if (stage == 1)
        {
            if (context != "Character" || (string)Read(game, "CharacterTab") != "AmmoGraph" ||
                !EftScreenManager.Instance.TryGetScreen(EEftScreenType.Inventory, out var current) ||
                !(current is InventoryScreen inventory) || GameObject.Find(CharacterView) == null)
                return;
            character = inventory;
            stockTabs = character._tabDictionary.Keys.Where(key => Enum.IsDefined(typeof(EInventoryTab), key))
                .Select(key => key.ToString()).ToArray();
            if (stockTabs.Length != character._tabDictionary.Count - 1)
                throw new InvalidOperationException("The native tab collection was incomplete");
            if (editor)
            {
                if (GameObject.Find(EditorPanel) == null) return;
                CheckEditorDraft(state);
                editorSave = (Task)app.GetType().GetMethod("SaveLocal").Invoke(app, Array.Empty<object>());
                ScreenCapture.CaptureScreenshot(restart ? "phase4-packaged-restart.png" : "phase4-packaged.png");
                if (passiveWindows)
                {
                    stage = 15;
                    next = Time.unscaledTime + .45f;
                    protectionDeadline = Time.unscaledTime + 10;
                    return;
                }
            }
            else
            {
                if ((string)Read(Read(state, "Graph"), "SelectedVariant") != ProbeVariant)
                    throw new InvalidOperationException("The selected graph was incomplete");
                ScreenCapture.CaptureScreenshot("phase3-packaged.png");
            }
            next = Time.unscaledTime + 0.6f;
            stage++;
            return;
        }
        if (stage == 15)
        {
            var card = GameObject.Find(EditorPanel).GetComponentsInChildren<Transform>(false).SingleOrDefault(item => item.name == "Item Headwear");
            if (card == null)
            {
                if (Time.unscaledTime >= protectionDeadline)
                    throw new InvalidOperationException("The Protection catalog did not present the packaged Gear card");
                return;
            }
            if (protection44 && reconstructions == 0)
            {
                CheckReferenceCards(true);
                if (!diskFixture) ScreenCapture.CaptureScreenshot("phase44-empty-rig.png");
            }
            DoubleClick(card);
            next = Time.unscaledTime + .45f;
            stage = 16;
            return;
        }
        if (stage == 16)
        {
            var inspect = GameObject.Find("Native Inspect");
            if (inspect == null) throw new InvalidOperationException("Packaged Inspect did not open");
            RequirePassive(inspect);
            ScreenCapture.CaptureScreenshot("phase411-packaged-inspect.png");
            next = Time.unscaledTime + .45f;
            stage = stability ? 20 : 17;
            return;
        }
        if (stage == 17)
        {
            Click(GameObject.Find("Native Inspect"), "Close");
            Click(GameObject.Find(EditorPanel), "Magazine");
            next = Time.unscaledTime + .45f;
            stage = 18;
            return;
        }
        if (stage == 18)
        {
            var magazine = GameObject.Find("Native Magazine Presets");
            if (magazine == null) throw new InvalidOperationException("Packaged magazine preset editor did not open");
            RequirePassive(magazine);
            ScreenCapture.CaptureScreenshot("phase411-packaged-magazine.png");
            Logger.LogInfo("Phase 4.1 packaged passive native windows verified");
            next = Time.unscaledTime + .45f;
            stage = 2;
            return;
        }
        if (stability && stage >= 20)
        {
            switch (stage)
            {
                case 20:
                    var parent = GameObject.Find("Native Inspect");
                    DoubleClick(parent.GetComponentsInChildren<Transform>().Single(item => item.name == "Item mod_equipment"));
                    var windows = VisibleInspect();
                    if (windows.Length != 2) throw new InvalidOperationException("Expected simultaneous parent and child Inspect");
                    foreach (var window in windows) RequirePassive(window.gameObject);
                    LogResources("nested Inspect");
                    selectedAmmoTab = character._tabDictionary.Single(pair => !Enum.IsDefined(typeof(EInventoryTab), pair.Key)).Value;
                    if (selectedAmmoTab.GetComponentsInChildren<MonoBehaviour>(true).Any(component =>
                        component != null && component.GetType().Namespace == "EFT.UI.DragAndDrop"))
                        throw new InvalidOperationException("The tab shell contained a native inventory view");
                    character._tabDictionary[EInventoryTab.Gear].HandlePointerClick(false);
                    stage = 21;
                    break;
                case 21:
                    if ((string)Read(game, "CharacterTab") != "Gear") return;
                    RequireGear();
                    LogResources("Gear after nested Inspect");
                    selectedAmmoTab.HandlePointerClick(false);
                    stage = 22;
                    break;
                case 22:
                    if ((string)Read(game, "CharacterTab") != "AmmoGraph") return;
                    if (VisibleInspect().Length != 0) throw new InvalidOperationException("Inspect reopened unexpectedly");
                    Click(GameObject.Find(EditorPanel), "Available FaceCover");
                    var picker = GameObject.Find("Simulator selector");
                    if (picker == null) throw new InvalidOperationException("Virtual Face Cover picker was unavailable");
                    RequirePassive(picker);
                    LogResources("equipment picker");
                    character._tabDictionary[EInventoryTab.Gear].HandlePointerClick(false);
                    stage = 23;
                    break;
                case 23:
                    if ((string)Read(game, "CharacterTab") != "Gear") return;
                    RequireGear();
                    ToggleInventory();
                    stage = 24;
                    break;
                case 24:
                    if (context != "MainMenu") return;
                    if (Resources.FindObjectsOfTypeAll<Transform>().Any(item => item.name == CharacterView))
                        throw new InvalidOperationException("Owned Character view survived native screen closure");
                    LogResources("main menu after reconstruction " + (reconstructions + 1));
                    if (++reconstructions < 3)
                    {
                        stage = 0;
                        break;
                    }
                    if (protection44)
                    {
                        PrepareReferenceGear(app, state);
                        stage = 40;
                        protectionDeadline = Time.unscaledTime + 12;
                        break;
                    }
                    app.GetType().GetMethod("QueueGraphSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
                    Logger.LogInfo("Phase 4.3 exact package passed nested Inspect, picker and three Character closures; ready for normal menu Exit");
                    stage = -1;
                    break;
                case 40:
                    if (GameObject.Find(EditorPanel) == null || GameObject.Find("Item Headwear") == null)
                    {
                        if (Time.unscaledTime >= protectionDeadline) throw new InvalidOperationException("Reference gear was not presented");
                        return;
                    }
                    CheckReferenceCards(false);
                    ScreenCapture.CaptureScreenshot("phase44-protection.png");
                    stage = 41;
                    break;
                case 41:
                    DoubleClick(GameObject.Find("Item Headwear").transform);
                    stage = 42;
                    break;
                case 42:
                    var helmet = GameObject.Find("Native Inspect");
                    if (helmet == null || !helmet.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("TC-2002")))
                        throw new InvalidOperationException("Expected the configured TC-2002");
                    RequirePassive(helmet);
                    var labels = helmet.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
                    var language = Read(app, "Language")?.ToString();
                    bool german = language == "de" || language == "ge";
                    if (!labels.Contains(german ? "SCHEITEL" : "TOP") || !labels.Contains(german ? "NACKEN" : "NAPE"))
                        throw new InvalidOperationException("TC-2002 slot localization differs from the native keys");
                    if (!helmet.GetComponentsInChildren<Transform>().Any(item => item.name == "Integrated slot"))
                        throw new InvalidOperationException("TC-2002 has no displayed lock");
                    ScreenCapture.CaptureScreenshot("phase44-helmet.png");
                    stage = 43;
                    break;
                case 43:
                    Click(GameObject.Find("Native Inspect"), "Close");
                    DoubleClick(GameObject.Find("Item TacticalVest").transform);
                    stage = 44;
                    break;
                case 44:
                    var carrier = GameObject.Find("Native Inspect");
                    if (carrier == null || !carrier.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("RBAV-AF")))
                        throw new InvalidOperationException("Expected the configured ECLiPSE");
                    RequirePassive(carrier);
                    var expand = carrier.GetComponentsInChildren<Button>().Where(button => button.name.StartsWith("Expand ", StringComparison.Ordinal)).ToArray();
                    if (expand.Length < 2) throw new InvalidOperationException("Armor Areas and Armor Class must preserve their disclosure actions");
                    expand[0].onClick.Invoke();
                    stage = 45;
                    break;
                case 45:
                    carrier = GameObject.Find("Native Inspect");
                    var scroll = carrier.GetComponentInChildren<ScrollRect>();
                    if (scroll.verticalScrollbarVisibility != ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport)
                        throw new InvalidOperationException("Inspect did not use an overflow-only scrollbar gutter");
                    ScreenCapture.CaptureScreenshot("phase44-carrier.png");
                    stage = 46;
                    break;
                case 46:
                    carrier = GameObject.Find("Native Inspect");
                    Click(carrier, "Available Front_plate");
                    var platePicker = GameObject.Find("Simulator selector");
                    if (platePicker == null) throw new InvalidOperationException("The Front Plate chevron did not open its picker");
                    RequirePassive(platePicker);
                    Logger.LogInfo("Phase 4.4 inspected reference gear, localizations, locked slots, overflow gutter and front plate picker");
                    stage = 47;
                    break;
                case 47:
                    platePicker = GameObject.Find("Simulator selector");
                    if ((bool)Read(state, "ProtectionTilePicker")) Click(platePicker, "Protection picker layout");
                    platePicker.GetComponentInChildren<TMP_InputField>().text = "656fa99800d62bcd2e024088";
                    stage = 48;
                    break;
                case 48:
                    platePicker = GameObject.Find("Simulator selector");
                    var candidate = platePicker.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name.Contains("Termite"));
                    if (candidate == null) throw new InvalidOperationException("Expected a compatible Cult Termite plate");
                    bool acquired = candidate.GetComponentsInChildren<Image>().Any(image => image.name == "Choice image" && image.sprite != null);
                    if (diskFixture && !acquired)
                        throw new InvalidOperationException("The read-only stock cache fixture did not produce a visible thumbnail");
                    if (invalidDiskFixture && acquired)
                        throw new InvalidOperationException("The malformed stock cache fixture unexpectedly produced a thumbnail");
                    var texts = candidate.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
                    if (!texts.Any(label => label.Contains("(class 6)") || label.Contains("(Klasse 6)")) ||
                        !texts.Any(label => label == "(Dur. 65)" || label == "(Haltb. 65)"))
                        throw new InvalidOperationException("The Cult Termite list row did not display loaded class and pristine condition");
                    if (!diskFixture) ScreenCapture.CaptureScreenshot("phase44-plate-picker.png");
                    stage = 51;
                    break;
                case 51:
                    Click(GameObject.Find("Simulator selector"), "Protection picker layout");
                    stage = 52;
                    break;
                case 52:
                    platePicker = GameObject.Find("Simulator selector");
                    var badge = platePicker.GetComponentsInChildren<Image>().FirstOrDefault(image => image.name == "Native armor class badge");
                    if (badge == null || badge.sprite == null || !platePicker.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "65"))
                        throw new InvalidOperationException("The tile did not display the borrowed class badge and pristine condition");
                    if (!diskFixture) ScreenCapture.CaptureScreenshot("phase44-plate-tiles.png");
                    Logger.LogInfo("Phase 4.4 list and tile plate picker controls exercised" + (diskFixture ? " with the synthetic disk-cache thumbnail" : ""));
                    stage = 49;
                    break;
                case 49:
                    platePicker = GameObject.Find("Simulator selector");
                    if (diskFixture || invalidDiskFixture) CloseWithPendingIcon(platePicker);
                    else Click(platePicker, "Close");
                    Click(GameObject.Find("Native Inspect"), "Close");
                    ToggleInventory();
                    stage = 50;
                    break;
                case 50:
                    if (context != "MainMenu") return;
                    if (Resources.FindObjectsOfTypeAll<Transform>().Any(item => item.name == CharacterView))
                        throw new InvalidOperationException("Owned Character view survived the final menu transition");
                    LogResources("main menu after 0.4.4 reference gear");
                    app.GetType().GetMethod("QueueGraphSave", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
                    Logger.LogInfo("Phase 4.4 exact package reference gear passed; ready for normal menu Exit");
                    stage = -1;
                    break;
                case 30:
                    if (context != "Character" || (string)Read(game, "CharacterTab") != "Gear") return;
                    RequireGear();
                    LogResources("initial native Gear");
                    gearChecked = true;
                    ToggleInventory();
                    stage = 0;
                    break;
            }
            next = Time.unscaledTime + (steadySamples && (stage == 41 || stage == 45 || stage == 51) ? 16f : .55f);
            return;
        }
        if (stage == 2)
        {
            if (editor)
            {
                if (!editorSave.IsCompleted) return;
                if ((string)Read(editorSave, "Result")?.ToString() != "Saved")
                    throw new InvalidOperationException("The packaged editor workspace did not save");
            }
            addon.enabled = false;
            stage++;
            return;
        }

        if (context != "Shutdown" || GameObject.Find(CharacterView) != null ||
            !stockTabs.SequenceEqual(character._tabDictionary.Keys.Select(key => key.ToString())))
            throw new InvalidOperationException("Production shutdown left the Character view or a tab registration");
        Logger.LogInfo(editor ? "Phase 4 packaged probe passed with exact partial order, nested condition, target, persistence and clean plugin shutdown" :
            "Phase 3 packaged probe passed with production UI, stable-ID selection and clean plugin shutdown");
        stage = -1;
    }

    static void DoubleClick(Transform item)
    {
        if (item == null || !ExecuteEvents.Execute(item.gameObject, new PointerEventData(EventSystem.current)
            { button = PointerEventData.InputButton.Left, clickCount = 2 }, ExecuteEvents.pointerClickHandler))
            throw new InvalidOperationException("Packaged Gear card did not accept the Inspect gesture");
    }

    static Transform[] VisibleInspect() => Resources.FindObjectsOfTypeAll<Transform>()
        .Where(item => item.name == "Native Inspect" && item.gameObject.activeInHierarchy).ToArray();

    static void ToggleInventory() => Resources.FindObjectsOfTypeAll<MenuTaskBar>().First(menu => menu.isActiveAndEnabled)
        .TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);

    static void RequireGear()
    {
        if (GameObject.Find(CharacterView) != null || GameObject.Find("Simulator selector") != null || VisibleInspect().Length != 0)
            throw new InvalidOperationException("Addon UI is visible in native Gear");
        var context = ItemUiContext.Instance;
        if (context == null || context.CurrentItemContext != null)
            throw new InvalidOperationException("The Gear transition had an unexpected native item context");
    }

    void LogResources(string state)
    {
        var roots = Resources.FindObjectsOfTypeAll<Transform>().Where(item => item.name == CharacterView).ToArray();
        Logger.LogInfo($"Phase 4.3 {state}, owned views={roots.Length}, " +
            $"owned transforms={roots.Sum(item => item.GetComponentsInChildren<Transform>(true).Length)}, " +
            $"owned active transforms={roots.Where(item => item.gameObject.activeInHierarchy).Sum(item => item.GetComponentsInChildren<Transform>(false).Length)}, " +
            $"Inspect windows={VisibleInspect().Length}, managedBytes={GC.GetTotalMemory(false)}, " +
            $"unityBytes={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()}");
    }

    static void Click(GameObject root, string caption) => root.GetComponentsInChildren<Button>(false)
        .First(button => button.name == caption).onClick.Invoke();

    static void RequirePassive(GameObject modal)
    {
        if (modal.GetComponentsInChildren<MonoBehaviour>(false).Any(behavior =>
            behavior.GetType().Assembly == typeof(InfoWindow).Assembly))
            throw new InvalidOperationException("A native controller survived in the packaged window");
    }

    static object Read(object instance, string name) => instance?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(instance);

    void PrepareEquipmentAndTarget(object app, object state, Type navigationType)
    {
        var catalog = app.GetType().GetMethod("GetEditorData", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
        object pristine = catalog.GetType().GetMethod("Default", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(catalog, new object[] { "Headwear", Helmet });
        var gearType = pristine.GetType();
        var fullEquipment = gearType.GetConstructors().Single(constructor => constructor.GetParameters().Length == 8);
        float original = 25f;
        if (protection44)
        {
            var loaded = catalog.GetType().GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(catalog, new object[] { Shield });
            original = ((Item)loaded).GetItemComponent<RepairableComponent>().TemplateDurability;
        }
        var shield = fullEquipment.Invoke(new object[] { "mod_equipment", Shield, 17f, 21f, false, original, null, null });
        var parts = ((IEnumerable)Read(pristine, "Children")).Cast<object>()
            .Where(item => (string)Read(item, "Slot") != "mod_equipment").Concat(new[] { shield }).ToArray();
        var children = Array.CreateInstance(gearType, parts.Length);
        for (int i = 0; i < parts.Length; i++) children.SetValue(parts[i], i);
        var helmet = fullEquipment.Invoke(new[] { Read(pristine, "Slot"), Read(pristine, "Template"), Read(pristine, "Durability"),
            Read(pristine, "MaxDurability"), Read(pristine, "Toggle"), Read(pristine, "OriginalMaxDurability"),
            Read(pristine, "RepairBuff"), children });
        var equipment = Array.CreateInstance(gearType, 1);
        equipment.SetValue(helmet, 0);
        var assembly = gearType.Assembly;
        var approach = Enum.Parse(assembly.GetType("AmmoGraph.Client.ImpactApproach", true), "Front");
        var request = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.SimulationRequest", true),
            new[] { Array.Empty<string>(), equipment, "Eyes", approach, 35d, 12345, null });
        var navigation = Activator.CreateInstance(navigationType, new[] { null, request });
        state.GetType().GetMethod("Navigate").Invoke(state, new[] { navigation });
    }

    void PrepareReferenceGear(object app, object state)
    {
        var catalog = app.GetType().GetMethod("GetEditorData", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
        var defaults = catalog.GetType().GetMethod("Default", BindingFlags.Instance | BindingFlags.NonPublic);
        object helmet = defaults.Invoke(catalog, new object[] { "Headwear", "5d5e9c74a4b9364855191c40" });
        object carrier = defaults.Invoke(catalog, new object[] { "TacticalVest", "628dc750b910320f4c27a732" });
        var equipment = Array.CreateInstance(helmet.GetType(), 2);
        equipment.SetValue(helmet, 0);
        equipment.SetValue(carrier, 1);
        var assembly = helmet.GetType().Assembly;
        var approach = Enum.Parse(assembly.GetType("AmmoGraph.Client.ImpactApproach", true), "Front");
        var request = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.SimulationRequest", true),
            new[] { Order, equipment, "RibcageUp", approach, 100d, 12345, Magazine });
        var nav = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.NavigationRequest", true), new[] { null, request });
        state.GetType().GetMethod("Navigate").Invoke(state, new[] { nav });
        foreach (var template in new[] { "5d5e9c74a4b9364855191c40", "628dc750b910320f4c27a732", "656fa99800d62bcd2e024088" })
        {
            var item = (Item)catalog.GetType().GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(catalog, new object[] { template });
            Logger.LogInfo($"Phase 4.4 pristine icon key {template} {IconsHash.GetItemHash(item)}");
        }
    }

    void CloseWithPendingIcon(GameObject picker)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var thumbnail = picker.GetComponentsInChildren<MonoBehaviour>().Single(view => view.GetType().Name == "EditorThumbnail");
        var art = thumbnail.GetType().GetField("art", instance).GetValue(thumbnail);
        var type = art.GetType();
        var pending = type.GetProperty("Pending", BindingFlags.Static | BindingFlags.NonPublic);
        type.GetMethod("Clear", instance).Invoke(art, null);
        int before = (int)pending.GetValue(null);
        type.GetMethod("Connect", instance).Invoke(art, new object[] { thumbnail });
        type.GetMethod("Tick", instance).Invoke(art, null);
        if ((int)pending.GetValue(null) != before + 1)
            throw new InvalidOperationException("The selected fixture did not queue an icon request");
        Click(picker, "Close");
        if ((int)pending.GetValue(null) != before)
            throw new InvalidOperationException("Closing the picker retained its pending thumbnail request");
        Logger.LogInfo("Phase 4.4 picker close cancelled queued disk acquisition before returning to the main menu");
    }

    static void CheckReferenceCards(bool emptyRig)
    {
        var cards = GameObject.Find(EditorPanel).GetComponentsInChildren<RectTransform>()
            .Where(item => item.name.StartsWith("Equipment slot ", StringComparison.Ordinal)).ToArray();
        if (cards.Length != 5 || cards.Any(card => card.rect.size != cards[0].rect.size))
            throw new InvalidOperationException("Reference protection cards do not share the same dimensions");
        if (!emptyRig) return;
        var rig = cards.Single(item => item.name == "Equipment slot TacticalVest");
        var rigArt = rig.GetComponentsInChildren<Image>().FirstOrDefault(image => image.name == "Item illustration" && image.sprite != null);
        if (rigArt == null)
            throw new InvalidOperationException("The Tactical Rig silhouette was missing");
    }

    void CheckEditorDraft(object state)
    {
        var request = Read(Read(state, "Simulation"), "Draft");
        if ((string)Read(request, "MagazineTemplate") != Magazine ||
            (int?)Read(request, "ImportedMagazineCapacity") != 30 ||
            !(Read(request, "FiringOrder") is IEnumerable<string> sequence) || !sequence.SequenceEqual(Order) ||
            Read(request, "EditorPattern") != null)
            throw new InvalidOperationException("The packaged editor changed the partial detached order");
        var helmet = ((IEnumerable)Read(request, "Equipment")).Cast<object>().Single();
        var shield = ((IEnumerable)Read(helmet, "Children")).Cast<object>()
            .Single(child => (string)Read(child, "Slot") == "mod_equipment");
        if ((string)Read(helmet, "Template") != Helmet || (string)Read(shield, "Template") != Shield ||
            (float?)Read(shield, "Durability") != 17 || (float?)Read(shield, "MaxDurability") != 21 ||
            (!protection44 && (float?)Read(shield, "OriginalMaxDurability") != 25) || (bool?)Read(shield, "Toggle") != false ||
            (string)Read(request, "HitZone") != "Eyes" || (double?)Read(request, "PelletHitPercent") != 35 ||
            Read(request, "Approach")?.ToString() != "Front")
            throw new InvalidOperationException("The packaged editor changed the detached equipment or target");
    }
}
