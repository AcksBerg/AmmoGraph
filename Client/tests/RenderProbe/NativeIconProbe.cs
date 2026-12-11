using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Screens;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.acksberg.ammograph.client.tests.icons", "AmmoGraph disposable icon probe", "0.1.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class NativeIconProbe : BaseUnityPlugin
{
    const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    bool started;
    int thread;
    static PropertyInfo busy;
    static int overlappingRequests;

    void Update()
    {
        if (started || !Environment.GetCommandLineArgs().Contains("-ammograph-icon-probe") ||
            !Chainloader.PluginInfos.TryGetValue("com.acksberg.ammograph.client", out var addon)) return;
        if (Environment.GetCommandLineArgs().Contains("-ammograph-icon-after-ui"))
        {
            if (!Chainloader.PluginInfos.TryGetValue("com.acksberg.ammograph.client.tests.package", out var ui)) return;
            if ((int)ui.Instance.GetType().GetField("stage", Internal).GetValue(ui.Instance) != -1) return;
        }
        if (Environment.GetCommandLineArgs().Contains("-ammograph-icon-after-protection"))
        {
            var diagnostic = addon.Instance.GetType().GetField("protection", Internal).GetValue(addon.Instance);
            if (diagnostic == null || (int)diagnostic.GetType().GetField("step", Internal).GetValue(diagnostic) != -1) return;
        }
        var app = Read(addon.Instance, "Application");
        if (Read(Read(app, "Game"), "Context")?.ToString() != "MainMenu") return;
        started = true;
        thread = Thread.CurrentThread.ManagedThreadId;
        Run(app);
    }

    async void Run(object app)
    {
        try
        {
            var audit = app.GetType().Assembly.GetType("AmmoGraph.Client.EditorUiDiagnostic")?.GetMethod("Audit", Static);
            var before = audit?.Invoke(null, null) as System.Collections.Generic.Dictionary<string, string>;
            var cameraPrefab = Resources.Load<Camera>("IconCamera");
            Logger.LogInfo("47 icon camera components " + string.Join(",",
                cameraPrefab.GetComponentsInChildren<Component>(true).Select(component => component?.GetType().FullName ?? "(missing)")));
            var catalog = app.GetType().GetMethod("GetEditorData", Internal).Invoke(app, null);
            var art = app.GetType().Assembly.GetType("AmmoGraph.Client.NativeItemArt", true);
            if (Environment.GetCommandLineArgs().Contains("-ammograph-icon-screen-overlap"))
            {
                await ObserveNativeScreens(art, catalog);
                return;
            }
            foreach (var fixture in new[]
            {
                (Name: "tc2002", Slot: "Headwear", Template: "5d5e9c74a4b9364855191c40", Replace: (string)null),
                (Name: "tc2002-shroud", Slot: "Headwear", Template: "5d5e9c74a4b9364855191c40", Replace: "5a16b8a9fcdbcb00165aa6ca"),
                (Name: "tc2002-top", Slot: (string)null, Template: "657f8b94f92cd718b70154ff", Replace: (string)null),
                (Name: "tc2002-nape", Slot: (string)null, Template: "657f8b43f92cd718b70154fb", Replace: (string)null),
                (Name: "altyn", Slot: "Headwear", Template: "5aa7e276e5b5b000171d0647", Replace: (string)null),
                (Name: "altyn-visor", Slot: "Headwear", Template: "5aa7e276e5b5b000171d0647", Replace: "5aa7e373e5b5b000137b76f0"),
                (Name: "eclipse", Slot: "TacticalVest", Template: "628dc750b910320f4c27a732", Replace: (string)null),
                (Name: "eclipse-plate", Slot: "TacticalVest", Template: "628dc750b910320f4c27a732", Replace: "656fa99800d62bcd2e024088"),
                (Name: "tactec", Slot: "TacticalVest", Template: "5b44cad286f77402a54ae7e5", Replace: (string)null),
                (Name: "termite", Slot: (string)null, Template: "656fa99800d62bcd2e024088", Replace: (string)null),
                (Name: "face-cover", Slot: "FaceCover", Template: "5ab8f4ff86f77431c60d91ba", Replace: (string)null),
                (Name: "eyewear", Slot: "Eyewear", Template: "5c0d32fcd174af02a1659c75", Replace: (string)null),
                (Name: "body-armor", Slot: "ArmorVest", Template: "5c0e51be86f774598e797894", Replace: (string)null),
                (Name: "soft-armor-front", Slot: (string)null, Template: "6572f1ca4c8d903cc60c874e", Replace: (string)null),
                (Name: "ammo", Slot: (string)null, Template: "58864a4f2459770fcc257101", Replace: (string)null),
                (Name: "magazine", Slot: (string)null, Template: "5926c3b286f774640d189b6b", Replace: (string)null),
                (Name: "magazine-loaded", Slot: (string)null, Template: "5926c3b286f774640d189b6b", Replace: (string)null),
                (Name: "modded-belt", Slot: (string)null, Template: "6761b213607f9a6f79017aef", Replace: (string)null)
            })
            {
                try
                {
                    var item = OwnedRenderProbe.Detached(catalog, fixture.Slot, fixture.Template, fixture.Replace,
                        fixture.Name == "tc2002-shroud" ? "mod_nvg" : null);
                    if (fixture.Name == "magazine-loaded")
                    {
                        var magazine = (Magazine)item;
                        var cartridge = OwnedRenderProbe.Detached(catalog, null, "58864a4f2459770fcc257101", null);
                        if (magazine.Owner != null || cartridge.Owner != null || magazine.Cartridges.Count != 0)
                            throw new InvalidOperationException("The loaded-magazine fixture requires two detached items");
                        magazine.Cartridges.Add(cartridge, false);
                        if (magazine.Cartridges.Count != 1)
                            throw new InvalidOperationException("The detached magazine did not accept the test cartridge");
                    }
                    await Observe(art, item, fixture.Name);
                }
                catch (Exception issue) { Logger.LogError($"47 icon {fixture.Name} {issue.GetBaseException()}"); }
            }

            var helmet = OwnedRenderProbe.Detached(catalog, "Headwear", "5d5e9c74a4b9364855191c40", null);
            using (var cancellation = new CancellationTokenSource())
            {
                var pending = Acquire(art, helmet, cancellation.Token);
                cancellation.Cancel();
                try
                {
                    await pending;
                    (Read(pending, "Result") as IDisposable)?.Dispose();
                    Logger.LogError("47 icon pending cancellation did not interrupt a cold checkout");
                }
                catch (OperationCanceledException) { Logger.LogInfo("47 icon pending cancellation observed " + Counts(art)); }
            }
            var afterRender = app.GetType().Assembly.GetType("AmmoGraph.Client.NativeIconCapture", true)
                .GetProperty("AfterRender", Static);
            if (afterRender != null)
            {
                afterRender.SetValue(null, (Action)(() => throw new InvalidOperationException("phase47 controlled capture fault")));
                try
                {
                    var pending = Acquire(art, helmet, CancellationToken.None);
                    await pending;
                    (Read(pending, "Result") as IDisposable)?.Dispose();
                    Logger.LogError("47 icon controlled fault did not reach capture");
                }
                catch (InvalidOperationException failure) when (failure.Message == "phase47 controlled capture fault")
                {
                    Logger.LogInfo("47 icon controlled capture fault observed " + Counts(art));
                }
                finally { afterRender.SetValue(null, null); }
            }
            if (Environment.GetCommandLineArgs().Contains("-ammograph-icon-warm-control"))
            {
                var plate = OwnedRenderProbe.Detached(catalog, null, "656fa99800d62bcd2e024088", null);
                await ObserveNativeOverlap(art, helmet, plate);
            }
            if (before != null)
            {
                var after = (System.Collections.Generic.Dictionary<string, string>)audit.Invoke(null, null);
                var differences = before.Keys.Where(key => !after.TryGetValue(key, out string value) || value != before[key]).ToArray();
                if (differences.Length != 0)
                    throw new InvalidOperationException("The live menu audit changed: " + string.Join(", ", differences));
                Logger.LogInfo("47 icon live menu audit matched inventory, addresses, stacks, durability, health and skills");
            }
        }
        catch (Exception issue) { Logger.LogError("47 icon probe failed " + issue); }
        finally { Logger.LogInfo("47 icon probe complete"); }
    }

    async Task ObserveNativeScreens(Type art, object catalog)
    {
        var target = typeof(ItemViewFactory).GetMethod("LoadItemIcon", new[] { typeof(Item), typeof(int), typeof(bool) });
        var harmony = new Harmony("com.acksberg.ammograph.client.tests.icons.screens");
        busy = art.GetProperty("Busy", Static);
        try
        {
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(NativeIconProbe), nameof(CountNativeRequest)));
            var taskbar = Resources.FindObjectsOfTypeAll<MenuTaskBar>().First(bar => bar.isActiveAndEnabled);
            await ObserveScreen(art, catalog, "Gear", () => taskbar.TranslateCommand(ECommand.ToggleInventory),
                () => EftScreenManager.Instance.CurrentScreenController?.ScreenType == EEftScreenType.Inventory);
            taskbar.TranslateCommand(ECommand.ToggleInventory);
            await WaitFor(() => EftScreenManager.Instance.CurrentScreenController?.ScreenType == EEftScreenType.MainMenu);
            var menu = Resources.FindObjectsOfTypeAll<MenuScreen>().First(screen => screen.isActiveAndEnabled);
            var tradeButton = typeof(MenuScreen).GetField("_tradeButton", Internal | BindingFlags.Public)?.GetValue(menu) as DefaultUIButton;
            if (tradeButton == null) throw new InvalidOperationException("The native Trading button is unavailable");
            await ObserveScreen(art, catalog, "Trader", tradeButton.OnClick.Invoke,
                () => EftScreenManager.Instance.CurrentScreenController?.ScreenType == EEftScreenType.Trader ||
                    EftScreenManager.Instance.CurrentScreenController?.ScreenType == EEftScreenType.Traders);
        }
        finally
        {
            harmony.Unpatch(target, HarmonyPatchType.Prefix, harmony.Id);
            busy = null;
        }
    }

    async Task ObserveScreen(Type art, object catalog, string label, Action open, Func<bool> active)
    {
        overlappingRequests = 0;
        int completed = 0;
        var timer = Stopwatch.StartNew();
        string[] fixtures = { "5d5e9c74a4b9364855191c40", "5aa7e276e5b5b000171d0647", "628dc750b910320f4c27a732" };
        for (int attempt = 0; attempt < 18 && (!active() || overlappingRequests == 0 || completed == 0); attempt++)
        {
            var item = OwnedRenderProbe.Detached(catalog, null, fixtures[attempt % fixtures.Length], null);
            var acquisition = Acquire(art, item, CancellationToken.None);
            if (attempt == 0) open();
            await acquisition;
            using (var result = Read(acquisition, "Result") as IDisposable)
                if (result != null) completed++;
        }
        Logger.LogInfo($"47 icon screen {label} active={active()} nativeRequestsWhileAcquiring={overlappingRequests} " +
            $"completedAddonRequests={completed} ms={timer.ElapsedMilliseconds} " + Counts(art));
        if (!active() || overlappingRequests == 0 || completed == 0)
            throw new InvalidOperationException("No verified concurrent icon requests on " + label);
    }

    static async Task WaitFor(Func<bool> condition)
    {
        var timer = Stopwatch.StartNew();
        while (!condition())
        {
            if (timer.ElapsedMilliseconds > 7000) throw new TimeoutException("The native menu did not open");
            await Task.Yield();
        }
    }

    static void CountNativeRequest()
    {
        if ((bool)(busy?.GetValue(null) ?? false)) overlappingRequests++;
    }

    async Task ObserveNativeOverlap(Type art, Item cold, Item nativeItem)
    {
        // Only the disposable probe asks EFT's ordinary icon service to warm its own cache.
        // The addon request uses a different asset while that native operation is pending.
        var native = ItemViewFactory.LoadItemIcon(nativeItem);
        var acquisition = Acquire(art, cold, CancellationToken.None);
        Logger.LogInfo($"47 icon overlap nativePending={native.Sprite == null} addonPending={!acquisition.IsCompleted}");
        await acquisition;
        using (var scoped = Read(acquisition, "Result") as IDisposable)
            if (scoped == null) throw new InvalidOperationException("The overlapping addon request did not complete");

        var timer = Stopwatch.StartNew();
        while (native.Sprite == null && timer.ElapsedMilliseconds < 8000) await Task.Yield();
        if (native.Sprite == null) throw new InvalidOperationException("The ordinary native icon did not complete");
        var borrowed = Acquire(art, nativeItem, CancellationToken.None);
        await borrowed;
        using (var result = Read(borrowed, "Result") as IDisposable)
        {
            var sprite = result?.GetType().GetField("Sprite", Internal).GetValue(result);
            if (!ReferenceEquals(sprite, native.Sprite))
                throw new InvalidOperationException("The addon did not borrow the ready native memory-cache sprite");
        }
        bool onDisk = Singleton<ItemIconCreator>.Instance.TryGetIconPath(IconsHash.GetItemHash(nativeItem), out string path);
        Logger.LogInfo($"47 icon overlap complete nativeBorrowedAlive={native.Sprite != null} nativeDiskIndexed={onDisk} " + Counts(art));
    }

    async Task Observe(Type art, Item item, string name)
    {
        int hash = IconsHash.GetItemHash(item);
        var creator = Singleton<ItemIconCreator>.Instance;
        ItemIcon cached;
        string path;
        bool memory = creator.TryGetCachedIcon(hash, out cached) && cached?.Sprite != null;
        bool disk = creator.TryGetIconPath(hash, out path);
        var ambient = RenderSettings.ambientLight;
        bool fog = RenderSettings.fog;
        float budget = QualitySettings.streamingMipmapsMemoryBudget;
        var active = RenderTexture.active;
        var start = Stopwatch.StartNew();
        var pending = Acquire(art, item, CancellationToken.None);
        await pending;
        if (thread != Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException("Unity thread changed");
        long elapsed = start.ElapsedMilliseconds;
        using (var result = Read(pending, "Result") as IDisposable)
        {
            var sprite = result?.GetType().GetField("Sprite", Internal).GetValue(result) as Sprite;
            bool owned = result?.GetType().GetField("Texture", Internal).GetValue(result) is Texture2D;
            if (name == "modded-belt" && Environment.GetCommandLineArgs().Contains("-ammograph-icon-missing-bundle"))
            {
                if (sprite != null) throw new InvalidOperationException("The missing bundle returned substitute artwork");
                Logger.LogInfo("47 icon missing visible bundle returned no sprite " + Counts(art));
            }
            Logger.LogInfo($"47 icon {name} hash={hash} memory={memory} disk={disk} result={sprite != null} generated={owned} " +
                $"ms={elapsed} ambientRestored={ambient == RenderSettings.ambientLight} fogRestored={fog == RenderSettings.fog} targetRestored={active == RenderTexture.active} streamingBudgetRestored={budget == QualitySettings.streamingMipmapsMemoryBudget} " +
                Counts(art));
            if (owned && sprite != null)
            {
                Save(name, "scoped", sprite);
                if (Environment.GetCommandLineArgs().Contains("-ammograph-icon-native-control"))
                {
                    // This deliberately exercises the stock no-save entry in a disposable menu.
                    // These controls are limited to assets which had no authored override.
                    start.Restart();
                    var native = await ItemViewFactory.GetItemSpriteAsync(item);
                    if (native != null)
                    {
                        Save(name, "native", native);
                        var a = sprite.texture.GetPixels32();
                        var b = native.texture.GetPixels32();
                        int changed = a.Zip(b, (left, right) => left.Equals(right) ? 0 : 1).Sum();
                        int union = 0, visible = 0, nativeVisible = 0;
                        double difference = 0;
                        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                        {
                            if (a[i].a > 32) visible++;
                            if (b[i].a > 32) nativeVisible++;
                            if (a[i].a <= 32 && b[i].a <= 32) continue;
                            union++;
                            difference += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) +
                                Math.Abs(a[i].b - b[i].b) + Math.Abs(a[i].a - b[i].a);
                        }
                        double mean = union == 0 ? double.PositiveInfinity : difference / (4 * union);
                        Logger.LogInfo($"47 icon {name} native ms={start.ElapsedMilliseconds} pixelsDifferent={changed}/{a.Length} sizesMatch={a.Length == b.Length} " +
                            $"visibleRgbaMeanError={mean:F3} streamingBudgetRestored={budget == QualitySettings.streamingMipmapsMemoryBudget} " +
                            $"diskIndexed={creator.TryGetIconPath(hash, out path)}");
                        Destroy(native.texture);
                        Destroy(native);
                        if (a.Length != b.Length || nativeVisible < 50 || Math.Abs(visible - nativeVisible) > .035 * nativeVisible || mean > 6)
                            throw new InvalidOperationException("The scoped icon deviated from the native reference");
                    }
                }
            }
        }
    }

    void Save(string fixture, string variant, Sprite sprite)
    {
        var texture = sprite.texture;
        var pixels = texture.GetPixels32();
        Logger.LogInfo($"47 icon {fixture} {variant} dimensions={texture.width}x{texture.height} visible={pixels.Count(pixel => pixel.a > 32)}");
        File.WriteAllBytes(Path.Combine(Application.dataPath, $"phase47-{fixture}-{variant}.png"), ImageConversion.EncodeToPNG(texture));
    }

    static Task Acquire(Type type, Item item, CancellationToken token) =>
        (Task)type.GetMethod("Acquire", Static).Invoke(null, new object[] { IconsHash.GetItemHash(item), (Func<Item>)(() => item), token });

    static string Counts(Type art) =>
        $"busy={art.GetProperty("Busy", Static).GetValue(null)} leases={art.GetProperty("AssetLeases", Static).GetValue(null)} models={art.GetProperty("Models", Static).GetValue(null)}";

    static object Read(object value, string name) =>
        value?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
}
