using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using EFT.UI;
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
    string[] stockTabs;
    string previous;
    int stage;
    bool resolutionSet;
    bool editor, restart, passiveWindows;
    Task editorSave;
    float next;

    void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        restart = args.Contains("-ammograph-phase4-package-restart");
        passiveWindows = args.Contains("-ammograph-phase411-package") || args.Contains("-ammograph-phase42-package");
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
            var card = GameObject.Find(EditorPanel).GetComponentsInChildren<Transform>(false).Single(item => item.name == "Item Headwear");
            if (!ExecuteEvents.Execute(card.gameObject, new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left, clickCount = 2 }, ExecuteEvents.pointerClickHandler))
                throw new InvalidOperationException("Packaged Gear card did not accept the Inspect gesture");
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
            stage = 17;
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

    static void Click(GameObject root, string caption) => root.GetComponentsInChildren<Button>(false)
        .First(button => button.name == caption).onClick.Invoke();

    static void RequirePassive(GameObject modal)
    {
        if (modal.GetComponentsInChildren<MonoBehaviour>(false).Any(behavior =>
            behavior.GetType().Assembly == typeof(InfoWindow).Assembly))
            throw new InvalidOperationException("A native controller survived in the packaged window");
    }

    static object Read(object instance, string name) => instance?.GetType().GetProperty(name)?.GetValue(instance);

    void PrepareEquipmentAndTarget(object app, object state, Type navigationType)
    {
        var catalog = app.GetType().GetMethod("GetEditorData", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
        object pristine = catalog.GetType().GetMethod("Default", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(catalog, new object[] { "Headwear", Helmet });
        var gearType = pristine.GetType();
        var fullEquipment = gearType.GetConstructors().Single(constructor => constructor.GetParameters().Length == 8);
        var shield = fullEquipment.Invoke(new object[] { "mod_equipment", Shield, 17f, 21f, false, 25f, null, null });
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

    static void CheckEditorDraft(object state)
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
            (float?)Read(shield, "OriginalMaxDurability") != 25 || (bool?)Read(shield, "Toggle") != false ||
            (string)Read(request, "HitZone") != "Eyes" || (double?)Read(request, "PelletHitPercent") != 35 ||
            Read(request, "Approach")?.ToString() != "Front")
            throw new InvalidOperationException("The packaged editor changed the detached equipment or target");
    }
}
