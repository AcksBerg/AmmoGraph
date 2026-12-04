using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using EFT.Builds;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[BepInPlugin("com.acksberg.ammograph.client.tests.native-ui", "AmmoGraph native UI research", "0.1.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class NativeUiResearchProbe : BaseUnityPlugin
{
    const string Carrier = "5c0e51be86f774598e797894";
    const string Front = "656f603f94b480b8a500c0d6";
    const string MagazineId = "5926c3b286f774640d189b6b";
    const string Pso = "58864a4f2459770fcc257101";
    const string Luger = "5a3c16fe86f77452b62de32a";
    const string FrontSlot = "Front_plate";
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Imported = { Pso, Luger, Pso };
    static readonly Type[] Visuals = { typeof(Transform), typeof(RectTransform), typeof(CanvasRenderer),
        typeof(Image), typeof(RawImage), typeof(TextMeshProUGUI), typeof(CanvasGroup) };

    object application, editorData, originalDraft, draft;
    Type contracts, equipmentSpec, groupType;
    Assembly addon;
    ItemUiContext context;
    TMP_FontAsset font;
    GameObject overlay, pending;
    RectTransform face;
    Button primary, close;
    GameObject inspectPrefab, magPrefab, slotPrefab, roundPrefab;
    Dictionary<string, string> baseline;
    ItemIcon preview;
    Image previewImage;
    float next;
    Action afterCapture;
    int stage;
    bool enabledByArgument;

    void Awake() => enabledByArgument = Environment.GetCommandLineArgs().Contains("-ammograph-phase41-research");

    void Update()
    {
        if (!enabledByArgument || stage < 0 || Time.unscaledTime < next)
            return;
        try
        {
            if (afterCapture == null)
                Advance();
            else
            {
                var action = afterCapture;
                afterCapture = null;
                action();
                next = Time.unscaledTime + .42f;
            }
        }
        catch (Exception error)
        {
            Cleanup();
            Logger.LogError("Phase 4.1 research failed at stage " + stage + " " + error.GetBaseException());
            stage = -1;
        }
    }

    void Advance()
    {
        switch (stage)
        {
            case 0:
                if (!TryBind()) return;
                PrepareInspect();
                Quarantine(inspectPrefab, slotPrefab, "Inspect");
                break;
            case 1:
                ShowInspect(null);
                break;
            case 2:
                CaptureThen("inspect", () => Click(primary));
                break;
            case 3:
                CaptureThen("inspect-picker", () => Click(primary));
                break;
            case 4:
                Check(Template(EquipmentAt(draft, "ArmorVest", FrontSlot)) == Front, "updated Inspect binds the replacement virtual plate");
                Check(Template(EquipmentAt(originalDraft, "ArmorVest", FrontSlot)) != Front, "equipment edit leaves the previous detached snapshot intact");
                CaptureThen("inspect-updated", () => Click(primary));
                break;
            case 5:
                Check(overlay == null, "Inspect graphic clone and controls released");
                CompareAudit();
                PrepareMagazine();
                Quarantine(magPrefab, roundPrefab, "Magazine Presets");
                break;
            case 6:
                ShowMagazine(false);
                break;
            case 7:
                CaptureThen("magazine-import", () => Click(primary));
                break;
            case 8:
                Check(ReadOrder(draft).Length == 6 && ReadOrder(originalDraft).SequenceEqual(Imported),
                    "pattern edit keeps the imported three-round snapshot immutable");
                CaptureThen("magazine-pattern", () => Click(primary));
                break;
            case 9:
                Check(overlay == null && pending == null, "magazine graphic clone and controls released");
                CompareAudit();
                Logger.LogInfo("Phase 4.1 research passed");
                stage = -1;
                return;
        }
        stage++;
        next = Time.unscaledTime + .42f;
    }

    bool TryBind()
    {
        if (!Chainloader.PluginInfos.TryGetValue("com.acksberg.ammograph.client", out var plugin)) return false;
        application = property(plugin.Instance, "Application");
        if (property(property(application, "Game"), "Context")?.ToString() != "MainMenu" ||
            property(property(application, "Reference"), "Status")?.ToString() != "Ready") return false;
        context = ItemUiContext.Instance;
        if (context?.Session?.MagBuildsStorage == null || EventSystem.current == null) return false;
        addon = plugin.Instance.GetType().Assembly;
        contracts = addon.GetType("AmmoGraph.Client.EditorDraft", true);
        equipmentSpec = addon.GetType("AmmoGraph.Client.EquipmentSpec", true);
        groupType = addon.GetType("AmmoGraph.Client.CartridgeGroup", true);
        editorData = Call(application, "GetEditorData");
        var inspect = (Component)Field(context, "_infoWindowTemplate");
        var magazine = (Component)Field(context, "_magPresetWindow");
        inspectPrefab = inspect.gameObject;
        magPrefab = magazine.gameObject;
        slotPrefab = ((Component)Field(Field(inspect, "_itemSpecificationPanel"), "_modSlotViewPrefab")).gameObject;
        var nativeEditor = Field(magazine, "_presetEditor");
        roundPrefab = ((Component)((IEnumerable)Field(nativeEditor, "_ammoViews")).Cast<object>().First()).gameObject;
        font = inspectPrefab.GetComponentsInChildren<TextMeshProUGUI>(true).Select(text => text.font).FirstOrDefault(asset => asset != null);
        Check(font != null && typeof(Item).Module.ModuleVersionId == new Guid("cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7"),
            "loaded named EFT module and serialized window/row references");
        Logger.LogInfo("Phase 4.1 sources " + inspectPrefab.name + " / " + slotPrefab.name + " / " + magPrefab.name + " / " + roundPrefab.name);
        baseline = Audit();
        return true;
    }

    void PrepareInspect()
    {
        var roots = Array.CreateInstance(equipmentSpec, 1);
        roots.SetValue(Call(editorData, "Default", "ArmorVest", Carrier), 0);
        var emptyFront = StaticCall("Replace", roots, new[] { "ArmorVest", FrontSlot }, null);
        draft = StaticCall("WithEquipment", StaticProperty("Empty"), emptyFront);
        originalDraft = draft;
        Check(Call(editorData, "EquipmentIssue", emptyFront, true) == null, "detached carrier satisfies native required slots");
        var definitions = ((IEnumerable)Call(editorData, "Attachments", Carrier)).Cast<object>().ToArray();
        Check(definitions.Any(slot => (bool)Field(slot, "Locked") && (bool)Field(slot, "Required")) &&
            definitions.Any(slot => (string)Field(slot, "Id") == FrontSlot && !(bool)Field(slot, "Locked") && !(bool)Field(slot, "Required")),
            "native locked/required inserts and optional front slot are distinct");
        var detached = (Item)Call(editorData, "Create", Carrier);
        Check(detached.Owner == null && detached.CurrentAddress == null, "thumbnail source is an ownerless detached item");
        preview = ItemViewFactory.LoadItemIcon(detached, 1, false);
    }

    void ShowInspect(object slot)
    {
        ShowFace("Inspect · virtual carrier");
        Label(face, 24, 50, 470, 32, Name(Carrier), 21);
        var icon = Rect("detached icon", face, 518, 47, 100, 91).gameObject.AddComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        previewImage = icon;
        SetIcon();
        if (slot != null)
        {
            Label(face, 24, 105, 520, 25, "Compatible candidates · " + (string)Field(slot, "Name"), 18);
            var choices = ((IEnumerable)Field(slot, "Choices")).Cast<object>().ToArray();
            var candidate = choices.Single(item => (string)Field(item, "Id") == Front);
            int y = 147;
            foreach (var choice in new[] { candidate }.Concat(choices.Where(item => item != candidate)).Take(5))
            {
                var button = ActionButton(face, 24, y, 584, (string)Field(choice, "Name"),
                    () => SelectPlate((string)Field(choice, "Id")));
                if (choice == candidate) primary = button;
                y += 39;
            }
            return;
        }

        var current = EquipmentAt(draft, "ArmorVest", FrontSlot);
        Label(face, 24, 101, 488, 32, "Front plate · " + (current == null ? "Empty" : Name(Template(current))), 18);
        var definitions = ((IEnumerable)Call(editorData, "Attachments", Carrier)).Cast<object>().ToArray();
        var front = definitions.Single(item => (string)Field(item, "Id") == FrontSlot);
        var editSlot = ActionButton(face, 24, 147, 584, "Select a compatible front plate", () => ShowInspect(front));
        int top = 198;
        foreach (var integrated in definitions.Where(item => (bool)Field(item, "Locked")).Take(4))
        {
            Label(face, 32, top, 550, 27, (string)Field(integrated, "Name") + " · Locked / required", 16);
            top += 31;
        }
        primary = Template(current) == Front ? close : editSlot;
    }

    void SelectPlate(string id)
    {
        var replacement = Call(editorData, "Default", FrontSlot, id);
        var nextEquipment = StaticCall("Replace", property(draft, "Equipment"), new[] { "ArmorVest", FrontSlot }, replacement);
        Check(Call(editorData, "EquipmentIssue", nextEquipment, true) == null, "replacement passes the native builder without a controller");
        draft = StaticCall("WithEquipment", draft, nextEquipment);
        ShowInspect(null);
    }

    void SetIcon()
    {
        if (previewImage != null)
            previewImage.sprite = preview?.Sprite;
    }

    void PrepareMagazine()
    {
        var magazine = (Magazine)Call(editorData, "Create", MagazineId);
        Check(magazine.Owner == null && magazine.CurrentAddress == null && magazine.MaxCount == 30 && magazine.Cartridges.Count == 0,
            "native 30-round magazine stays empty in the detached probe");
        var nativePresets = context.Session.MagBuildsStorage.Presets.ToArray();
        Logger.LogInfo("Phase 4.1 read-only session preset count " + nativePresets.Length);
        var nativePreset = new MagPreset(new MongoID(Guid.NewGuid().ToString("N").Substring(0, 24)), "Research copy");
        var pso = ((Ammo)Call(editorData, "Create", Pso)).AmmoTemplate;
        var luger = ((Ammo)Call(editorData, "Create", Luger)).AmmoTemplate;
        nativePreset.SetCaliber(pso.Caliber);
        nativePreset.TopCount = 1;
        nativePreset.BottomCount = 1;
        nativePreset.SetItem(luger, 1, 0);
        nativePreset.SetItem(pso, 2, 1);
        nativePreset.SetItem(luger, 1, 2);
        nativePreset.SetItem(pso, 1, 4);
        var emptyStorage = new MagBuildsStorage(null, new List<MagPreset> { nativePreset });
        Check(emptyStorage.Presets.Single() == nativePreset && nativePreset.Items.Count == 5,
            "session-free storage can hold and enumerate native five-cell detached values");
        var loadOrder = nativePreset.GetMagTemplate(magazine)
            .SelectMany(group => Enumerable.Repeat(group.TemplateId.ToString(), group.Count)).ToArray();
        Check(loadOrder.Length == 30 && loadOrder[0] == Luger && loadOrder[1] == Pso &&
            loadOrder[2] == Pso && loadOrder[3] == Luger && loadOrder[29] == Pso && loadOrder[28] == Pso &&
            magazine.Cartridges.Count == 0, "native plan expands Bottom, Loop, Top and truncates the capacity-dependent last repetition");
        Logger.LogInfo("Phase 4.1 native plan loading prefix " + string.Join(",", loadOrder.Take(7)) +
            " and firing prefix " + string.Join(",", loadOrder.Reverse().Take(7)));
        var import = Activator.CreateInstance(addon.GetType("AmmoGraph.Client.MagazineImport", true),
            new object[] { MagazineId, magazine.MaxCount, Imported });
        draft = StaticCall("Import", StaticProperty("Empty"), import);
        originalDraft = draft;
        Check(ReadOrder(draft).SequenceEqual(Imported) && (int?)property(draft, "ImportedMagazineCapacity") == 30 &&
            Call(editorData, "MagazineIssue", draft) == null, "existing detached import retains capacity and exact partial mixed sequence");
        preview = ItemViewFactory.LoadItemIcon(magazine, 1, false);
    }

    void ShowMagazine(bool changed)
    {
        ShowFace("Magazine preset · virtual draft");
        Label(face, 24, 53, 485, 34, Name(MagazineId) + " · Capacity 30", 20);
        previewImage = Rect("detached magazine icon", face, 518, 47, 100, 91).gameObject.AddComponent<Image>();
        previewImage.raycastTarget = false;
        previewImage.preserveAspect = true;
        SetIcon();
        Label(face, 24, 92, 580, 30, "Loaded " + ReadOrder(draft).Length + " · first fired is on the left", 17);
        Label(face, 24, 128, 580, 60, string.Join("  →  ", ReadOrder(draft).Select(Name)), 16);
        if (changed)
        {
            Label(face, 24, 208, 580, 30, "Start: PSO  ·  Middle: Luger CCI, PSO  ·  End: Luger CCI", 16);
            primary = close;
            return;
        }
        primary = ActionButton(face, 24, 224, 584, "Choose middle cartridge", ShowAmmoChoices);
    }

    void ShowAmmoChoices()
    {
        ShowFace("Compatible ammunition · virtual draft");
        var options = ((IEnumerable)Call(editorData, "Cartridges", MagazineId)).Cast<object>();
        var luger = options.Single(item => (string)Field(item, "Id") == Luger);
        primary = ActionButton(face, 24, 90, 584, (string)Field(luger, "Name"), () =>
        {
            string selected = (string)Field(luger, "Id");
            var pattern = Activator.CreateInstance(addon.GetType("AmmoGraph.Client.MagazinePattern", true),
                new object[] { Groups(Pso), Groups(selected, Pso), Groups(Luger), 6 });
            draft = StaticCall("ApplyPattern", draft, pattern);
            Check(ReadOrder(draft).SequenceEqual(new[] { Pso, Luger, Pso, Luger, Pso, Luger }) &&
                Call(editorData, "MagazineIssue", draft) == null, "six-round pattern expands and validates independently of native loading");
            ShowMagazine(true);
        });
        CaptureThen("magazine-picker", () => Click(primary));
    }

    Array Groups(params string[] ids)
    {
        var result = Array.CreateInstance(groupType, ids.Length);
        for (int i = 0; i < ids.Length; i++)
            result.SetValue(Activator.CreateInstance(groupType, new object[] { ids[i], 1 }), i);
        return result;
    }

    void Quarantine(GameObject source, GameObject row, string label)
    {
        overlay = new GameObject("AmmoGraph native UI research " + label, typeof(RectTransform));
        overlay.SetActive(false);
        var canvas = overlay.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        overlay.AddComponent<GraphicRaycaster>();
        var scaler = overlay.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);

        var cover = Rect("owned modal shield", overlay.transform, 0, 0, 1280, 720).gameObject.AddComponent<Image>();
        var coverRect = cover.rectTransform;
        coverRect.anchorMin = Vector2.zero; coverRect.anchorMax = Vector2.one;
        coverRect.offsetMin = Vector2.zero; coverRect.offsetMax = Vector2.zero;
        cover.color = new Color(.035f, .05f, .055f, .72f);
        pending = CloneVisuals(source, overlay.transform);
        var shell = (RectTransform)pending.transform;
        shell.anchorMin = shell.anchorMax = new Vector2(.5f, .5f);
        shell.pivot = new Vector2(.5f, .5f);
        shell.sizeDelta = new Vector2(650, 422);
        shell.anchoredPosition = Vector2.zero;
        var graphicRow = CloneVisuals(row, shell);
        var rowRect = (RectTransform)graphicRow.transform;
        rowRect.anchorMin = rowRect.anchorMax = new Vector2(1f, 0f);
        rowRect.sizeDelta = new Vector2(53, 53);
        rowRect.anchoredPosition = new Vector2(-34, 28);
        Logger.LogInfo("Phase 4.1 " + label + " graphics " + pending.GetComponentsInChildren<Image>(true).Length +
            ", native frames with sprites " + pending.GetComponentsInChildren<Image>(true).Count(image => image.sprite != null));
    }

    static GameObject CloneVisuals(GameObject source, Transform host)
    {
        var result = Object.Instantiate(source, host, false);
        result.name = "passive " + source.name;
        if (result.activeInHierarchy)
            throw new InvalidOperationException("Native visual clone must be inactive before stripping");
        foreach (var component in result.GetComponentsInChildren<Component>(true))
        {
            if (component == null) continue;
            if (component is Scrollbar) component.gameObject.SetActive(false);
            if (!Visuals.Contains(component.GetType()))
                Object.Destroy(component);
            else if (component is Graphic graphic)
                graphic.raycastTarget = false;
        }
        result.SetActive(true);
        return result;
    }

    void ShowFace(string title)
    {
        if (!overlay.activeSelf)
        {
            Check(pending.GetComponentsInChildren<Component>(true).All(component => component != null && Visuals.Contains(component.GetType())),
                "native clone shed all controller, window and pointer scripts before activation");
            overlay.SetActive(true);
        }
        if (face != null) { face.gameObject.SetActive(false); Object.Destroy(face.gameObject); }
        var card = Rect(title, pending.transform, 10, 9, 630, 400);
        face = card;
        var panel = card.gameObject.AddComponent<Image>();
        panel.color = new Color(.075f, .095f, .10f, .985f);
        panel.raycastTarget = false;
        Label(face, 24, 8, 582, 36, title, 25).color = new Color(.82f, .75f, .48f);
        close = ActionButton(face, 582, 5, 40, "×", Cleanup);
    }

    TMP_Text Label(Transform scope, float x, float y, float width, float height, string value, float size)
    {
        var text = Rect(value, scope, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    Button ActionButton(Transform scope, float x, float y, float width, string label, Action action)
    {
        var row = Rect(label, scope, x, y, width, 36);
        var target = row.gameObject.AddComponent<Image>();
        target.color = new Color(.24f, .27f, .22f);
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = target;
        button.onClick.AddListener(() => action());
        Label(row, 10, 0, width - 20, 36, label, 17);
        return button;
    }

    static RectTransform Rect(string label, Transform parent, float x, float y, float width, float height)
    {
        var rect = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    static void Click(Button button)
    {
        if (button == null || !ExecuteEvents.Execute(button.gameObject,
            new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler))
            throw new InvalidOperationException("Owned popup interaction did not dispatch");
    }

    void CaptureThen(string image, Action action)
    {
        SetIcon();
        ScreenCapture.CaptureScreenshot("phase41-" + image + ".png");
        afterCapture = action;
    }

    void Cleanup()
    {
        if (overlay != null) { overlay.SetActive(false); Object.Destroy(overlay); }
        face = null; primary = null; close = null; preview = null; previewImage = null;
    }

    void CompareAudit()
    {
        var after = Audit();
        Check(baseline.All(pair => after[pair.Key] == pair.Value), "unchanged live " + string.Join(", ", baseline.Keys));
    }

    Dictionary<string, string> Audit()
    {
        var profile = context.Session.Profile;
        var items = profile.Inventory.GetPlayerItems().OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        var nativeHealth = Field(context, "_healthController") as IHealthController;
        var factory = Singleton<ItemFactory>.Instance;
        return new Dictionary<string, string>
        {
            ["item IDs, templates, addresses and stacks"] = Hash(items.Select(item => $"{item.Id}|{item.StringTemplateId}|{item.CurrentAddress}|{item.CurrentAddress?.Container.ParentItem?.Id}|{item.StackObjectsCount}")),
            ["item instance diffs and repair"] = Hash(items.Select(item => Json(factory.GetDiff(item)))),
            ["health"] = Hash(new[] { Json(profile.Health) }.Concat(nativeHealth == null ? Array.Empty<string>() :
                ((EBodyPart[])Enum.GetValues(typeof(EBodyPart))).Where(part => part.ToString() != "Common").Select(part =>
                    Json(nativeHealth.GetBodyPartHealth(part, false)) + nativeHealth.IsBodyPartDestroyed(part)))),
            ["skills"] = Hash(profile.Skills.Skills.Select(skill => skill.Id + "|" + skill.Current)),
            ["preset values"] = Hash(context.Session.MagBuildsStorage.Presets.Select(value => value.Id + "|" + value.Name + "|" +
                value.Caliber + "|" + value.TopCount + "|" + value.BottomCount + "|" +
                string.Join(",", value.Items.Select(item => item == null ? "-" : item.TemplateId + "/" + item.Count)))),
            ["registered item views, windows and current contexts"] = Hash(new[] { "_registeredViews", "_windows", "_currentItemContext", "_dragItemContext" }
                .Select(name => Field(context, name) is IEnumerable collection
                    ? string.Join(",", collection.Cast<object>().Select(item => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item)))
                    : Field(context, name)?.ToString()))
        };
    }

    string Json(object value) => (string)addon.GetType("AmmoGraph.Client.ClientJson", true).GetMethod("Write", Static)
        .Invoke(null, new[] { value });
    static string Hash(IEnumerable<string> values)
    {
        using (var sha = SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", values))));
    }

    object StaticProperty(string key) => contracts.GetProperty(key, Static).GetValue(null);
    object StaticCall(string name, params object[] args) => contracts.GetMethods(Static)
        .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(null, args);
    static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethods(Instance)
        .Single(method => method.Name == name && method.GetParameters().Length == args.Length &&
            method.GetParameters().Zip(args, (parameter, value) =>
                value == null || parameter.ParameterType.IsInstanceOfType(value)).All(matches => matches))
        .Invoke(owner, args);
    static object property(object owner, string key) => owner?.GetType().GetProperty(key, Instance)?.GetValue(owner);
    static object Field(object owner, string key) => owner.GetType().GetField(key, Instance).GetValue(owner);
    object EquipmentAt(object request, params string[] path) => StaticCall("At", property(request, "Equipment"), path);
    string Name(string id) => (string)Field(Call(editorData, "Describe", id), "Name");
    static string Template(object equipment) => (string)property(equipment, "Template");
    static string[] ReadOrder(object request) => ((IEnumerable<string>)property(request, "FiringOrder")).ToArray();

    void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        Logger.LogInfo("Phase 4.1 verified " + name);
    }

    void OnDisable() => Cleanup();
}
