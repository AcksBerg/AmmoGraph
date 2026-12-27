using EFT.Ballistics;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using BepInEx.Configuration;
using System.Reflection;
using AmmoGraph.Client;
using BepInEx;
using Comfort.Common;
using BepInEx.Bootstrap;
using EFT;
using EFT.UI;
using EFT.InventoryLogic;
using Newtonsoft.Json.Linq;
using EFT.UI.Screens;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.acksberg.ammograph.native-compatibility.probe", "AmmoGraph Native Compatibility Probe", "1.0.0")]
[BepInDependency(ClientPlugin.PluginGuid)]
public sealed class NativeCompatibilityProbe : BaseUnityPlugin
{
    const BindingFlags Members =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    ClientPlugin client;
    bool started;
    static NativeCompatibilityProbe active;
    Harmony hook;

    void Awake()
    {
        active = this;
        hook = new Harmony("com.acksberg.ammograph.native-compatibility.probe.menu");
        var show =
            typeof(MenuScreen).GetMethods(Members).Single(m => m.Name == "Show" && m.GetParameters().Length == 3);
        hook.Patch(show, postfix: new HarmonyMethod(
                             AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(NativeMenuShown))));
        Logger.LogInfo("COMPATIBILITY native menu observation armed");
    }

    static void NativeMenuShown(MenuScreen __instance)
    {
        var probe = active;
        if (probe.started)
            return;
        probe.started = true;
        probe.Logger.LogInfo("COMPATIBILITY native menu shown active=" + __instance.isActiveAndEnabled +
                             " controller=" + EftScreenManager.Instance.CurrentScreenController?.GetType().Name);
        probe.hook.UnpatchSelf();
        UnityEngine.Application.runInBackground = true;
        MonoBehaviourSingleton<PreloaderUI>.Instance.StartCoroutine(probe.Run());
    }

    IEnumerator Run()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(Check());
        while (stack.Count > 0)
        {
            var top = stack.Peek();
            bool more = false;
            Exception failure = null;
            try
            {
                more = top.MoveNext();
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (failure != null)
            {
                Logger.LogError("COMPATIBILITY FAILED " + failure);
                break;
            }
            if (!more)
            {
                stack.Pop();
                continue;
            }
            if (top.Current is IEnumerator nested)
                stack.Push(nested);
            else
                yield return top.Current;
        }
        // Normal in-game Exit if possible; the external supervisor also has a hard deadline.
        if (Menu() == null && FindObjectOfType<MenuTaskBar>() != null)
        {
            Select(EMenuType.MainMenu);
            float deadline = Time.realtimeSinceStartup + 10;
            while (Menu() == null && Time.realtimeSinceStartup < deadline)
                yield return null;
        }
        if (Menu() == null)
            yield break;
        Menu().Click(EMenuType.Exit);
        yield return Until(() => FindObjectOfType<MessageWindow>() != null, "exit confirmation", 8);
        ((DefaultUIButton)Read(FindObjectOfType<MessageWindow>(), "_acceptButton")).OnClick.Invoke();
    }

    static int ownedCreates, ownedDestroys, flightObservers, durabilityObservers;
    static int fault;
    static bool IsOwned(PlayerBody.SlotView slot)
    {
        var body = Read(slot, "_playerBody") as PlayerBody;
        if (body == null)
            return false;
        var ownership = typeof(ClientPlugin).Assembly.GetType("AmmoGraph.Client.ReferenceSlotOwnership");
        var active = (IEnumerable)ownership.GetField("Active", Members).GetValue(null);
        return active.Cast<object>().Any(o => ReferenceEquals(((PlayerModelLoader)Read(o, "loader")).PlayerBody, body));
    }
    static void ObserveCreate(PlayerBody.SlotView __instance)
    {
        if (IsOwned(__instance))
            ownedCreates++;
    }
    static void ObserveDestroy(PlayerBody.SlotView __instance)
    {
        if (IsOwned(__instance))
            ownedDestroys++;
    }
    static bool InterruptCreate(PlayerBody.SlotView __instance)
    {
        if (fault != 1 || !IsOwned(__instance))
            return true;
        fault = 0;
        return false;
    }
    static bool InterruptDestroy(PlayerBody.SlotView __instance)
    {
        if (fault != 2 || !IsOwned(__instance) || __instance.Model == null)
            return true;
        fault = 0;
        return false;
    }
    static void BeforeThrowAfterDestroy(PlayerBody.SlotView __instance, out bool __state)
    {
        __state = IsOwned(__instance) && __instance.Model != null;
    }
    static void ThrowAfterDestroy(PlayerBody.SlotView __instance, bool __state)
    {
        if (fault != 3 || !__state || __instance.Model != null)
            return;
        fault = 0;
        throw new InvalidOperationException("synthetic post-return failure");
    }
    static void ObserveFlight()
    {
        flightObservers++;
    }
    static bool InterruptSlotLoad(PlayerBody.SlotView __instance, Item __0, ref System.Threading.Tasks.Task __result)
    {
        if (fault != 4 || __0 == null || !IsOwned(__instance))
            return true;
        fault = 0;
        __result = System.Threading.Tasks.Task.CompletedTask;
        return false;
    }
    static bool ReplaceResource() => false;
    static void AdjustDurability(ref float __0)
    {
        durabilityObservers++;
        __0 *= .5f;
    }
    static void ObserveGeometry() {}

    IEnumerator Check()
    {
        yield return Until(() => Menu() != null, "main menu", 120);
        client = (ClientPlugin)Chainloader.PluginInfos[ClientPlugin.PluginGuid].Instance;
        yield return Until(() => Read(client, "admission") != null && FindObjectOfType<MenuTaskBar>() != null,
                           "admission and native navigation", 25);
        yield return new WaitForSecondsRealtime(3f);
        client.Config.Bind("Ballistics Simulator", "Simulation runs", 10).Value = 10;
        var assembly = typeof(ClientPlugin).Assembly;
        var foreign = new Harmony("unfamiliar.fixture.mod");
        var create = AccessTools.Method(typeof(PlayerBody.SlotView), "CreateAndParent");
        var destroy = AccessTools.Method(typeof(PlayerBody.SlotView), "DestroyCurrentModel");
        foreign.Patch(
            create,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ObserveCreate))),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ObserveCreate))));
        foreign.Patch(
            destroy,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ObserveDestroy))),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ObserveDestroy))));
        var flight = AccessTools.DeclaredMethod(typeof(TrajectoryCalculatorHistory), "get_Withdraw");
        foreign.Patch(flight, prefix: new HarmonyMethod(
                                  AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ObserveFlight))));
        var geometrySetup =
            AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetupHitColliders), Type.EmptyTypes);
        foreign.Patch(geometrySetup, postfix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                                   nameof(ObserveGeometry))));
        try
        {
            Select(EMenuType.Player);
            yield return Until(HasTab, "Character tab", 30);
            yield return new WaitForEndOfFrame();
            CheckManualTabRow();
            yield return RepairForeignTab();
            var liveInventory = LiveInventory();
            var livePresets = LivePresets();
            var liveSkills = LiveSkills();
            var liveHealth = LiveHealth();
            var tabs = Read(client, "character");
            Call(tabs, "Activate");
            var view = Read(tabs, "View");
            yield return Until(() => Equals(Read(view, "HasCatalog"), true), "reference dataset", 55);
            CheckTabCaption((Tab)Read(tabs, "AmmoTab"), "selected");
            string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            Require(client.Application.Reference.Catalog.Data.ServerVersion == version,
                    "packaged client and server product version " + version);
            var simulator = Enum.Parse(assembly.GetType("AmmoGraph.Client.TabGraphMode"), "Simulator");
            var graph = Enum.Parse(assembly.GetType("AmmoGraph.Client.TabGraphMode"), "Graph");
            Call(view, "Show", simulator);
            yield return Until(() => Read(Read(view, "Editor"), "Native") != null, "native editor", 25);
            var editor = Read(view, "Editor");
            var native = Read(editor, "Native");
            var helmet = (EquipmentSpec)Call(native, "Default", "Headwear", "5d5e9c74a4b9364855191c40");
            var armor = (EquipmentSpec)Call(native, "Default", "ArmorVest", "5c0e51be86f774598e797894");
            var kit = new[] { helmet, armor };
            yield return Configure(editor, kit, "6709133fa532466d5403fb7c", "5d6e6772a4b936088465b17c",
                                   "5d6e68c4a4b9361b93413f79", 50);
            yield return Until(() => Ready(editor), "preview with unfamiliar slot observers", 60);
            var preview = Read(editor, "characterPreview");
            var model = Read(preview, "model");
            var ownership = Read(model, "slotsOwned");
            var ledger = (IDictionary)Read(ownership, "checkedOut");
            Require(ledger.Count == 2 && ownedCreates >= 4,
                    "native model checkouts and foreign callbacks observed ledger=" + ledger.Count +
                        " creates=" + ownedCreates);
            SelectTorso(editor);
            yield return Until(() => Read(editor, "Coverage") != null, "effective coverage", 20);
            var catalog = Read(Read(preview, "geometry"), "Catalog");
            Logger.LogInfo("COMPATIBILITY effective geometry=" + Read(catalog, "EffectiveRevision") +
                           " compound=" + Read(catalog, "HasCompoundGeometry"));
            CheckSchema(assembly);

            var service = client.Application.State.Simulation;
            Require(service.Start(), "native simulation starts with foreign resource observer");
            yield return Until(() => !service.Running, "native simulation terminal", 75);
            Require(service.LastAttempt?.Status == SimulationStatus.Completed && service.LastAttempt.Runs.Count == 10,
                    "ten native trials with unfamiliar resource observer " + service.IssueDetail);
            Require(flightObservers > 0, "foreign flight observer ran");
            // Exercise a separately patched numerical input against a deliberately armored native body zone.
            var durability = AccessTools.DeclaredMethod(typeof(ArmorComponent), "ApplyDurabilityDamage",
                                                        new[] { typeof(float), typeof(List<ArmorComponent>) });
            foreign.Patch(durability, prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                                   nameof(AdjustDurability))));
            service.SetDraft(new SimulationRequest(Enumerable.Repeat("5e023d48186a883be655e551", 3), kit, "RibcageUp"));
            Require(service.Start(), "armored simulation with foreign damage adjustment starts");
            yield return Until(() => !service.Running, "armored simulation terminal", 65);
            Require(service.LastAttempt?.Status == SimulationStatus.Completed && service.LastAttempt.Runs.Count == 10 &&
                        durabilityObservers > 0,
                    "effective damage input patch executed on owned armor, calls=" + durabilityObservers +
                        " issue=" + service.IssueDetail);
            Call(editor, "ShowResults", false);
            yield return Until(() => Ready(editor), "preview after simulation", 35);
            preview = Read(editor, "characterPreview");
            model = Read(preview, "model");
            ownership = Read(model, "slotsOwned");
            ledger = (IDictionary)Read(ownership, "checkedOut");
            var replacement = (EquipmentSpec)Call(native, "Default", "Headwear", "5a154d5cfcdbcb001a3b00da");
            yield return Configure(editor, new[] { replacement, armor }, "6709133fa532466d5403fb7c",
                                   "5d6e6772a4b936088465b17c", "5d6e68c4a4b9361b93413f79", 50);
            yield return Until(() => Ready(editor), "replaced equipment", 35);
            Require(ledger.Count == 2 && ownedDestroys > 0, "replacement retired preceding models");
            Call(view, "Show", graph);
            yield return Until(() => Equals(Read(preview, "OwnsScene"), false), "normal preview scene retired", 30);
            Require(ledger.Count == 0 && Equals(Read(preview, "DependencyLeases"), 0),
                    "normal checkout ledger and dependency lease empty");
            Require(Harmony.GetPatchInfo(create).Owners.Contains(foreign.Id) &&
                        Harmony.GetPatchInfo(destroy).Owners.Contains(foreign.Id),
                    "foreign registrations preserved");
            Require(!Harmony.GetPatchInfo(create).Owners.Contains("com.acksberg.ammograph.reference-target-slot"),
                    "own slot lease released");
            // Negative controls use a separate independent patch owner. No genuine mod is modified.
            var adverse = new Harmony("unfamiliar.fixture.interruption");
            try
            {
                adverse.Patch(create, prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                                   nameof(InterruptCreate))));
                fault = 1;
                Call(view, "Show", simulator);
                editor = Read(view, "Editor");
                yield return Until(() => Equals(Read(editor, "referenceUnavailable"), true),
                                   "skipped handoff diagnosed", 40);
                Require(fault == 0 && ((string)Read(editor, "referenceUnavailableReason")).Contains("CreateAndParent"),
                        "actual handoff failure reported");
                Call(view, "Show", graph);
                yield return Until(
                    () => Equals(ReadStatic(assembly.GetType("AmmoGraph.Client.ReferenceTargetPreview"), "CanOpen"),
                                 true),
                    "failed checkout retirement", 30);
                adverse.UnpatchSelf();
                Call(view, "Show", simulator);
                editor = Read(view, "Editor");
                yield return Until(() => Ready(editor), "preview recovered after actual handoff failure", 40);
                preview = Read(editor, "characterPreview");
                ownership = Read(Read(preview, "model"), "slotsOwned");
                ledger = (IDictionary)Read(ownership, "checkedOut");
                adverse.Patch(destroy, prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                                    nameof(InterruptDestroy))));
                fault = 2;
                Call(view, "Show", graph);
                yield return Until(() => Equals(Read(preview, "OwnsScene"), false), "interrupted native return retired",
                                   35);
                Require(fault == 0 && ledger.Count == 0 && Equals(Read(preview, "DependencyLeases"), 0) &&
                            (int)Read(ownership, "CompletedReturns") >= 1,
                        "skipped return recovered exactly once");
                adverse.UnpatchSelf();
                Call(view, "Show", simulator);
                editor = Read(view, "Editor");
                yield return Until(() => Ready(editor), "preview after return recovery", 40);
                preview = Read(editor, "characterPreview");
                ownership = Read(Read(preview, "model"), "slotsOwned");
                ledger = (IDictionary)Read(ownership, "checkedOut");
                adverse.Patch(destroy,
                              prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                           nameof(BeforeThrowAfterDestroy))),
                              postfix: new HarmonyMethod(
                                  AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(ThrowAfterDestroy))));
                fault = 3;
                Call(view, "Show", graph);
                yield return Until(() => Equals(Read(preview, "OwnsScene"), false), "post-return failure retirement",
                                   35);
                Require(fault == 0 && ledger.Count == 0 && Equals(Read(preview, "DependencyLeases"), 0),
                        "post-return failure did not double-return models");
                adverse.UnpatchSelf();
                var loadSlot =
                    AccessTools.Method(typeof(PlayerBody.SlotView), "CreateItemAsync", new[] { typeof(Item) });
                var skipLoad =
                    new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe), nameof(InterruptSlotLoad))) {
                        priority = Priority.First,
                        before = Harmony.GetPatchInfo(loadSlot)?.Owners.ToArray() ?? Array.Empty<string>()
                    };
                adverse.Patch(loadSlot, prefix: skipLoad);
                fault = 4;
                Call(view, "Show", simulator);
                editor = Read(view, "Editor");
                yield return Until(() => Equals(Read(editor, "referenceUnavailable"), true),
                                   "completion without model diagnosed", 40);
                Require(fault == 0 && ((string)Read(editor, "referenceUnavailableReason"))
                                          .Contains("CreateItemAsync completed without an owned model"),
                        "missing configured model reported as an actual failure");
                Call(view, "Show", graph);
                yield return Until(
                    () => Equals(ReadStatic(assembly.GetType("AmmoGraph.Client.ReferenceTargetPreview"), "CanOpen"),
                                 true),
                    "missing model failure retired", 30);
                adverse.UnpatchSelf();
                adverse.Patch(flight, prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeCompatibilityProbe),
                                                                                   nameof(ReplaceResource))));
                Require(service.Start(), "unsafe resource replacement request starts validation");
                yield return Until(() => !service.Running, "unsafe resource replacement terminal", 15);
                Require(service.LastAttempt?.Status == SimulationStatus.Unsupported &&
                            service.IssueDetail.Contains("private flight resource"),
                        "private resource replacement still guarded");
            }
            finally
            {
                adverse.UnpatchSelf();
                fault = 0;
            }
            Require(liveInventory.SequenceEqual(LiveInventory()), "real inventory unchanged");
            Require(livePresets.SequenceEqual(LivePresets()), "native presets unchanged");
            Require(liveSkills.SequenceEqual(LiveSkills()), "live skills unchanged");
            Require(JToken.DeepEquals(liveHealth, LiveHealth()), "live health unchanged excluding native update time");
            Select(EMenuType.MainMenu);
            yield return Until(() => Menu() != null && !client.enabled, "Character retirement", 30);
            Logger.LogInfo("COMPATIBILITY AUDIT COMPLETE");
        }
        finally
        {
            foreign.UnpatchSelf();
        }
    }
    void CheckSchema(Assembly addon)
    {
        var type = addon.GetType("AmmoGraph.Client.PlateOverhaulLayout");
        var create = type.GetConstructor(Members, null, new[] { typeof(Assembly) }, null);
        var fake = typeof(PlatesOverhaul.Shapes.PlateShapeStore).Assembly;
        var key = EArmorPlateCollider.Plate_Granit_SAPI_chest;
        var box = new PlatesOverhaul.Shapes.BoxShape { position = new[] { 0f, 0f, 0f }, rotation = new[] { 0f, 0f, 0f },
                                                       size = new[] { .1f, .2f, .02f } };
        PlatesOverhaul.Shapes.PlateShapeStore.Shapes[key] =
            new PlatesOverhaul.Shapes.PlateShape { boxes = new List<PlatesOverhaul.Shapes.BoxShape> { box },
                                                   removeVanillaChildren = true };
        var first = create.Invoke(new object[] { fake });
        box.size[0] = .12f;
        var second = create.Invoke(new object[] { fake });
        Require((string)Read(first, "Revision") != (string)Read(second, "Revision"),
                "unfamiliar shape assembly accepted and effective geometry revision changes");
        box.size[0] = float.NaN;
        bool invalid = false;
        try
        {
            create.Invoke(new object[] { fake });
        }
        catch (TargetInvocationException ex)
        {
            invalid = ex.InnerException.Message.Contains("vector is invalid");
        }
        Require(invalid, "malformed shape data rejected for actual invalid geometry");
        PlatesOverhaul.Shapes.PlateShapeStore.Shapes.Clear();
    }
    sealed class ForeignTabController : ITabController
    {
        public int Shows;
        public void Show()
        {
            Shows++;
        }
        public System.Threading.Tasks.Task<bool> TryHide() => System.Threading.Tasks.Task.FromResult(true);
    }
    void CheckManualTabRow()
    {
        var tabs = Read(client, "character");
        var screen = (InventoryScreen)Read(tabs, "Screen");
        var own = (Tab)Read(tabs, "AmmoTab");
        var row = screen._tabDictionary.Values.Where(tab => tab.gameObject.activeInHierarchy &&
            tab.transform.parent == own.transform.parent).ToArray();
        if (row.Any(tab => tab.GetComponent<TabElement>()?.enabled == true)) return;

        var visible = row.Select(tab => (RectTransform)tab.transform).ToArray();
        Require(visible.All(rect => rect.rect.width > 0), "manually sized Character tabs retain positive widths");
        Require(visible.Zip(visible.Skip(1), (left, right) =>
            right.anchoredPosition.x - left.anchoredPosition.x > left.rect.width / 2).All(distinct => distinct),
            "manually positioned Character tabs have distinct click centers");
        var clone = (RectTransform)own.transform;
        var back = (RectTransform)screen._backButton.transform;
        var edge = back.TransformPoint(new Vector3(back.rect.xMin, 0));
        Require(clone.TransformPoint(new Vector3(clone.rect.xMax, 0)).x <= edge.x + .05f,
            "AmmoGraph leaves the native Back button free");
        CheckTabCaption(own, "inactive");
    }

    void CheckTabCaption(Tab tab, string state)
    {
        var labels = tab.GetComponentsInChildren<TMPro.TMP_Text>().Where(t => t.isActiveAndEnabled &&
            t.text == "AmmoGraph").ToArray();
        Require(labels.Length > 0 && labels.All(t => t.textInfo.lineCount == 1 && !t.isTextTruncated &&
            (!t.enableAutoSizing || Mathf.Approximately(t.fontSize, t.fontSizeMax))),
            "AmmoGraph caption uses the full template font on one line when " + state);
    }

    IEnumerator RepairForeignTab()
    {
        var tabs = Read(client, "character");
        var screen = (InventoryScreen)Read(tabs, "Screen");
        var group = (TabGroup)Read(tabs, "group");
        var old = (Tab)Read(tabs, "AmmoTab");
        var mapField = AccessTools.Field(typeof(InventoryScreen), "_tabDictionary");
        var groupField = AccessTools.Field(typeof(TabGroup), "_tabs");
        var map = ((IReadOnlyDictionary<EInventoryTab, Tab>)mapField.GetValue(screen))
                      .Where(p => p.Value != old)
                      .ToDictionary(p => p.Key, p => p.Value);
        var clone =
            UnityEngine.Object.Instantiate(map[EInventoryTab.Gear], map[EInventoryTab.Gear].transform.parent, false);
        clone.gameObject.name = "Unfamiliar tab fixture";
        var foreignController = new ForeignTabController();
        clone.Init(foreignController);
        clone.Deselect();
        var foreignKey = (EInventoryTab)9991;
        map.Add(foreignKey, clone);
        mapField.SetValue(screen, map);
        groupField.SetValue(group, ((Tab[])groupField.GetValue(group)).Where(t => t != old).ToArray());
        yield return Until(() => !HasTab(), "temporary foreign tab collection mismatch observed", 10);
        var handler = (Action<Tab, bool>)Delegate.CreateDelegate(
            typeof(Action<Tab, bool>), group, AccessTools.Method(typeof(TabGroup), "SelectionChangedHandler"));
        clone.OnSelectionChanged += handler;
        var element = clone.GetComponent<TabElement>();
        var layout = clone.transform.parent.GetComponent<TabSizeController>();
        var elements = (List<TabElement>)Read(layout, "_tabs");
        element.OrderNumber = elements.Select(e => e.OrderNumber).DefaultIfEmpty(-1).Max() + 1;
        elements.Add(element);
        groupField.SetValue(group, map.Values.ToArray());
        yield return Until(HasTab, "retry after foreign tab collection stabilizes", 15);
        var current = (IReadOnlyDictionary<EInventoryTab, Tab>)mapField.GetValue(screen);
        Require(current[foreignKey] == clone && ReferenceEquals(Read(clone, "Controller"), foreignController),
                "foreign tab and controller retained");
        Require(current.Values.SequenceEqual((Tab[])groupField.GetValue(group)),
                "native dictionary and group selection indexes aligned");
        // Remove only the test-owned tab, retaining every native and AmmoGraph registration.
        clone.OnSelectionChanged -= handler;
        elements.Remove(element);
        mapField.SetValue(screen, current.Where(p => p.Key != foreignKey).ToDictionary(p => p.Key, p => p.Value));
        groupField.SetValue(group, ((Tab[])groupField.GetValue(group)).Where(t => t != clone).ToArray());
        clone.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(clone);
        yield return null;
    }
    bool Ready(object editor)
    {
        var preview = Read(editor, "characterPreview");
        if (Read(preview, "Issue") is string issue)
            throw new InvalidOperationException(issue);
        if (Equals(Read(editor, "referenceUnavailable"), true))
            throw new InvalidOperationException((string)Read(editor, "referenceUnavailableReason"));
        return Equals(Read(preview, "Ready"), true);
    }

    IEnumerator Configure(object editor, EquipmentSpec[] equipment, string magazine, string first, string second,
                          int pelletPercent)
    {
        var native = Read(editor, "Native");
        var ammo = client.Application.Reference.Catalog.Data.Ammunition.First(row => row.TemplateId == first &&
                                                                                     row.Variant != "pellet");
        var pattern = new NativeMagazinePattern(
            new CartridgeGroup[] { null, null, new CartridgeGroup(second, 1), new CartridgeGroup(first, 1), null }, 1,
            1);
        string caliber = ammo.CaliberId.Split(':')[0];
        var expand = typeof(ClientPlugin)
                         .Assembly.GetType("AmmoGraph.Client.NativeMagazinePresetImport")
                         .GetMethod("Expand", Members);
        var loaded = (MagazineImport)expand.Invoke(null, new object[] { native, magazine, caliber, pattern });
        typeof(ApplicationState).GetProperty("SimulatorCaliber", Members).SetValue(client.Application.State, caliber);
        Call(editor, "Commit",
             new SimulationRequest(loaded.FiringOrder, equipment, "RibcageUp", ImpactApproach.Front, pelletPercent,
                                   12345, magazine, null, loaded.Capacity, pattern));
        Logger.LogInfo("COMPATIBILITY configured " + magazine + " " + loaded.FiringOrder.Count +
                       " rounds, roots=" + equipment.Length);
        yield return new WaitForSecondsRealtime(1.5f);
    }

    void SelectTorso(object editor)
    {
        var service = client.Application.State.Simulation;
        foreach (float y in new[] { .79f, .77f, .75f, .73f, .71f, .69f, .67f, .65f, .63f, .61f, .59f })
        {
            SelectPoint(editor, .5f, y);
            if (service.Draft.PreciseTarget != null && service.Draft.HitZone == "RibcageUp")
                break;
        }
        Require(service.Draft.PreciseTarget != null, "native precise point");
        Logger.LogInfo("COMPATIBILITY hit zone " + service.Draft.HitZone);
    }

    static void SelectPoint(object editor, float x, float y)
    {
        var image = (RawImage)Read(editor, "referenceImage");
        var rect = image.rectTransform.rect;
        Vector2 position = RectTransformUtility.WorldToScreenPoint(
            null,
            image.rectTransform.TransformPoint(new Vector2(rect.xMin + rect.width * x, rect.yMin + rect.height * y)));
        var pointer = new PointerEventData(EventSystem.current) {
            position = position, pressPosition = position, button = PointerEventData.InputButton.Left, clickCount = 1,
            pointerCurrentRaycast = new RaycastResult { gameObject = image.gameObject }
        };
        Call(editor, "SelectReferenceCharacter", pointer);
    }

    static string[] LiveInventory() => ItemUiContext.Instance.Session.Profile.Inventory.GetPlayerItems()
                                           .OrderBy(item => item.Id, StringComparer.Ordinal)
                                           .Select(item =>
                                                   {
                                                       var repair = item.GetItemComponent<RepairableComponent>();
                                                       return item.Id + ":" + item.StringTemplateId + ":" +
                                                              item.CurrentAddress + ":" + item.StackObjectsCount + ":" +
                                                              repair?.Durability + ":" + repair?.MaxDurability;
                                                   })
                                           .ToArray();

    static string[] LivePresets() =>
        ItemUiContext.Instance.Session.MagBuildsStorage.Presets
            .Select(preset => preset.Id + ":" + preset.TopCount + ":" + preset.BottomCount + ":" +
                              string.Join(",", preset.Items.Select(
                                                   entry => entry == null ? "" : entry.TemplateId + "=" + entry.Count)))
            .ToArray();

    static string[] LiveSkills() =>
        ItemUiContext.Instance.Session.Profile.Skills.Skills.Select(skill => skill.Id + ":" + skill.Current).ToArray();

    static JToken LiveHealth()
    {
        var value = Read(ItemUiContext.Instance.Session.Profile, "Health");
        if (value == null)
            return JValue.CreateNull();
        var token = JToken.FromObject(value);
        if (token is JObject obj)
            obj.Remove("UpdateTime");
        return token;
    }

    bool HasTab() => client.enabled && Read(Read(client, "character"), "AmmoTab") is Tab tab && tab != null;
    void Require(bool expected, string message)
    {
        if (!expected)
            throw new InvalidOperationException(message);
        Logger.LogInfo("COMPATIBILITY PASS " + message);
    }
    IEnumerator Until(Func<bool> ready, string message, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!ready())
        {
            if (Time.realtimeSinceStartup >= deadline)
                throw new TimeoutException(message);
            yield return null;
        }
        Require(true, message);
    }
    static MenuScreen Menu()
    {
        UIScreen screen;
        return EftScreenManager.Instance.TryGetScreen(EEftScreenType.MainMenu, out screen) &&
                       screen is MenuScreen menu && menu.isActiveAndEnabled
                   ? menu
                   : null;
    }
    void Select(EMenuType type)
    {
        var taskbar = FindObjectOfType<MenuTaskBar>();
        var buttons = (Dictionary<EMenuType, AnimatedToggle>)Read(taskbar, "_toggleButtons");
        buttons[type].onValueChanged.Invoke(true);
    }
    static object Read(object instance, string name)
    {
        if (instance == null)
            return null;
        var type = instance.GetType();
        var property = type.GetProperty(name, Members);
        if (property != null)
            return property.GetValue(instance);
        return type.GetField(name, Members)?.GetValue(instance);
    }
    static object ReadStatic(Type type, string name) => type.GetProperty(name, Members).GetValue(null);
    static object Call(object instance, string name,
                       params object[] args) => instance.GetType()
                                                    .GetMethods(Members)
                                                    .Single(m => m.Name == name &&
                                                                 m.GetParameters().Length == args.Length)
                                                    .Invoke(instance, args);
}

namespace PlatesOverhaul.Shapes
{
public sealed class BoxShape
{
    public float[] position, rotation, size;
}
public sealed class PlateShape
{
    public List<BoxShape> boxes;
    public bool removeVanillaChildren;
}
public sealed class BodyPartShape
{
    public List<BoxShape> boxes;
}
public static class PlateShapeStore
{
    public static Dictionary<EArmorPlateCollider, PlateShape> Shapes { get; } =
        new Dictionary<EArmorPlateCollider, PlateShape>();
    public static Dictionary<EBodyPartColliderType, BodyPartShape> BodyPartShapes { get; } =
        new Dictionary<EBodyPartColliderType, BodyPartShape>();
}
public static class CustomPlates
{
    public static ValueTuple<EArmorPlateCollider, EArmorPlateCollider>[] Clones =
        Array.Empty<ValueTuple<EArmorPlateCollider, EArmorPlateCollider>>();
}
}
