using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using EFT.Builds;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Screens;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[BepInPlugin("com.acksberg.ammograph.client.tests.native-magazine", "AmmoGraph native magazine package probe", "1.0.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class NativeMagazineProbe : BaseUnityPlugin
{
    const string Addon = "com.acksberg.ammograph.client";
    const string Nine = "Caliber9x19PARA", Five = "Caliber545x39";
    const string Pso = "58864a4f2459770fcc257101", Luger = "5a3c16fe86f77452b62de32a";
    const string MP5 = "5926c3b286f774640d189b6b", Glock = "5a718da68dc32e000d46d264";
    const string Armor = "5c0e51be86f774598e797894", Rig = "5ab8dced86f774646209ec87";
    const string Helmet = "5aa7e276e5b5b000171d0647";
    const string Selector = "Simulator selector", MagazineSelector = "Simulator magazine selector";
    const string Confirmation = "AmmoGraph confirmation";
    static readonly string[] Slots = { "Headwear", "FaceCover", "TacticalVest", "ArmorVest", "Eyewear", "Magazine" };
    static readonly WaitForSecondsRealtime Frame = new WaitForSecondsRealtime(.32f);
    object app, state, view;
    object Game => Read(app, "Game");
    object Simulation => Read(state, "Simulation");
    object Draft => Read(Simulation, "Draft");
    object Pattern => Read(Draft, "NativePattern");
    object Native => Read(view, "Native");
    string Caliber => (string)Read(state, "SimulatorCaliber");
    string Magazine => (string)Read(Draft, "MagazineTemplate");
    string[] Order => ((IEnumerable<string>)Read(Draft, "FiringOrder")).ToArray();
    IEnumerable<object> Cells => ((IEnumerable)Read(Pattern, "Cells")).Cast<object>();
    RectTransform MagazinePanel => (RectTransform)GameObject.Find("Native Magazine Presets").transform;
    bool physical, multiple, modded, restore;

    void Start()
    {
        var args = Environment.GetCommandLineArgs();
        if (!args.Contains("-ammograph-phase49-package")) return;
        physical = args.Contains("-ammograph-phase49-physical");
        multiple = args.Contains("-ammograph-phase49-multiple");
        modded = args.Contains("-ammograph-phase49-modded");
        restore = args.Contains("-ammograph-phase49-restore");
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        yield return Until(() =>
        {
            app = Read(Chainloader.PluginInfos[Addon].Instance, "Application");
            state = Read(app, "State");
            return Read(Game, "Context")?.ToString() == "MainMenu" && Read(Read(app, "Reference"), "Status")?.ToString() == "Ready";
        }, "menu and dataset", 75);
        var liveBefore = LiveInventory();
        var presetBefore = LivePresets();
        if (!restore)
        {
            Write(Read(state, "Graph"), "Calibers", multiple ? new[] { Nine, Five } : new[] { Nine });
            Write(state, "SimulatorCaliber", null);
            Navigate(null);
        }
        else
        {
            Check(Caliber == Nine && Magazine == Glock && Order.Length == (modded ? 37 : 21), "workspace restored the chosen caliber and capacity");
            Navigate(Draft);
        }
        yield return Until(() =>
        {
            var plugin = Chainloader.PluginInfos[Addon].Instance;
            view = Read(Read(Field(plugin, "character"), "View"), "Editor");
            return GameObject.Find("Item Headwear") != null && GameObject.Find("Native selector cell") != null;
        }, "packaged simulator layout", 30);
        Check(Read(Draft, "HitZone") as string == "RibcageUp", "editor left the selected reference zone intact");
        if (restore)
        {
            Check((int)Read(Pattern, "TopCount") == 2 && (int)Read(Pattern, "BottomCount") == 1 && Cells.ElementAt(3) == null,
                "workspace restored the original nullable cells and partition");
            ScreenCapture.CaptureScreenshot("phase49-restored.png");
            yield return Frame;
            if (physical) yield return InspectHover();
            ToggleInventory();
            yield return Until(() => GameObject.Find("AmmoGraph Character view") == null, "restored menu teardown");
            Logger.LogInfo("Phase 4.4.9 restored native pattern, capacity and firing order");
            Logger.LogInfo("Phase 4.4.9 exact package checks passed");
            yield break;
        }
        var expected = multiple ? Five : Nine;
        Check(Caliber == expected && Magazine == Eligible(expected).First(), "graph preference automatically selected the first eligible magazine");
        Logger.LogInfo("Phase 4.4.9 initial " + (multiple ? "multiple" : "single") + " graph caliber passed");
        var tiles = Slots.Select(Tile).ToArray();
        var stripe = tiles[0].GetComponent<Image>().sprite;
        Check(stripe != null && tiles.All(tile => tile.GetComponent<Image>().sprite == stripe), "all six cards borrow the same striped background");
        var arrowSprite = Arrow(tiles[0]).sprite;
        Check(arrowSprite != null && tiles.All(tile => Arrow(tile).sprite == arrowSprite && !Open(tile)), "all six idle headers share the horizontal arrow");
        ScreenCapture.CaptureScreenshot("phase49-idle.png");
        yield return Frame;

        if (physical)
        {
            Move("move", Header(Tile("ArmorVest")));
            yield return Until(() => Header(Tile("ArmorVest")).Find("Selected slot header").gameObject.activeSelf, "physical header hover");
            Check(!Open(Tile("ArmorVest")), "hover keeps the right-facing arrow");
            ScreenCapture.CaptureScreenshot("phase49-hover.png");
            yield return Frame;
            Move("click", Tile("FaceCover"));
            yield return Until(() => Open(Tile("FaceCover")), "physical Face Cover selector");
            Move("click", Tile("ArmorVest"));
            yield return Until(() => Open(Tile("ArmorVest")) && !Open(Tile("FaceCover")), "physical direct selector switch");
            yield return Frame;
            CheckAnchor(GameObject.Find(Selector).transform.Find("Popup panel"), Tile("ArmorVest").parent);
            ScreenCapture.CaptureScreenshot("phase49-anchored.png");
            yield return Frame;
            Move("click", Tile("ArmorVest"));
            yield return Until(() => GameObject.Find(Selector) == null, "physical same-card toggle");
            foreach (var slot in Slots)
            {
                Move("click", Tile(slot));
                yield return Until(() => Open(Tile(slot)), "physical open " + slot);
                Check(Arrow(Tile(slot)).sprite == arrowSprite, "open arrow uses the same artwork");
                Move("click", Tile(slot));
                yield return Until(() => !Open(Tile(slot)), "physical close " + slot);
            }
            Logger.LogInfo("Phase 4.4.9 physical anchor, direct switch, hover, and six open/close headers passed");
        }
        Check((bool)Call(view, "SelectEquipment", new[] { "Headwear" }, Helmet), "virtual helmet fixture");
        yield return Until(() => Tile("Headwear").GetComponentsInChildren<Image>().Any(image => image.name == "Configured artwork" && image.sprite != null),
            "configured helmet artwork");
        var thumbnail = Tile("Headwear").GetComponentsInChildren<Image>().Single(image => image.name == "Configured artwork");
        var sprite = thumbnail.sprite;
        if (physical) Move("double", Tile("Headwear"));
        else Call(view, "Inspect", (object)new[] { "Headwear" });
        yield return Until(() => GameObject.Find("Native Inspect") != null, "helmet Inspect");
        var head = ((IEnumerable)Read(Draft, "Equipment")).Cast<object>().Single();
        var insert = ((IEnumerable)Read(head, "Children")).Cast<object>().First(piece => Read(piece, "MaxDurability") is float);
        var durability = (float)Read(insert, "MaxDurability");
        Call(view, "SetCondition", new[] { "Headwear", (string)Read(insert, "Slot") }, durability - 1f, durability);
        yield return Frame;
        Check(thumbnail != null && thumbnail.sprite == sprite, "durability edit retained the live art");
        Call(view, "CloseModal");
        if (physical)
        {
            Move("right", Tile("Headwear"));
            yield return Until(() => GameObject.Find("Virtual equipment actions") != null, "physical context menu");
            Call(view, "CloseModal");
            Move("delete", Tile("Headwear"));
            yield return Until(() => !((IEnumerable)Read(Draft, "Equipment")).Cast<object>().Any(), "physical hover plus Delete");
            Logger.LogInfo("Phase 4.4.9 physical Inspect, context menu and Hover + Delete passed");
        }
        Check((bool)Call(view, "SelectEquipment", new[] { "ArmorVest" }, Armor), "virtual armor fixture");
        var before = Draft;
        Check(!(bool)Call(view, "SelectEquipment", new[] { "TacticalVest" }, Rig), "native equipment conflict");
        var popup = GameObject.Find(Confirmation);
        var text = popup.GetComponentsInChildren<TMP_Text>().Single(label => label.text.StartsWith("Adding"));
        Check(text.text.StartsWith("Adding \"") && text.text.Count(ch => ch == '"') == 8 &&
            ((RectTransform)popup.transform.Find("Popup panel")).rect.height < 210 &&
            popup.GetComponentInChildren<ScrollRect>() == null, "compact quoted confirmation");
        ScreenCapture.CaptureScreenshot("phase49-conflict.png");
        yield return Frame;
        Click(popup.transform, "Cancel");
        Check(ReferenceEquals(before, Draft), "equipment conflict cancellation kept the draft");
        Call(view, "SelectCaliber", Five);
        Call(view, "SelectCaliber", Nine);
        Check(GameObject.Find(Confirmation) == null && Caliber == Nine && Magazine == Eligible(Nine).First() && Order.Length == 0,
            "caliber switch immediately chose the first eligible magazine");
        var same = Draft;
        Call(view, "SelectCaliber", Nine);
        Check(ReferenceEquals(same, Draft), "reselecting active caliber retained the draft");
        Call(view, "SetMagazine", MP5);
        yield return Frame;

        var gameGraph = Read(state, "Graph");
        Write(gameGraph, "ExcludedMagazines", Eligible(Nine));
        Call(view, "RefreshSettings");
        yield return Frame;
        Check(Eligible(Nine).Length == 0 && MagazinePanel.GetComponentsInChildren<TMP_Text>().Any(label =>
            label.text.StartsWith("No compatible magazine available")), "fully excluded caliber displayed an actionable state");
        Call(view, "OpenCalibers", (RectTransform)GameObject.Find("Simulator caliber").transform);
        Check(GameObject.Find(MagazineSelector) != null && GameObject.Find(MagazineSelector).GetComponentsInChildren<TMP_Text>()
            .All(label => !label.text.Contains("9x19") && !label.text.Contains("9×19")), "excluded caliber is absent from the picker");
        Call(view, "CloseModal");
        Write(gameGraph, "ExcludedMagazines", Array.Empty<string>());
        Call(view, "RefreshSettings");
        yield return Frame;

        var panel = MagazinePanel;
        var cells = panel.GetComponentsInChildren<Button>().Where(button => button.name == "Native selector cell").ToArray();
        Check(cells.Length == 5 && cells.All(button => button.interactable) && panel.GetComponentsInChildren<TMP_InputField>().Length == 0 &&
            panel.GetComponentsInChildren<TMP_Text>().All(label => !new[] { "Reset", "Loose sequence", "Magazine exclusions", "Exact groups", "Pattern", "Edit extended loading order" }.Contains(label.text)),
            "exactly five enabled cells and no additional editor or global clearing control");
        Check(InvalidRows() == 3 && Order.Length == 0, "empty repeating section highlighted without a firing order");
        ScreenCapture.CaptureScreenshot("phase49-invalid.png");
        yield return Frame;
        yield return PickCell(2, Pso);
        yield return Frame;
        Check(InvalidRows() == 0 && Order.Length == 30 && Order.All(round => round == Pso), "selecting one repeating cartridge fills the stock magazine");
        ScreenCapture.CaptureScreenshot("phase49-valid.png");
        yield return Frame;
        yield return PickCell(3, Luger);
        yield return Frame;
        Click(Cell(3), "Native move up");
        yield return Frame;
        Check(Read(Cells.ElementAt(2), "Template") as string == Luger && Read(Cells.ElementAt(3), "Template") as string == Pso,
            "arrow inside Repeating swaps the two visually adjacent cells");
        Click(Cell(2), "Native move down");
        yield return Frame;
        Click(Cell(1), "Native move up");
        yield return Frame;
        Check((int)Read(Pattern, "TopCount") == 2 && (int)Read(Pattern, "BottomCount") == 1 &&
            Read(Cells.ElementAt(1), "Template") as string == Pso && Read(Cells.ElementAt(2), "Template") as string == Luger,
            "arrow changes the native partition and retains the remaining displayed row order");
        ScreenCapture.CaptureScreenshot("phase49-boundaries.png");
        yield return Frame;
        Click(Cell(2), "Native move down");
        yield return Frame;
        Check((int)Read(Pattern, "BottomCount") == 2 && Order.Length == 30, "bottom grew while one repeating cell remained");
        yield return PickCell(2, null);
        yield return Frame;
        Check(Order.Length == 0 && Cells.ElementAt(2) == null && Read(Cells.ElementAt(1), "Template") as string == Luger && InvalidRows() == 1,
            "clearing one cell retained its neighbor and invalidated the order");

        Click(MagazinePanel, "Preset button");
        yield return Frame;
        var beforePreset = Draft;
        var presets = GameObject.Find("Simulator preset selection");
        Check(presets != null && GameObject.Find("Native close preset icon").GetComponent<Image>().sprite.name == "PresetListCloseNormal",
            "preset dropdown uses the directional native icon");
        Check(presets.GetComponentsInChildren<TMP_Text>().All(label => label.text != "Off-caliber fixture"), "presets filter the native caliber");
        Click(presets.transform, "Magazine choice Asymmetric fixture");
        yield return Frame;
        Check(ReferenceEquals(beforePreset, Draft) && GameObject.Find("Native open preset icon").GetComponent<Image>().sprite.name == "PresetListOpenNormal",
            "preset preview preserved the draft and returned the button to closed artwork");
        Click(GameObject.Find(Confirmation).transform, "Confirm");
        yield return Frame;
        var source = ItemUiContext.Instance.Session.MagBuildsStorage.Presets.Single(value => value.Name == "Asymmetric fixture");
        CheckNativeOrder(source, MP5, 30);
        ScreenCapture.CaptureScreenshot("phase49-imported.png");
        yield return Frame;
        var retained = Pattern;
        Call(view, "SetMagazine", Glock);
        yield return Frame;
        Check(ReferenceEquals(retained, Pattern), "capacity change preserved the editable pattern");
        CheckNativeOrder(source, Glock, modded ? 37 : 21);
        Logger.LogInfo("Phase 4.4.9 native fixture matched stock 30 and " + (modded ? "modified 37" : "stock 21") + " cartridge expansions");

        var completed = Draft;
        Call(view, "SetPatternCount", 4, 500d);
        yield return Frame;
        int capacity = modded ? 37 : 21;
        Check(Order.Length == capacity && (int)Read(Cells.ElementAt(4), "Count") == 500 &&
            Order.Take(capacity - 2).All(round => round == "56d59d3ad2720bdb418b4577") &&
            Order.Skip(capacity - 2).All(round => round == Pso),
            "EFT truncates the oversized Top group after inserting the two Bottom cartridges");
        Call(view, "Commit", completed);
        var assembly = completed.GetType().Assembly;
        var import = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.MagazineImport"),
            new object[] { MP5, 30, new[] { Pso, Luger, Pso } });
        var nav = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.NavigationRequest"), import);
        Call(state, "Navigate", nav);
        yield return Frame;
        Check(Pattern == null && Order.SequenceEqual(new[] { Pso, Luger, Pso }), "legacy partial order survived editor reconstruction");
        Call(view, "Commit", completed);
        var save = (Task)Call(app, "SaveLocal");
        yield return Until(() => save.IsCompleted, "workspace saved");
        Check(!save.IsFaulted, "workspace save succeeded");
        ToggleInventory();
        yield return Until(() => GameObject.Find("AmmoGraph Character view") == null, "menu teardown");
        Check(liveBefore.SequenceEqual(LiveInventory()) && presetBefore.SequenceEqual(LivePresets()),
            "live inventory, stacks, durability and native presets were unchanged");
        Logger.LogInfo("Phase 4.4.9 exact package checks passed");
    }

    void CheckNativeOrder(MagPreset source, string template, int count)
    {
        var magazine = (Magazine)Call(Native, "Create", template);
        var oracle = source.GetMagTemplate(magazine).SelectMany(part => Enumerable.Repeat(part.TemplateId.ToString(), part.Count)).Reverse().ToArray();
        Check(magazine.Owner == null && magazine.Cartridges.Count == 0 && magazine.MaxCount == count, "native detached magazine capacity");
        Check(Order.SequenceEqual(oracle), $"native firing order (editor {Order.Length}, native {oracle.Length})");
        Check((int)Read(Pattern, "TopCount") == source.TopCount && (int)Read(Pattern, "BottomCount") == source.BottomCount &&
            Cells.Select(cell => (Read(cell, "Template") as string, Read(cell, "Count") as int?)).SequenceEqual(
                source.Items.Select(cell => (cell?.TemplateId.ToString(), (int?)cell?.Count))), "native partition and exact nullable cells");
    }

    void Navigate(object draft)
    {
        var assembly = state.GetType().Assembly;
        if (draft == null)
        {
            var equipment = Array.CreateInstance(assembly.GetType("AmmoGraph.Client.EquipmentSpec"), 0);
            var approach = Enum.Parse(assembly.GetType("AmmoGraph.Client.ImpactApproach"), "Front");
            draft = Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.SimulationRequest"),
                new[] { Array.Empty<string>(), equipment, "RibcageUp", approach, 100d, 12345, null });
        }
        Call(state, "Navigate", Activator.CreateInstance(assembly.GetType("AmmoGraph.Client.NavigationRequest"), new[] { null, draft }));
    }

    int InvalidRows() => MagazinePanel.GetComponentsInChildren<Image>().Count(image => image.name == "Invalid repeating background");
    string[] Eligible(string caliber) => ((IEnumerable)Call(view, "EligibleMagazines", caliber)).Cast<object>()
        .Select(item => (string)Field(item, "Id")).ToArray();
    static Transform Cell(int index) => GameObject.Find("Magazine cell " + index).transform;
    static Transform Tile(string slot) => GameObject.Find(slot == "Magazine" ? "Magazine artwork" : "Item " + slot).transform;
    static Transform Header(Transform tile) => tile.parent.Find("Slot header");
    static Image Arrow(Transform tile) => Header(tile).GetComponentsInChildren<Image>().Single(image => image.name == "Native integrated chevron");
    static bool Open(Transform tile) => Mathf.Abs(Mathf.DeltaAngle(Arrow(tile).rectTransform.localEulerAngles.z, 180f)) < .1f;

    IEnumerator InspectHover()
    {
        var armor = ((IEnumerable)Read(Draft, "Equipment")).Cast<object>().Single(piece => (string)Read(piece, "Slot") == "ArmorVest");
        var insert = ((IEnumerable)Read(armor, "Children")).Cast<object>().First(piece => Read(piece, "MaxDurability") is float);
        Call(view, "Inspect", (object)new[] { "ArmorVest" });
        yield return Frame;
        var parent = GameObject.Find("Native Inspect").transform;
        Move("move", ArmorClass(parent));
        yield return Until(() => GameObject.Find("Protection tooltip") != null, "physical parent Inspect hover");
        Call(view, "Inspect", (object)new[] { "ArmorVest", (string)Read(insert, "Slot") });
        yield return Frame;
        var child = parent.parent.GetComponentsInChildren<Transform>().Single(control => control.name == "Native Inspect" && control != parent);
        Check(GameObject.Find("Protection tooltip") == null && parent.gameObject.activeInHierarchy, "child Inspect clears the parent's tooltip and retains both windows");
        Move("move", ArmorClass(child));
        yield return Until(() => GameObject.Find("Protection tooltip") != null, "physical child Inspect hover");
        ScreenCapture.CaptureScreenshot("phase49-inspect-hover.png");
        yield return Frame;
        Click(child, "Close");
        Check(GameObject.Find("Protection tooltip") == null && parent.gameObject.activeInHierarchy, "closing child dismissed only its tooltip and window");
        Click(parent, "Close");
        Logger.LogInfo("Phase 4.4.9 parent and child Inspect physical hover ownership passed");
    }

    static Transform ArmorClass(Transform window) => window.GetComponentsInChildren<Transform>()
        .First(control => control.name.Equals("Native characteristic Armor Class", StringComparison.OrdinalIgnoreCase));
    static void CheckAnchor(Transform popup, Transform owner)
    {
        Canvas.ForceUpdateCanvases();
        var a = new Vector3[4];
        var b = new Vector3[4];
        ((RectTransform)popup).GetWorldCorners(a);
        ((RectTransform)owner).GetWorldCorners(b);
        var topLeft = RectTransformUtility.WorldToScreenPoint(null, a[1]);
        var topRight = RectTransformUtility.WorldToScreenPoint(null, b[2]);
        var delta = topLeft - topRight;
        Check(Mathf.Abs(delta.y) < 3f && delta.x > 0 && delta.x < 15f,
            "the selector starts beside the owning card and aligns with its header (offset " + delta + ")");
    }

    IEnumerator PickCell(int index, string template)
    {
        Click(Cell(index), "Native selector cell");
        var popup = GameObject.Find(MagazineSelector);
        if (template != null) popup.GetComponentInChildren<TMP_InputField>().text = template;
        Button choice = null;
        yield return Until(() => (choice = popup.GetComponentsInChildren<Button>().FirstOrDefault(item => template != null
            ? item.name == "Magazine choice " + template : item.name.StartsWith("Magazine choice ") && item.interactable)) != null,
            "eligible magazine cell choice");
        choice.onClick.Invoke();
    }

    void Move(string command, Transform target)
    {
        var rect = (RectTransform)target;
        var point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        Logger.LogInfo(string.Format("PHASE49_INPUT {0} {1:F0} {2:F0}", command, point.x, Screen.height - point.y));
    }

    static void ToggleInventory() => Resources.FindObjectsOfTypeAll<MenuTaskBar>().First(menu => menu.isActiveAndEnabled)
        .TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);

    static string[] LiveInventory() => ItemUiContext.Instance.Session.Profile.Inventory.GetPlayerItems()
        .OrderBy(item => item.Id, StringComparer.Ordinal).Select(item =>
        {
            var repair = item.GetItemComponent<RepairableComponent>();
            return $"{item.Id}|{item.StringTemplateId}|{item.CurrentAddress}|{item.CurrentAddress?.Container.ParentItem?.Id}|" +
                $"{item.StackObjectsCount}|{repair?.Durability}|{repair?.MaxDurability}|{repair?.TemplateDurability}";
        }).ToArray();

    static string[] LivePresets() => ItemUiContext.Instance.Session.MagBuildsStorage.Presets
        .OrderBy(preset => preset.Id.ToString(), StringComparer.Ordinal).Select(preset =>
            $"{preset.Id}|{preset.Name}|{preset.Caliber}|{preset.TopCount}|{preset.BottomCount}|" +
            string.Join(",", preset.Items.Select(cell => cell == null ? "" : $"{cell.TemplateId}:{cell.Count}"))).ToArray();
    static void Click(Transform root, string caption)
    {
        Check(root != null, caption + " has an owning window");
        root.GetComponentsInChildren<Button>().First(button => button.name == caption ||
            button.GetComponentInChildren<TMP_Text>()?.text == caption).onClick.Invoke();
    }
    static IEnumerator Until(Func<bool> ready, string assertion, float limit = 7)
    {
        var deadline = Time.unscaledTime + limit;
        while (!ready() && Time.unscaledTime < deadline) yield return null;
        Check(ready(), assertion);
    }
    static void Check(bool success, string assertion)
    {
        if (!success) throw new InvalidOperationException("Phase 4.4.9 failed: " + assertion);
    }

    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object Read(object value, string name) => value?.GetType().GetProperty(name, Members)?.GetValue(value);
    static object Field(object value, string name) => value?.GetType().GetField(name, Members)?.GetValue(value);
    static void Write(object value, string name, object data) => value.GetType().GetProperty(name, Members).SetValue(value, data);
    static object Call(object value, string name, params object[] args) =>
        value.GetType().GetMethod(name, Members).Invoke(value, args);
}
