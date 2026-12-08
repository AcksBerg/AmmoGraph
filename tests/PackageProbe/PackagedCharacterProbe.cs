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
    static readonly string[] LeftPlate = { "TacticalVest", "Left_side_plate" };
    BaseUnityPlugin addon;
    InventoryScreen character;
    Tab selectedAmmoTab;
    string[] stockTabs;
    string previous;
    int stage;
    bool resolutionSet;
    bool editor, restart, passiveWindows, stability, protection44, diskFixture, invalidDiskFixture, steadySamples, followup, protection46, protection47;
    bool physicalHover, unified48, restore48;
    GameObject retainedInspection;
    Image retainedGear, retainedPreview;
    Sprite gearSprite, previewSprite;
    object beforeCaliber, beforeExtended;
    Vector2 editorOffset;
    bool extended48;

    int physicalStep;
    RectTransform physicalCell;
    Vector2 physicalPoint;
    float physicalDeadline;
    string improvedMode;
    MonoBehaviour improvedBar;
    object improvedRegistry, improvedEntry;
    bool gearChecked;
    int reconstructions;
    Task editorSave;
    float next, protectionDeadline;

    void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        restart = args.Contains("-ammograph-phase4-package-restart");
        unified48 = args.Contains("-ammograph-phase48-package");
        extended48 = unified48 && args.Contains("-ammograph-phase48-extended");
        restore48 = unified48 && args.Contains("-ammograph-phase48-restore");
        protection47 = args.Contains("-ammograph-phase47-package");
        physicalHover = protection47 && args.Contains("-ammograph-phase47-physical");
        protection46 = protection47 || args.Contains("-ammograph-phase46-package");
        followup = protection46 || args.Contains("-ammograph-phase45-package");
        const string improvedOption = "-ammograph-improved-tab=";
        improvedMode = args.FirstOrDefault(arg => arg.StartsWith(improvedOption, StringComparison.Ordinal))?.Substring(improvedOption.Length);
        protection44 = unified48 || followup || args.Contains("-ammograph-phase44-package");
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
                if (restore48)
                {
                    if ((string)Read(state, "SimulatorCaliber") != "Caliber9x19PARA" ||
                        !((IEnumerable<string>)Read(Read(Read(state, "Simulation"), "Draft"), "FiringOrder")).SequenceEqual(Order) ||
                        Read(Read(Read(state, "Simulation"), "Draft"), "Approach").ToString() != "Right")
                        throw new InvalidOperationException("The phase 4.4 workspace did not restore caliber, order and actual side");
                    Logger.LogInfo("Phase 4.4 restart restored caliber, full firing order and actual side");
                    if (!extended48)
                    {
                        stage = -1;
                        return;
                    }
                }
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
                if (unified48)
                {
                    protectionDeadline = Time.unscaledTime + 24;
                    stage = 100;
                    return;
                }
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
        if (unified48 && stage >= 100)
        {
            AdvanceUnified(app, state, context);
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
                    if (RequireGear()) Logger.LogInfo("Native Gear hover context belongs to an active live-inventory ItemView");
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
                    var headwear = GameObject.Find("Item Headwear");
                    if (followup)
                    {
                        var pointer = new PointerEventData(EventSystem.current);
                        ExecuteEvents.Execute(headwear, pointer, ExecuteEvents.pointerEnterHandler);
                        var tip = GameObject.Find("Protection tooltip");
                        if (tip == null || tip.GetComponentsInChildren<Image>().All(image => image.name != "Native armor class badge"))
                            throw new InvalidOperationException("The configured helmet did not show a grouped protection tooltip");
                        ExecuteEvents.Execute(headwear, pointer, ExecuteEvents.pointerExitHandler);
                        if (GameObject.Find("Protection tooltip") != null)
                            throw new InvalidOperationException("The protection tooltip survived pointer exit");
                        ExecuteEvents.Execute(headwear, pointer, ExecuteEvents.pointerEnterHandler);
                    }
                    DoubleClick(headwear.transform);
                    if (followup && GameObject.Find("Protection tooltip") != null)
                        throw new InvalidOperationException("The protection tooltip survived opening Inspect");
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
                    if (followup)
                    {
                        foreach (var slotName in new[] { german ? "SCHEITEL" : "TOP", german ? "NACKEN" : "NAPE" })
                        {
                            var header = helmet.GetComponentsInChildren<TMP_Text>().Single(label => label.text == slotName);
                            if (!header.transform.parent.parent.GetComponentsInChildren<Image>().Any(image =>
                                image.name == "Native armor class badge" && image.sprite != null))
                                throw new InvalidOperationException("An integrated helmet slot had no class badge: " + slotName);
                        }
                    }
                    ScreenCapture.CaptureScreenshot("phase44-helmet.png");
                    stage = followup ? 54 : 43;
                    break;
                case 54:
                    var inspectHelmet = GameObject.Find("Native Inspect");
                    string top = NativeSlotText(inspectHelmet, "TOP", "SCHEITEL");
                    string nape = NativeSlotText(inspectHelmet, "NAPE", "NACKEN");
                    var classAttribute = EItemAttributeId.ArmorClass.GetName().Localized(null);
                    GameObject groupSource = inspectHelmet;
                    if (protection46)
                    {
                        CheckInspectGutter(inspectHelmet, false);
                        // Locate both card interiors through their verified labels, independent of slot IDs.
                        foreach (string caption in new[] { top, nape })
                        {
                            var card = inspectHelmet.GetComponentsInChildren<TMP_Text>().Single(label => label.text == caption).transform.parent.parent;
                            var surface = card.GetComponentsInChildren<Image>().Single(image => image.transform.parent == card &&
                                image.name.StartsWith("Item ", StringComparison.Ordinal));
                            if (surface.sprite != null || surface.color.r != surface.color.g || surface.color.g != surface.color.b)
                                throw new InvalidOperationException("The locked slot did not use a flat grey image");
                        }
                        groupSource = OpenCharacteristicTip(inspectHelmet, classAttribute);
                    }
                    else Click(inspectHelmet, "Expand " + classAttribute);
                    var groups = groupSource.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
                    if (!groups.Any(value => value.StartsWith(top + "  · ", StringComparison.OrdinalIgnoreCase)) ||
                        !groups.Any(value => value.StartsWith(nape + "  · ", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("Expanded helmet condition lost an integrated component");
                    stage = 55;
                    break;
                case 55:
                    ScreenCapture.CaptureScreenshot(protection46 ? "phase46-helmet-class.png" : "phase45-helmet-expanded.png");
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
                    if (protection46)
                    {
                        CheckInspectGutter(carrier, true);
                        var tip = OpenCharacteristicTip(carrier, EItemAttributeId.ArmorZone.GetName().Localized(null));
                        if (tip.GetComponentsInChildren<TMP_Text>().Select(text => text.text).Distinct().Count() < 5)
                            throw new InvalidOperationException("The carrier hover tip did not expose loaded protection areas");
                        stage = 45;
                        break;
                    }
                    var expand = carrier.GetComponentsInChildren<Button>().Where(button => button.name.StartsWith("Expand ", StringComparison.Ordinal)).ToArray();
                    if (expand.Length < 2) throw new InvalidOperationException("Armor Areas and Armor Class must preserve their disclosure actions");
                    string secondDisclosure = expand[1].name;
                    expand[0].onClick.Invoke();
                    if (followup)
                    {
                        carrier.GetComponentsInChildren<Button>().Single(button => button.name == secondDisclosure).onClick.Invoke();
                        if (carrier.GetComponentsInChildren<RectTransform>().Count(rect => rect.name == "Inspect content") != 1)
                            throw new InvalidOperationException("Rapid disclosure changes left more than one Inspect layout visible");
                        Logger.LogInfo("Phase 4.5 integrated armor badges, root tooltip lifetime and simultaneous armor disclosures passed");
                    }
                    stage = 45;
                    break;
                case 45:
                    carrier = GameObject.Find("Native Inspect");
                    var scroll = carrier.GetComponentInChildren<ScrollRect>();
                    if (protection46)
                    {
                        ScreenCapture.CaptureScreenshot("phase46-carrier-areas.png");
                        stage = 56;
                        break;
                    }
                    if (scroll.verticalScrollbarVisibility != ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport)
                        throw new InvalidOperationException("Inspect did not use an overflow-only scrollbar gutter");
                    ScreenCapture.CaptureScreenshot("phase44-carrier.png");
                    stage = 46;
                    break;
                case 56:
                    carrier = GameObject.Find("Native Inspect");
                    scroll = carrier.GetComponentInChildren<ScrollRect>();
                    scroll.verticalNormalizedPosition = .8f;
                    stage = 57;
                    break;
                case 57:
                    if (GameObject.Find("Protection tooltip") != null)
                        throw new InvalidOperationException("Scrolling Inspect retained its characteristic tooltip");
                    GameObject.Find("Native Inspect").GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 1;
                    stage = 58;
                    break;
                case 58:
                    var carrierClass = OpenCharacteristicTip(GameObject.Find("Native Inspect"), EItemAttributeId.ArmorClass.GetName().Localized(null));
                    var classBadges = carrierClass.GetComponentsInChildren<Image>().Where(image => image.name == "Native armor class badge").ToArray();
                    if (classBadges.Length != 2 || carrierClass.GetComponentsInChildren<TMP_Text>().Length < 8)
                        throw new InvalidOperationException("The effective carrier tooltip lost a class group or its component rows");
                    stage = 59;
                    break;
                case 59:
                    ScreenCapture.CaptureScreenshot("phase46-carrier-class.png");
                    Logger.LogInfo("Phase 4.6 verified flat locks, hover-only native areas and class, gutter and scroll lifetime");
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
                    protectionDeadline = Time.unscaledTime + 10;
                    stage = 48;
                    break;
                case 48:
                    platePicker = GameObject.Find("Simulator selector");
                    var candidate = platePicker.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name.Contains("Termite"));
                    if (candidate == null) throw new InvalidOperationException("Expected a compatible Cult Termite plate");
                    bool acquired = candidate.GetComponentsInChildren<Image>().Any(image => image.name == "Choice image" && image.sprite != null);
                    if (diskFixture && !acquired)
                        throw new InvalidOperationException("The read-only stock cache fixture did not produce a visible thumbnail");
                    if (invalidDiskFixture && protection47)
                    {
                        if (!acquired && Time.unscaledTime < protectionDeadline) return;
                        var thumbnail = candidate.GetComponentsInChildren<MonoBehaviour>().Single(view => view.GetType().Name == "EditorThumbnail");
                        var connected = (IDictionary)Field(Field(thumbnail, "art"), "connected");
                        if (!acquired || !(Field(Field(connected[thumbnail], "Art"), "Texture") is Texture2D))
                            throw new InvalidOperationException("The malformed native file did not fall through to scoped generation");
                        Logger.LogInfo("Phase 4.7 rejected a malformed cache image and displayed the scoped icon");
                    }
                    else if (invalidDiskFixture && acquired)
                        throw new InvalidOperationException("The malformed stock cache fixture unexpectedly produced a thumbnail");
                    var texts = candidate.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
                    bool displayClass = followup
                        ? candidate.GetComponentsInChildren<Image>().Any(image => image.name == "Native armor class badge" && image.sprite != null)
                            && texts.All(label => !label.Contains("(class ") && !label.Contains("(Klasse "))
                        : texts.Any(label => label.Contains("(class 6)") || label.Contains("(Klasse 6)"));
                    if (!displayClass || !texts.Any(label => label == "(Dur. 65)" || label == "(Haltb. 65)"))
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
                    if (protection46)
                    {
                        var tile = (RectTransform)badge.transform.parent;
                        var condition = tile.GetComponentsInChildren<TMP_Text>().Single(label => label.text == "65");
                        condition.ForceMeshUpdate();
                        var classCenter = RectTransformUtility.CalculateRelativeRectTransformBounds(tile, badge.transform).center;
                        var conditionCenter = tile.InverseTransformPoint(condition.transform.TransformPoint(condition.textBounds.center));
                        if (classCenter.x >= tile.rect.center.x || conditionCenter.x <= tile.rect.center.x ||
                            Mathf.Max(classCenter.y, conditionCenter.y) >= tile.rect.center.y)
                            throw new InvalidOperationException("Tile badge and pristine condition did not occupy their bottom corners");
                        Logger.LogInfo("Phase 4.6 verified the class badge at bottom left and pristine condition at bottom right");
                    }
                    if (!diskFixture) ScreenCapture.CaptureScreenshot("phase44-plate-tiles.png");
                    if (followup)
                    {
                        var input = platePicker.GetComponentInChildren<TMP_InputField>();
                        input.SetTextWithoutNotify("");
                        input.onValueChanged.Invoke("");
                        stage = 53;
                        break;
                    }
                    Logger.LogInfo("Phase 4.4 list and tile plate picker controls exercised" + (diskFixture ? " with the synthetic disk-cache thumbnail" : ""));
                    stage = 49;
                    break;
                case 53:
                    var scrollingPicker = GameObject.Find("Simulator selector");
                    var pickerScroll = scrollingPicker.GetComponentInChildren<ScrollRect>();
                    for (int i = 0; i < 10; i++)
                    {
                        pickerScroll.verticalNormalizedPosition = i % 2;
                        Canvas.ForceUpdateCanvases();
                        Click(scrollingPicker, "Protection picker layout");
                    }
                    scrollingPicker.GetComponentInChildren<TMP_InputField>().text = "656fa99800d62bcd2e024088";
                    Logger.LogInfo("Phase 4.5 exercised rapid picker layout changes and native canvas clipping");
                    stage = 49;
                    break;
                case 49:
                    platePicker = GameObject.Find("Simulator selector");
                    if (diskFixture || invalidDiskFixture) CloseWithPendingIcon(platePicker, followup ? app : null);
                    else Click(platePicker, "Close");
                    if (protection47)
                    {
                        var carrierWindow = GameObject.Find("Native Inspect");
                        DoubleClick(carrierWindow.GetComponentsInChildren<Transform>().Single(item => item.name == "Item Front_plate"));
                        stage = 82;
                        break;
                    }
                    Click(GameObject.Find("Native Inspect"), "Close");
                    ToggleInventory();
                    stage = 50;
                    break;
                case 82:
                    CheckIndependentHover();
                    if (physicalHover)
                    {
                        PromptPhysicalHover();
                        stage = 83;
                        break;
                    }
                    stage = 84;
                    break;
                case 83:
                    if (Time.unscaledTime > physicalDeadline)
                        throw new InvalidOperationException("The physical pointer fixture timed out");
                    if (Vector2.Distance(Input.mousePosition, physicalPoint) > 5) break;
                    var owner = (RectTransform)Field(Read(Read(Field(addon, "character"), "View"), "Editor"), "protectionTipOwner");
                    if (physicalStep < 3 ? owner != physicalCell : owner == physicalCell) break;
                    if (physicalStep == 2) ScreenCapture.CaptureScreenshot("phase47-independent-hover.png");
                    Logger.LogInfo("Phase 4.7 physical pointer verified step=" + physicalStep);
                    if (++physicalStep < 4) PromptPhysicalHover();
                    else stage = 84;
                    break;
                case 84:
                    foreach (var window in VisibleInspect()) Click(window.gameObject, "Close");
                    ToggleInventory();
                    stage = 50;
                    break;
                case 50:
                    if (context != "MainMenu") return;
                    if (followup && diskFixture && Field(app, "request") != null) return;
                    if (followup && diskFixture && reference != "Ready")
                        throw new InvalidOperationException("The reference refresh did not retain a ready dataset after picker closure");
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
                    if (followup)
                    {
                        if (GameObject.Find("AmmoGraph tab overflow") != null)
                            throw new InvalidOperationException("The legacy AmmoGraph overflow UI was present");
                        ScreenCapture.CaptureScreenshot("phase45-native-gear.png");
                    }
                    if (improvedMode != null && !CheckImprovedTab()) return;
                    if (improvedMode == "disabled") VerifyNativeGearHover();
                    LogResources("initial native Gear");
                    gearChecked = true;
                    if (improvedMode == "custom")
                    {
                        Call(improvedRegistry, "MoveTo", improvedEntry, 0);
                        Call(improvedBar, "MarkDirty");
                        stage = 60;
                        break;
                    }
                    ToggleInventory();
                    stage = 0;
                    break;
                case 60:
                    if (!ReferenceEquals(((IEnumerable)Read(improvedRegistry, "Tabs")).Cast<object>().First(), improvedEntry))
                        throw new InvalidOperationException("The tab was not reordered by Improved Tab UI");
                    ((BepInEx.Configuration.ConfigEntry<bool>)Field(improvedEntry, "Visible")).Value = false;
                    stage = 61;
                    break;
                case 61:
                    var hiddenTab = (Tab)Field(improvedEntry, "Tab");
                    if (hiddenTab.gameObject.activeSelf || GameObject.Find(CharacterView) != null)
                        throw new InvalidOperationException("The independently hidden tab became visible");
                    ((BepInEx.Configuration.ConfigEntry<bool>)Field(improvedEntry, "Visible")).Value = true;
                    stage = 62;
                    break;
                case 62:
                    var restoredTab = (Tab)Field(improvedEntry, "Tab");
                    if (!restoredTab.gameObject.activeSelf)
                        throw new InvalidOperationException("Improved Tab UI did not restore the tab");
                    Call(improvedBar, "Select", restoredTab);
                    stage = 63;
                    break;
                case 63:
                    if ((string)Read(game, "CharacterTab") != "AmmoGraph" || GameObject.Find(CharacterView) == null)
                        throw new InvalidOperationException("Improved Tab UI selection did not reach the AmmoGraph controller");
                    Call(improvedBar, "ToggleWindow");
                    stage = 64;
                    break;
                case 64:
                    if (!(bool)Read(Field(improvedBar, "_window"), "IsOpen"))
                        throw new InvalidOperationException("The Improved Tab UI Navigator did not open");
                    ScreenCapture.CaptureScreenshot("phase45-improved-navigator.png");
                    stage = 66;
                    break;
                case 66:
                    Call(improvedBar, "ToggleWindow");
                    Call(improvedBar, "Cycle", 1);
                    stage = 65;
                    break;
                case 65:
                    if ((string)Read(game, "CharacterTab") == "AmmoGraph" || GameObject.Find(CharacterView) != null)
                        throw new InvalidOperationException("Improved Tab UI next-tab action did not hide AmmoGraph");
                    Logger.LogInfo("Phase 4.5 Improved Tab UI reordering, hide/restore, select, navigator and next-tab action passed");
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

    void AdvanceUnified(object app, object state, string context)
    {
        var root = GameObject.Find(EditorPanel);
        var view = Read(Read(Field(addon, "character"), "View"), "Editor");
        var draft = Read(Read(state, "Simulation"), "Draft");
        switch (stage)
        {
            case 100:
                var head = GameObject.Find("Item Headwear");
                if (head == null || head.GetComponentsInChildren<Image>().All(image => image.name != "Configured artwork" || image.sprite == null))
                {
                    if (Time.unscaledTime > protectionDeadline) throw new InvalidOperationException("The unified gear artwork did not become ready");
                    return;
                }
                retainedGear = head.GetComponentsInChildren<Image>().Single(image => image.name == "Configured artwork");
                gearSprite = retainedGear.sprite;
                if (GameObject.Find("Protection panel") == null || GameObject.Find("Native Magazine Presets") == null ||
                    GameObject.Find("Reference target scroll") == null || GameObject.Find("Simulator navigation") != null ||
                    GameObject.Find("Configuration validation") != null || (string)Read(state, "SimulatorCaliber") != "Caliber9x19PARA")
                    throw new InvalidOperationException("Unified panels or inferred caliber were incorrect");
                if (improvedMode != null && !CheckImprovedTab()) return;
                ScreenCapture.CaptureScreenshot("phase48-unified.png");
                stage = 107;
                next = Time.unscaledTime + .45f;
                return;
            case 107:
                head = GameObject.Find("Item Headwear");
                ExecuteEvents.Execute(head, new PointerEventData(EventSystem.current)
                    { button = PointerEventData.InputButton.Left, clickCount = 1 }, ExecuteEvents.pointerClickHandler);
                if (GameObject.Find("Simulator selector") != null)
                    throw new InvalidOperationException("The first occupied card click did not allow double click arbitration");
                DoubleClick(head.transform);
                retainedInspection = GameObject.Find("Native Inspect");
                if (retainedInspection == null) throw new InvalidOperationException("Double-click did not open Inspect");
                RequirePassive(retainedInspection);
                next = Time.unscaledTime + .5f;
                stage = 101;
                return;
            case 101:
                retainedPreview = retainedInspection.GetComponentsInChildren<Image>()
                    .First(image => image.name == "Configured artwork");
                previewSprite = retainedPreview.sprite;
                if (previewSprite == null) throw new InvalidOperationException("Inspect preview did not reuse the assembled icon");
                var roots = ((IEnumerable)Read(draft, "Equipment")).Cast<object>().ToArray();
                var helmet = roots.Single();
                if (Read(helmet, "MaxDurability") is float limit && limit > 1)
                    Call(view, "SetCondition", new[] { "Headwear" }, limit - 1, limit);
                Call(view, "SetCondition", new[] { "Headwear", "mod_equipment" }, 14f, 21f);
                stage++;
                return;
            case 102:
                if (retainedGear == null || retainedPreview == null || retainedGear.sprite != gearSprite || retainedPreview.sprite != previewSprite)
                    throw new InvalidOperationException("A condition-only edit replaced the configured thumbnail or sprite");
                Logger.LogInfo("Phase 4.4 packaged root and Inspect artwork identities survived condition edits");
                Click(retainedInspection, "Close");
                Press(GameObject.Find("Item FaceCover"), 1);
                if (GameObject.Find("Simulator selector") == null)
                    throw new InvalidOperationException("An empty card click did not open the selector");
                var face = (RectTransform)GameObject.Find("Item FaceCover").transform;
                Call(view, "SwitchSelector", PointerAt(face));
                if (GameObject.Find("Simulator selector") != null)
                    throw new InvalidOperationException("The same card did not close the selector");
                Press(GameObject.Find("Item FaceCover"), 1);
                stage = 109;
                next = Time.unscaledTime + .35f;
                return;
            case 109:
                Canvas.ForceUpdateCanvases();
                var bodyCard = (RectTransform)GameObject.Find("Item ArmorVest").transform;
                Call(view, "SwitchSelector", PointerAt(bodyCard));
                if (GameObject.Find("Simulator selector") == null || !ReferenceEquals(Field(view, "selectorCard"), bodyCard.parent))
                    throw new InvalidOperationException("The overlay did not switch to the other editable card");
                Call(view, "CloseModal");
                var left = root.GetComponentsInChildren<ScrollRect>().Single(scroll => scroll.name == "Protection and magazine");
                left.verticalNormalizedPosition = 0;
                next = Time.unscaledTime + .45f;
                stage = 103;
                return;
            case 103:
                ScreenCapture.CaptureScreenshot("phase48-magazine.png");
                stage = 108;
                next = Time.unscaledTime + .45f;
                return;
            case 108:
                var magazine = GameObject.Find("Native Magazine Presets");
                if (magazine.GetComponentsInChildren<Transform>().Count(child => child.name == "Native selector cell") != 5 ||
                    !((IEnumerable<string>)Read(draft, "FiringOrder")).SequenceEqual(Order))
                    throw new InvalidOperationException("The embedded five cells did not preserve the exact partial load");
                Click(magazine, "Available Magazine");
                var picker = GameObject.Find("Simulator magazine selector");
                if (picker == null) throw new InvalidOperationException("The magazine card did not open its selector");
                picker.GetComponentInChildren<TMP_InputField>().text = Magazine;
                next = Time.unscaledTime + .65f;
                stage = 104;
                return;
            case 104:
                var selection = GameObject.Find("Simulator magazine selector");
                if (!selection.GetComponentsInChildren<Image>().Any(image => image.name == "Choice image" && image.sprite != null))
                    throw new InvalidOperationException("The selected caliber did not present a native magazine icon");
                ScreenCapture.CaptureScreenshot("phase48-magazine-picker.png");
                stage = 112;
                next = Time.unscaledTime + .45f;
                return;
            case 112:
                Call(view, "CloseModal");
                beforeCaliber = draft;
                Click(GameObject.Find("Native Magazine Presets"), "Preset button");
                var presets = GameObject.Find("Simulator preset selection");
                if (presets == null) throw new InvalidOperationException("Preset picker did not open");
                var names = presets.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
                if (names.Contains("Other caliber fixture") || !names.Contains("Asymmetric fixture"))
                    throw new InvalidOperationException("The saved native presets were not filtered by caliber");
                presets.GetComponentInChildren<TMP_InputField>().text = "Asymmetric";
                stage = 110;
                next = Time.unscaledTime + .45f;
                return;
            case 110:
                ScreenCapture.CaptureScreenshot("phase48-presets.png");
                stage = 113;
                next = Time.unscaledTime + .4f;
                return;
            case 113:
                var presetChoice = GameObject.Find("Simulator preset selection");
                Click(presetChoice, "Magazine choice Asymmetric fixture");
                var importConfirmation = GameObject.Find("AmmoGraph confirmation");
                if (importConfirmation == null || !ReferenceEquals(beforeCaliber, Read(Read(state, "Simulation"), "Draft")))
                    throw new InvalidOperationException("The native preset had no detached confirmation boundary");
                var native = Read(view, "Native");
                var detached = (Magazine)native.GetType().GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(native, new object[] { Magazine });
                var preset = ItemUiContext.Instance.Session.MagBuildsStorage.Presets.Single(value => value.Name == "Asymmetric fixture");
                var expected = preset.GetMagTemplate(detached)
                    .SelectMany(group => Enumerable.Repeat(group.TemplateId.ToString(), group.Count)).Reverse().ToArray();
                Click(importConfirmation, "Confirm");
                if (!((IEnumerable<string>)Read(Read(Read(state, "Simulation"), "Draft"), "FiringOrder")).SequenceEqual(expected) ||
                    detached.Cartridges.Count != 0)
                    throw new InvalidOperationException("The native preset did not preserve the game firing order");
                Logger.LogInfo("Phase 4.4 caliber-filtered preset preview and native firing order passed");
                Call(view, "Commit", beforeCaliber);
                stage = 111;
                return;
            case 111:
                Call(view, "SelectCaliber", "Caliber545x39");
                var confirmation = GameObject.Find("AmmoGraph confirmation");
                if (confirmation == null) throw new InvalidOperationException("The incompatible caliber change did not request confirmation");
                Click(confirmation, "Cancel");
                if (!ReferenceEquals(beforeCaliber, Read(Read(state, "Simulation"), "Draft")))
                    throw new InvalidOperationException("Cancelling the caliber change changed the draft");
                Call(view, "SelectCaliber", "Caliber545x39");
                Click(GameObject.Find("AmmoGraph confirmation"), "Confirm");
                var converted = Read(Read(state, "Simulation"), "Draft");
                if (Read(converted, "MagazineTemplate") != null || ((IEnumerable<string>)Read(converted, "FiringOrder")).Any() ||
                    (string)Read(state, "SimulatorCaliber") != "Caliber545x39")
                    throw new InvalidOperationException("The confirmed caliber change did not clear incompatible configuration");
                Call(view, "SelectCaliber", "Caliber9x19PARA");
                Call(view, "Commit", beforeCaliber);
                var approach = Enum.Parse(beforeCaliber.GetType().Assembly.GetType("AmmoGraph.Client.ImpactApproach"), "Right");
                Call(view, "SetTarget", "RibcageUp", approach, 35d);
                stage = 105;
                next = Time.unscaledTime + .45f;
                return;
            case 105:
                ScreenCapture.CaptureScreenshot("phase48-side.png");
                if (Read(draft, "Approach").ToString() != "Right" ||
                    root.GetComponentsInChildren<Button>().Single(button => button.name == "100%").interactable)
                    throw new InvalidOperationException("Side or single-projectile control state was incorrect");
                Logger.LogInfo("Phase 4.4 packaged unified view, retained partial order, magazine icon, caliber cancellation and resolved right side passed");
                stage = extended48 ? 120 : 119;
                next = Time.unscaledTime + .55f;
                return;
            case 119:
                editorSave = (Task)app.GetType().GetMethod("SaveLocal").Invoke(app, Array.Empty<object>());
                ToggleInventory();
                stage = 106;
                return;
            case 120:
                beforeExtended = draft;
                var cell = GameObject.Find("Native Magazine Presets").GetComponentsInChildren<Transform>()
                    .First(child => child.name == "Native selector cell");
                cell.GetComponentInChildren<Button>().onClick.Invoke();
                var ammoPicker = GameObject.Find("Simulator magazine selector");
                if (ammoPicker == null) throw new InvalidOperationException("The selected cartridge cell did not open a picker");
                ammoPicker.GetComponentInChildren<TMP_InputField>().text = ProbeVariant;
                stage = 121;
                next = Time.unscaledTime + .6f;
                return;
            case 121:
                var ammo = GameObject.Find("Magazine choice " + ProbeVariant);
                if (ammo == null || ammo.GetComponentsInChildren<Image>().All(image => image.name != "Choice image" || image.sprite == null))
                    throw new InvalidOperationException("The filtered cartridge picker did not show the native icon");
                Click(GameObject.Find("Simulator magazine selector"), "Magazine picker layout");
                stage = 122;
                next = Time.unscaledTime + .45f;
                return;
            case 122:
                ammo = GameObject.Find("Magazine choice " + ProbeVariant);
                Canvas.ForceUpdateCanvases();
                var hit = PointerAt((RectTransform)ammo.transform);
                ExecuteEvents.Execute(ammo, hit, ExecuteEvents.pointerEnterHandler);
                if (GameObject.Find("Protection tooltip") == null)
                    throw new InvalidOperationException("The selected ammunition tile did not expose its graph tooltip");
                ScreenCapture.CaptureScreenshot("phase48-ammo-tooltip.png");
                stage = 123;
                next = Time.unscaledTime + .4f;
                return;
            case 123:
                Call(view, "CloseModal");
                if (GameObject.Find("Protection tooltip") != null)
                    throw new InvalidOperationException("The ammunition tooltip survived popup closure");
                var extended = Enumerable.Range(0, 18).Select(i => Order[i % 2]).ToArray();
                var edit = draft.GetType().Assembly.GetType("AmmoGraph.Client.EditorDraft")
                    .GetMethod("WithMagazine", BindingFlags.Static | BindingFlags.NonPublic);
                Call(view, "Commit", edit.Invoke(null, new object[] { draft, extended, Magazine, null, (int?)30 }));
                stage = 124;
                return;
            case 124:
                var panel = GameObject.Find("Native Magazine Presets");
                if (panel.GetComponentsInChildren<Transform>().Count(child => child.name == "Native selector cell") != 5 ||
                    ((IEnumerable<string>)Read(draft, "FiringOrder")).Count() != 18)
                    throw new InvalidOperationException("Compact loading truncated an expanded sequence");
                Click(panel, "Edit extended loading order");
                stage = 125;
                return;
            case 125:
                panel = GameObject.Find("Native Magazine Presets");
                if (panel.GetComponentsInChildren<Transform>().Count(child => child.name == "Native selector cell") != 12)
                    throw new InvalidOperationException("The expanded editor did not bound its first page");
                Click(panel, "›");
                stage = 126;
                return;
            case 126:
                panel = GameObject.Find("Native Magazine Presets");
                if (panel.GetComponentsInChildren<Transform>().Count(child => child.name == "Native selector cell") != 7 ||
                    ((IEnumerable<string>)Read(draft, "FiringOrder")).Count() != 18)
                    throw new InvalidOperationException("The expanded editor did not preserve the later groups");
                Call(view, "Commit", beforeExtended);
                var limb = ((IEnumerable)Read(view, "Zones")).Cast<object>().First(zone => (string)Read(zone, "BodyPart") == "LeftArm");
                Call(view, "SetTarget", (string)Read(limb, "Id"), Read(beforeExtended, "Approach"), 35d);
                stage = 127;
                return;
            case 127:
                var target = GameObject.Find("Reference target scroll");
                if (!target.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("available in the hit-zone list")) ||
                    Read(draft, "HitZone").ToString() == "RibcageUp")
                    throw new InvalidOperationException("An omitted limb zone did not remain selected");
                Call(view, "Commit", beforeExtended);
                Logger.LogInfo("Phase 4.4 ammo tooltip, continued loading groups and omitted native zone passed");
                if (!(bool)Call(view, "SelectEquipment", new[] { "TacticalVest" }, "5ab8dced86f774646209ec87") ||
                    !(bool)Call(view, "SelectEquipment", LeftPlate, "6557458f83942d705f0c4962"))
                    throw new InvalidOperationException("The asymmetric rig fixture could not equip its left plate");
                SetProbeTarget(view, beforeExtended, "Left");
                stage = 128;
                return;
            case 128:
                Call(view, "CheckCoverage");
                if (!CoverageIncludes(view, LeftPlate[1]))
                    throw new InvalidOperationException("The left approach did not encounter the installed left plate");
                SetProbeTarget(view, beforeExtended, "Right");
                stage = 129;
                return;
            case 129:
                if (Read(view, "Coverage") == null || CoverageIncludes(view, LeftPlate[1]))
                    throw new InvalidOperationException("The right approach did not resolve independently of the left plate");
                SetProbeTarget(view, beforeExtended, "Left");
                stage = 130;
                return;
            case 130:
                if (!CoverageIncludes(view, LeftPlate[1]))
                    throw new InvalidOperationException("Returning to the left approach did not recover its plate contact");
                var rig = ((IEnumerable)Read(draft, "Equipment")).Cast<object>()
                    .Single(piece => (string)Read(piece, "Slot") == LeftPlate[0]);
                var sidePlate = ((IEnumerable)Read(rig, "Children")).Cast<object>()
                    .Single(piece => (string)Read(piece, "Slot") == LeftPlate[1]);
                Call(view, "SetCondition", LeftPlate, 0f, (float)Read(sidePlate, "MaxDurability"));
                stage = 131;
                return;
            case 131:
                if (Read(view, "Coverage") == null || CoverageIncludes(view, LeftPlate[1]))
                    throw new InvalidOperationException("Setting a plate to zero condition did not update coverage");
                Call(view, "Commit", beforeExtended);
                Logger.LogInfo("Phase 4.4 asymmetric side coverage and destroyed-plate invalidation passed");
                Call(view, "ChangeMode");
                stage = 132;
                return;
            case 132:
                if (Read(draft, "EditorPattern") == null ||
                    !((IEnumerable<string>)Read(draft, "FiringOrder")).SequenceEqual(Order) ||
                    GameObject.Find("Native Magazine Presets").GetComponentsInChildren<Transform>()
                        .Count(child => child.name == "Native composition icon") != 5)
                    throw new InvalidOperationException("The repeating editor did not preserve the partial firing order and five pattern cells");
                Call(view, "SelectCaliber", "Caliber12g");
                Click(GameObject.Find("AmmoGraph confirmation"), "Confirm");
                var cleared = Read(Read(state, "Simulation"), "Draft");
                var withMagazine = draft.GetType().Assembly.GetType("AmmoGraph.Client.EditorDraft")
                    .GetMethod("WithMagazine", BindingFlags.Static | BindingFlags.NonPublic);
                Call(view, "Commit", withMagazine.Invoke(null, new object[] { cleared, new[] { "560d5e524bdc2d25448b4571" }, null, null, null }));
                stage = 133;
                return;
            case 133:
                if (!root.GetComponentsInChildren<Button>().Single(button => button.name == "100%").interactable)
                    throw new InvalidOperationException("A supported buckshot load did not enable the pellet controls");
                Call(view, "SelectCaliber", "Caliber9x19PARA");
                Click(GameObject.Find("AmmoGraph confirmation"), "Confirm");
                Call(view, "Commit", beforeExtended);
                var editorRect = (RectTransform)root.transform;
                editorOffset = editorRect.offsetMax;
                editorRect.offsetMax += new Vector2(700f - editorRect.rect.width, 0f);
                stage = 134;
                return;
            case 134:
                var scrollers = root.GetComponentsInChildren<ScrollRect>();
                var loading = (RectTransform)scrollers.Single(scroll => scroll.name == "Protection and magazine").transform;
                var targetScroll = (RectTransform)scrollers.Single(scroll => scroll.name == "Reference target scroll").transform;
                if (loading.anchorMin.y != targetScroll.anchorMax.y || loading.anchorMin.y <= 0f || loading.anchorMax.x != 1f)
                    throw new InvalidOperationException("Narrow editor layout did not stack its independent scroll regions");
                ((RectTransform)root.transform).offsetMax = editorOffset;
                Logger.LogInfo("Phase 4.4 repeating partial load, buckshot gating and narrow workspace layout passed");
                Click(GameObject.Find("Reference target scroll"), "Front");
                stage = 135;
                return;
            case 135:
                RequireApproach(draft, "Front");
                Click(GameObject.Find("Reference target scroll"), "Rear");
                stage = 136;
                return;
            case 136:
                RequireApproach(draft, "Rear");
                Click(GameObject.Find("Reference target scroll"), "Above");
                stage = 137;
                return;
            case 137:
                RequireApproach(draft, "Above");
                Click(GameObject.Find("Reference target scroll"), "Side");
                stage = 138;
                return;
            case 138:
                RequireApproach(draft, "Right");
                Logger.LogInfo("Phase 4.4 Front, Rear, Above and retained Side controls passed");
                stage = 119;
                return;
            case 106:
                if (context != "MainMenu" || !editorSave.IsCompleted) return;
                if (editorSave.IsFaulted || GameObject.Find(CharacterView) != null)
                    throw new InvalidOperationException("The workspace save or Character cleanup failed");
                Logger.LogInfo("Phase 4.4 exact package ready for normal menu Exit");
                stage = -1;
                return;
        }
    }

    static void RequireApproach(object draft, string expected)
    {
        if (Read(draft, "Approach").ToString() != expected)
            throw new InvalidOperationException("The direction control did not resolve to " + expected);
    }

    static void SetProbeTarget(object view, object draft, string direction)
    {
        var approach = Enum.Parse(Read(draft, "Approach").GetType(), direction);
        Call(view, "SetTarget", "RibcageLow", approach, 35d);
    }

    static bool CoverageIncludes(object view, string slot)
    {
        var coverage = Read(view, "Coverage");
        return coverage != null && ((IEnumerable)Field(coverage, "Contacts")).Cast<object>().Any(contact =>
            ((string[])Field(contact, "MatchingSlots")).Any(path => path.Split('/').Contains(slot)));
    }

    static void Press(GameObject target, int count) =>
        ExecuteEvents.Execute(target, new PointerEventData(EventSystem.current)
            { button = PointerEventData.InputButton.Left, clickCount = count }, ExecuteEvents.pointerClickHandler);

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

    static bool RequireGear()
    {
        if (GameObject.Find(CharacterView) != null || GameObject.Find("Simulator selector") != null || VisibleInspect().Length != 0)
            throw new InvalidOperationException("Addon UI is visible in native Gear");
        var context = ItemUiContext.Instance;
        if (context == null) throw new InvalidOperationException("Native Gear has no item UI context");
        var current = context.CurrentItemContext;
        if (current != null && !Resources.FindObjectsOfTypeAll<EFT.UI.DragAndDrop.ItemView>().Any(view =>
            view != null && view.isActiveAndEnabled && ReferenceEquals(view.ItemContext, current) && view.Item?.Owner != null))
            throw new InvalidOperationException("The Gear transition retained a context without an active live-inventory ItemView");
        return current != null;
    }

    void VerifyNativeGearHover()
    {
        var context = ItemUiContext.Instance;
        if (context.CurrentItemContext == null)
        {
            var view = Resources.FindObjectsOfTypeAll<EFT.UI.DragAndDrop.ItemView>().First(candidate =>
                candidate != null && candidate.isActiveAndEnabled && candidate.ItemContext != null && candidate.Item?.Owner != null);
            var pointer = new PointerEventData(EventSystem.current);
            view.OnPointerEnter(pointer);
            try
            {
                if (!RequireGear()) throw new InvalidOperationException("Native Gear hover did not register its item context");
            }
            finally { view.OnPointerExit(pointer); }
        }
        else RequireGear();
        Logger.LogInfo("Native Gear hover context belongs to an active live-inventory ItemView");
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

    static string NativeSlotText(GameObject inspect, string english, string german) => inspect.GetComponentsInChildren<TMP_Text>()
        .Select(label => label.text).Single(text => text == english || text == german);

    static void CheckInspectGutter(GameObject inspect, bool expectOverflow)
    {
        Canvas.ForceUpdateCanvases();
        var view = inspect.GetComponentInChildren<ScrollRect>();
        if (view.verticalScrollbar.gameObject.activeSelf != expectOverflow || view.viewport.offsetMin.x != 0 ||
            view.viewport.offsetMax.x != (expectOverflow ? -19 : 0) || view.content.anchoredPosition.x != 0)
            throw new InvalidOperationException("Inspect did not preserve the same left inset and its conditional right gutter");
    }

    static GameObject OpenCharacteristicTip(GameObject inspect, string characteristic)
    {
        var cell = inspect.GetComponentsInChildren<RectTransform>().Single(rect =>
            rect.name == "Native characteristic " + characteristic);
        var scroll = inspect.GetComponentInChildren<ScrollRect>();
        var before = (scroll.viewport.rect.size, scroll.content.rect.size, scroll.content.anchoredPosition);
        Canvas.ForceUpdateCanvases();
        var pointer = PointerAt(cell);
        if (pointer.pointerCurrentRaycast.gameObject == null ||
            !pointer.pointerCurrentRaycast.gameObject.transform.IsChildOf(cell))
            throw new InvalidOperationException("The selected characteristic center is clipped or covered");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        var tip = GameObject.Find("Protection tooltip");
        if (tip == null || tip.transform.IsChildOf(scroll.viewport) || tip.GetComponentsInChildren<Graphic>().Any(graphic => graphic.raycastTarget))
            throw new InvalidOperationException("Characteristic hover did not create an unclipped passive tooltip");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        if (cell.GetComponentInChildren<Button>() != null ||
            !before.Equals((scroll.viewport.rect.size, scroll.content.rect.size, scroll.content.anchoredPosition)))
            throw new InvalidOperationException("Characteristic hover or click changed the Inspect layout");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        if (GameObject.Find("Protection tooltip") != null)
            throw new InvalidOperationException("Characteristic tooltip survived pointer exit");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        return GameObject.Find("Protection tooltip");
    }

    void CheckIndependentHover()
    {
        var windows = VisibleInspect().OrderBy(window => window.GetSiblingIndex()).Cast<RectTransform>().ToArray();
        if (windows.Length != 2) throw new InvalidOperationException("The fixture did not open a parent and child Inspect");
        var parent = windows[0];
        var child = windows[1];
        var parentCell = ArmorClassCell(parent);
        var childCell = ArmorClassCell(child);
        PositionInspectForHover(parent, 8);
        PositionInspectForHover(child, parent.rect.width + 14);
        Canvas.ForceUpdateCanvases();
        CheckCharacteristicPointer(parentCell, true);
        CheckCharacteristicPointer(childCell, true);

        PositionInspectForHover(child, parent.rect.width - 30);
        Canvas.ForceUpdateCanvases();
        CheckCharacteristicPointer(parentCell, true);
        CheckCharacteristicPointer(childCell, true);

        var offset = parent.InverseTransformPoint(parentCell.TransformPoint(parentCell.rect.center));
        PositionInspectForHover(child, Mathf.Max(18, offset.x - parent.rect.xMin - 24));
        Canvas.ForceUpdateCanvases();
        CheckCharacteristicPointer(parentCell, false);
        if (parent.GetSiblingIndex() >= child.GetSiblingIndex())
            throw new InvalidOperationException("Hover changed Inspect focus order");
        Logger.LogInfo("Phase 4.7 real EventSystem raycasts verified two exposed windows, overlap, occlusion and unchanged focus order");
    }

    static void PositionInspectForHover(RectTransform window, float left) =>
        window.anchoredPosition = new Vector2(left - window.rect.xMin, -8 - window.rect.yMax);

    void PromptPhysicalHover()
    {
        var windows = VisibleInspect().OrderBy(window => window.GetSiblingIndex()).Cast<RectTransform>().ToArray();
        var parent = windows[0];
        var child = windows[1];
        var parentCell = ArmorClassCell(parent);
        physicalCell = physicalStep == 1 ? ArmorClassCell(child) : parentCell;
        PositionInspectForHover(parent, 8);
        float x = parent.rect.width + 14;
        if (physicalStep == 2) x = parent.rect.width - 30;
        if (physicalStep == 3)
            x = Mathf.Max(18, parent.InverseTransformPoint(parentCell.TransformPoint(parentCell.rect.center)).x - parent.rect.xMin - 24);
        PositionInspectForHover(child, x);
        Canvas.ForceUpdateCanvases();
        physicalPoint = PointerAt(physicalCell).position;
        physicalDeadline = Time.unscaledTime + 75;
        Logger.LogInfo($"Phase 4.7 move physical step={physicalStep} x={physicalPoint.x:F0} y_from_top={Screen.height - physicalPoint.y:F0}");
    }

    static RectTransform ArmorClassCell(RectTransform window)
    {
        string name = EItemAttributeId.ArmorClass.GetName().Localized(null);
        return window.GetComponentsInChildren<RectTransform>().Single(cell => cell.name == "Native characteristic " + name);
    }


    static void CheckCharacteristicPointer(RectTransform cell, bool expected)
    {
        var pointer = PointerAt(cell);
        var hit = pointer.pointerCurrentRaycast.gameObject;
        if ((hit != null && hit.transform.IsChildOf(cell)) != expected)
            throw new InvalidOperationException("The fixture did not achieve its expected pointer occlusion");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        if ((GameObject.Find("Protection tooltip") != null) != expected)
            throw new InvalidOperationException("The hovered control did not respect top-raycast ownership");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        if (GameObject.Find("Protection tooltip") != null)
            throw new InvalidOperationException("A characteristic tooltip survived pointer exit");
    }

    static PointerEventData PointerAt(RectTransform cell)
    {
        var raycaster = cell.GetComponentInParent<GraphicRaycaster>();
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(raycaster?.eventCamera, cell.TransformPoint(cell.rect.center))
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        if (hits.Count > 0) pointer.pointerCurrentRaycast = hits[0];
        return pointer;
    }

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

    bool CheckImprovedTab()
    {
        if (!EftScreenManager.Instance.TryGetScreen(EEftScreenType.Inventory, out var screen) || !(screen is InventoryScreen inventory) ||
            !inventory._tabDictionary.TryGetValue((EInventoryTab)0x41474D4F, out var tab)) return false;
        if (tab.name != "AmmoGraph:AmmoGraph" || !tab.GetComponentsInChildren<Image>(true)
            .Any(image => image.sprite?.name == "AmmoGraph cartridge"))
            throw new InvalidOperationException("The AmmoGraph stable name or owned cartridge artwork changed");
        bool installed = Chainloader.PluginInfos.TryGetValue("com.hj.improvedtabui", out _);
        if (installed == (improvedMode == "absent"))
            throw new InvalidOperationException("Improved Tab UI fixture has the wrong installation state");
        improvedBar = tab.transform.parent.GetComponents<MonoBehaviour>()
            .FirstOrDefault(component => component != null && component.GetType().FullName == "ImprovedTabUI.UI.TabBar");
        if (improvedMode == "absent" || improvedMode == "disabled")
        {
            if (improvedBar != null) throw new InvalidOperationException("Improved Tab UI was unexpectedly active");
            Logger.LogInfo("Phase 4.5 native-only tab registration passed with Improved Tab UI " + improvedMode);
            return true;
        }
        if (improvedBar == null) return false;
        improvedRegistry = Read(improvedBar, "Registry");
        improvedEntry = ((IEnumerable)Read(improvedRegistry, "Tabs")).Cast<object>()
            .SingleOrDefault(entry => ReferenceEquals(Field(entry, "Tab"), tab));
        if (improvedEntry == null) return false;
        var id = (string)Field(improvedEntry, "Id");
        var icon = (Sprite)Field(improvedEntry, "Icon");
        if (!id.StartsWith("Mod: AmmoGraph", StringComparison.Ordinal) || icon == null || icon.name != "AmmoGraph cartridge" ||
            (string)Field(improvedEntry, "DisplayName") != "AmmoGraph")
            throw new InvalidOperationException("Improved Tab UI did not discover AmmoGraph identity, label and icon");
        Logger.LogInfo("Phase 4.5 Improved Tab UI discovered " + id + " with owned cartridge artwork");
        return true;
    }

    static object Field(object value, string name) =>
        value?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);

    static object Call(object value, string name, params object[] arguments) =>
        value.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(value, arguments);

    void CloseWithPendingIcon(GameObject picker, object application)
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
        if (application != null && !(bool)application.GetType().GetMethod("RefreshReference").Invoke(application, null))
            throw new InvalidOperationException("Reference refresh could not start with the queued icon acquisition");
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
