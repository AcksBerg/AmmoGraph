using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EFT.UI;
using EFT.UI.Screens;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class CharacterTabs : IDisposable
    {
        const string PatchOwner = "com.acksberg.ammograph.client.character";
        internal const EInventoryTab Identity = (EInventoryTab)0x41474D4F;
        internal const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static readonly FieldInfo ScreenGroup = typeof(InventoryScreen).GetField("_tabs", Instance);
        internal static readonly FieldInfo GroupTabs = typeof(TabGroup).GetField("_tabs", Instance);
        static readonly MethodInfo SelectionHandler = AccessTools.Method(typeof(TabGroup), "SelectionChangedHandler", new[] { typeof(Tab), typeof(bool) });
        static readonly MethodInfo SetLastTab = typeof(InventoryScreen.InventoryScreenController).GetProperty("LastSelectedTab", Instance)?.GetSetMethod(true);
        static readonly FieldInfo SizeElements = typeof(TabSizeController).GetField("_tabs", Instance);
        static readonly MethodInfo SizeLayout = AccessTools.Method(typeof(TabSizeController), "UpdateLayout", Type.EmptyTypes);
        static readonly FieldInfo ElementOrder = typeof(TabElement).GetField("OrderNumber", Instance);
        static CharacterTabs installed;

        readonly ConditionalWeakTable<TabGroup, object> readyGroups = new ConditionalWeakTable<TabGroup, object>();
        readonly ClientApplication application;
        readonly Action<string> log;
        readonly Harmony harmony = new Harmony(PatchOwner);
        InventoryScreen screen;
        InventoryScreen rejectedScreen;
        TabGroup rejectedGroup;
        InventoryScreen.InventoryScreenController controller;
        TabGroup group;
        TabLease lease;
        TabOverflow overflow;
        CharacterTabArtwork artwork;
        AmmoGraphView view;
        RectTransform ownedPanel;
        Tab[] previousTabs;
        Tab previousLastVisible;
        int previousIndex = -1;
        bool loadingNavigation, detaching, disposed;
        internal AmmoGraphView View => view;
        internal TabGraphMode Mode { get; set; }
        internal bool IsSelected => view != null && view.Active;
        internal bool Attached => lease != null;
        internal bool HasOverflow => overflow != null && overflow.HasOverflow;
        internal Tab AmmoTab => lease?.Tab;
        internal InventoryScreen Screen => screen;

        internal CharacterTabs(ClientApplication application, Action<string> log)
        {
            this.application = application;
            this.log = log;
            if (ScreenGroup == null || GroupTabs == null || SelectionHandler == null || SetLastTab == null ||
                SizeElements == null || SizeLayout == null || ElementOrder == null || installed != null)
                throw new NotSupportedException("Character tab signatures did not match the installed EFT assembly");
            var close = AccessTools.Method(typeof(InventoryScreen), nameof(InventoryScreen.Close), Type.EmptyTypes);
            if (close == null) throw new NotSupportedException("InventoryScreen.Close was unavailable");
            var show = AccessTools.Method(typeof(InventoryScreen), "ShowWithTab", new[] { typeof(EInventoryTab), typeof(bool) });
            if (show == null || show.ReturnType != typeof(IEnumerator))
                throw new NotSupportedException("InventoryScreen.ShowWithTab was unavailable");
            long patchStart = System.Diagnostics.Stopwatch.GetTimestamp();
            RuntimeDiagnostics.Current?.Event("Character Harmony install begin owner=" + PatchOwner);
            try
            {
                harmony.Patch(show, postfix: new HarmonyMethod(typeof(CharacterTabs), nameof(ObserveShow)));
                harmony.Patch(close, prefix: new HarmonyMethod(typeof(CharacterTabs), nameof(BeforeClose)),
                    postfix: new HarmonyMethod(typeof(CharacterTabs), nameof(AfterClose)));
                installed = this;
                RuntimeDiagnostics.Current?.Event("Character Harmony install end methods=2", RuntimeDiagnostics.Elapsed(patchStart));
            }
            catch
            {
                RuntimeDiagnostics.Current?.Event("Character Harmony install failed, rollback begin", RuntimeDiagnostics.Elapsed(patchStart));
                harmony.UnpatchSelf();
                RuntimeDiagnostics.Current?.Event("Character Harmony rollback end");
                throw;
            }
        }

        static void ObserveShow(InventoryScreen __instance, ref IEnumerator __result)
        {
            var owner = installed;
            if (owner == null || __result == null) return;
            var expected = (TabGroup)ScreenGroup.GetValue(__instance);
            if (expected != null)
                __result = owner.ObservePreparation(__instance, expected, __result);
        }

        IEnumerator ObservePreparation(InventoryScreen inventory, TabGroup expected, IEnumerator native)
        {
            try
            {
                while (native.MoveNext())
                    yield return native.Current;
                if (inventory != null && ReferenceEquals(expected, ScreenGroup.GetValue(inventory)))
                    readyGroups.GetValue(expected, _ => new object());
            }
            finally { (native as IDisposable)?.Dispose(); }
        }

        static void BeforeClose(InventoryScreen __instance)
        {
            // Game closure must proceed even if an addon resource fails to dispose.
            if (installed == null || !ReferenceEquals(installed.screen, __instance) || installed.detaching) return;
            try { installed.view?.Hide(); }
            catch (Exception error) { installed.log("AmmoGraph view closure: " + error); }
        }

        static void AfterClose(InventoryScreen __instance)
        {
            if (installed == null || !ReferenceEquals(installed.screen, __instance) || installed.detaching) return;
            try { installed.Detach(false); }
            catch (Exception error) { installed.log("AmmoGraph tab cleanup: " + error); }
        }

        internal void Tick()
        {
            var manager = EftScreenManager.Instance;
            var state = application.State;
            if (application.Game.Context != ClientGameContext.Character || !application.Game.UiAvailable || state == null ||
                !(manager?.CurrentScreenController is InventoryScreen.InventoryScreenController active) || active.InRaid ||
                !manager.TryGetScreen(EEftScreenType.Inventory, out var current) || !(current is InventoryScreen inventory) ||
                !inventory.isActiveAndEnabled)
            {
                if (screen != null) Detach(false);
                if (application.Game.Context == ClientGameContext.MainMenu && state?.PendingNavigation != null && !loadingNavigation)
                {
                    var bar = Resources.FindObjectsOfTypeAll<MenuTaskBar>().FirstOrDefault(menu => menu.isActiveAndEnabled);
                    if (bar != null)
                    {
                        loadingNavigation = true;
                        bar.TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);
                    }
                }
                return;
            }
            loadingNavigation = false;
            var tabs = (TabGroup)ScreenGroup.GetValue(inventory);
            if (tabs == null || !readyGroups.TryGetValue(tabs, out _)) return;
            if (rejectedScreen == inventory && ReferenceEquals(rejectedGroup, tabs)) return;
            if (screen != inventory || !ReferenceEquals(group, tabs))
            {
                if (lease != null) Detach(true);
                try { Attach(inventory, active, tabs); }
                catch (Exception error)
                {
                    rejectedScreen = inventory;
                    rejectedGroup = tabs;
                    Detach(true);
                    log("AmmoGraph could not attach to this Character tab collection. " + error);
                    return;
                }
            }

            var effective = (Tab[])GroupTabs.GetValue(group);
            var lastVisible = effective.LastOrDefault(tab => tab != null && tab.gameObject.activeSelf);
            if (previousTabs == null || !previousTabs.SequenceEqual(effective) || previousIndex != group.SelectedTabIndex ||
                previousLastVisible != lastVisible)
            {
                artwork?.Sync(effective);
                int selectedIndex = group.SelectedTabIndex;
                if (view?.Active == true && selectedIndex >= 0 && selectedIndex < effective.Length && effective[selectedIndex] != lease.Tab)
                    lease.Tab.Deselect();
                overflow.RevealActive(effective, selectedIndex);
                previousTabs = effective.ToArray();
                previousLastVisible = lastVisible;
                previousIndex = group.SelectedTabIndex;
            }
            overflow.Tick();
            if (state.PendingNavigation != null && !IsSelected) Activate();
            view?.Tick();
        }

        void Attach(InventoryScreen inventory, InventoryScreen.InventoryScreenController active, TabGroup tabs)
        {
            long attachedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            RuntimeDiagnostics.Current?.Event("Character tab attach begin");
            screen = inventory;
            controller = active;
            group = tabs;
#if AMMOGRAPH_DIAGNOSTICS
            CharacterUiDiagnostic.BeforeRegistration(this);
#endif
            lease = Register(Identity, "AmmoGraph", Show, Hide);
            artwork = new CharacterTabArtwork();
            artwork.InstallIcon(lease.Tab);
            var label = lease.Tab.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(candidate => candidate.font != null);
            overflow = new TabOverflow(lease.Tab, new GraphUi(label?.font));
            log("AmmoGraph Character tab attached");
            RuntimeDiagnostics.Current?.Event("Character tab attach end", RuntimeDiagnostics.Elapsed(attachedAt));
#if AMMOGRAPH_DIAGNOSTICS
            CharacterUiDiagnostic.AfterRegistration(this);
#endif
        }

        void Show()
        {
            if (disposed || detaching || screen == null || lease?.Tab == null) return;
            if (view == null)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                RuntimeDiagnostics.Current?.Event("Character view construction begin");
                ownedPanel = GraphUi.Rect("AmmoGraph Character view", screen.transform);
                ownedPanel.gameObject.SetActive(false);
                try { view = new AmmoGraphView(ownedPanel, lease.Tab, application, this, log); }
                catch
                {
                    UnityEngine.Object.Destroy(ownedPanel.gameObject);
                    ownedPanel = null;
                    throw;
                }
                log(FormattableString.Invariant($"AmmoGraph Character view built in {watch.Elapsed.TotalMilliseconds:F1} ms"));
                RuntimeDiagnostics.Current?.Event("Character view construction end", watch.Elapsed.TotalMilliseconds);
            }
            view.Show(Mode);
        }
        Task<bool> Hide()
        {
            view?.Hide();
            return Task.FromResult(true);
        }

        internal void Activate()
        {
            if (lease != null && !IsSelected)
                lease.Tab.HandlePointerClick(false);
        }

        internal TabLease Register(EInventoryTab key, string title, Action show, Func<Task<bool>> hide)
        {
            var map = screen._tabDictionary;
            var native = (Tab[])GroupTabs.GetValue(group);
            if (map == null || native == null || map.ContainsKey(key) || !map.Values.SequenceEqual(native))
                throw new NotSupportedException("The tab key is occupied or the native tab array and dictionary are out of sync");
            var template = native.FirstOrDefault(tab => tab != null && tab.GetType() == typeof(Tab) &&
                tab.GetComponent<TabElement>() != null && tab.transform.parent.GetComponent<TabSizeController>() != null);
            if (template == null) throw new NotSupportedException("No compatible native tab template was found");
            var tabClone = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
            var layout = template.transform.parent.GetComponent<TabSizeController>();
            var elements = (List<TabElement>)SizeElements.GetValue(layout);
            var element = tabClone.GetComponent<TabElement>();
            var handler = (Action<Tab, bool>)Delegate.CreateDelegate(typeof(Action<Tab, bool>), group, SelectionHandler);
            var owned = new TabLease(screen, group, tabClone, key, handler, layout, elements, element);
            try
            {
                tabClone.gameObject.name = "AmmoGraph:" + title;
                foreach (var localized in tabClone.GetComponentsInChildren<LocalizedText>(true)) localized.enabled = false;
                foreach (var label in tabClone.GetComponentsInChildren<TMP_Text>(true)) label.text = title;
                tabClone.Init(new GraphTabController(show, hide));
                tabClone.Deselect();
                ElementOrder.SetValue(element, elements.Count == 0 ? 0 : elements.Max(item => (int)ElementOrder.GetValue(item)) + 1);
                elements.Add(element);
                SizeLayout.Invoke(layout, null);
                tabClone.OnSelectionChanged += handler;
                SetMapping(screen, key, tabClone);
                GroupTabs.SetValue(group, native.Concat(new[] { tabClone }).ToArray());
                return owned;
            }
            catch
            {
                owned.Dispose();
                throw;
            }
        }

        static void SetMapping(InventoryScreen owner, EInventoryTab key, Tab tab)
        {
            if (owner._tabDictionary is IDictionary<EInventoryTab, Tab> mutable && !mutable.IsReadOnly)
            {
                if (tab == null)
                {
                    mutable.Remove(key);
                    return;
                }
                mutable.Add(key, tab);
                if (mutable.Values.Last() == tab) return;
                // Older Mono dictionaries can reuse removed slots before later live entries.
                // Match TabGroup's explicit append order while keeping every existing mapping.
                owner._tabDictionary = mutable.Where(pair => pair.Key != key)
                    .Concat(new[] { new KeyValuePair<EInventoryTab, Tab>(key, tab) }).ToDictionary(pair => pair.Key, pair => pair.Value);
                return;
            }
            var copy = owner._tabDictionary.ToDictionary(item => item.Key, item => item.Value);
            if (tab == null) copy.Remove(key);
            else copy.Add(key, tab);
            owner._tabDictionary = copy;
        }

        void Detach(bool restoreContent)
        {
            if (detaching || ReferenceEquals(screen, null)) return;
            detaching = true;
            long detachStart = System.Diagnostics.Stopwatch.GetTimestamp();
            RuntimeDiagnostics.Current?.Event("Character detach begin", essential: disposed);
            try
            {
                if (restoreContent && lease != null && screen != null && screen.isActiveAndEnabled &&
                    ReferenceEquals(ScreenGroup.GetValue(screen), group))
                {
                    var native = (Tab[])GroupTabs.GetValue(group);
                    int index = group.SelectedTabIndex;
                    if (index >= 0 && index < native.Length && native[index] == lease.Tab)
                    {
                        lease.Tab.Deselect();
                        if (screen._tabDictionary.TryGetValue(EInventoryTab.Gear, out var fallback))
                            group.Show(fallback, restoreContent);
                    }
                }
            }
            finally
            {
                try
                {
                    if (controller?.LastSelectedTab == Identity)
                        Cleanup("selected tab", () => SetLastTab.Invoke(controller, new object[] { EInventoryTab.Gear }));
                    Cleanup("view", () =>
                    {
                        if (view != null) view.Dispose();
                        else if (ownedPanel != null) UnityEngine.Object.Destroy(ownedPanel.gameObject);
                    });
                    Cleanup("overflow", () => overflow?.Dispose());
#if AMMOGRAPH_DIAGNOSTICS
                    Cleanup("fixture", () => CharacterUiDiagnostic.Detach(this));
#endif
                    Cleanup("tab lease", () => lease?.Dispose());
                    Cleanup("artwork", () => artwork?.Dispose());
                }
                finally
                {
                    lease = null;
                    screen = null;
                    group = null;
                    controller = null;
                    view = null;
                    overflow = null;
                    artwork = null;
                    ownedPanel = null;
                    previousTabs = null;
                    previousLastVisible = null;
                    previousIndex = -1;
                    detaching = false;
                    RuntimeDiagnostics.Current?.Event("Character detach end", RuntimeDiagnostics.Elapsed(detachStart), disposed);
                }
            }
        }

        void Cleanup(string resource, Action release)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            RuntimeDiagnostics.Current?.Event("Character cleanup begin " + resource, essential: disposed);
            try
            {
                release();
                RuntimeDiagnostics.Current?.Event("Character cleanup end " + resource, RuntimeDiagnostics.Elapsed(start), disposed);
            }
            catch (Exception error)
            {
                log("AmmoGraph could not release Character " + resource + ". " + error);
                RuntimeDiagnostics.Current?.Event("Character cleanup failed " + resource + " error=" + error.GetType().Name,
                    RuntimeDiagnostics.Elapsed(start), disposed);
            }
        }

        public void Dispose() => Dispose(true);

        internal void Dispose(bool restoreContent)
        {
            if (disposed) return;
            disposed = true;
            if (installed == this) installed = null;
            try { Detach(restoreContent); }
            finally
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                RuntimeDiagnostics.Current?.Event("Character Harmony removal begin", essential: true);
                harmony.UnpatchSelf();
                RuntimeDiagnostics.Current?.Event("Character Harmony removal end", RuntimeDiagnostics.Elapsed(start), essential: true);
            }
        }

        internal int CountOwnedObjects(List<Transform> buffer)
        {
            int count = 0;
            if (ownedPanel != null)
            {
                ownedPanel.GetComponentsInChildren(true, buffer);
                count += buffer.Count;
            }
            if (lease?.Tab != null)
            {
                lease.Tab.GetComponentsInChildren(true, buffer);
                count += buffer.Count;
            }
            return count + (overflow?.CountOwnedObjects(buffer) ?? 0);
        }

        internal sealed class TabLease : IDisposable
        {
            readonly InventoryScreen screen;
            readonly TabGroup group;
            readonly Action<Tab, bool> handler;
            readonly TabSizeController layout;
            readonly List<TabElement> elements;
            readonly TabElement element;
            internal readonly EInventoryTab Key;
            internal Tab Tab { get; private set; }

            internal TabLease(InventoryScreen screen, TabGroup group, Tab tab, EInventoryTab key, Action<Tab, bool> handler,
                TabSizeController layout, List<TabElement> elements, TabElement element)
            {
                this.screen = screen;
                this.group = group;
                Tab = tab;
                Key = key;
                this.handler = handler;
                this.layout = layout;
                this.elements = elements;
                this.element = element;
            }

            public void Dispose()
            {
                var tab = Tab;
                Tab = null;
                if (tab == null) return;
                try
                {
                    tab.OnSelectionChanged -= handler;
                    tab.gameObject.SetActive(false);
                    if (screen != null && screen._tabDictionary != null && screen._tabDictionary.TryGetValue(Key, out var existing) && existing == tab)
                        SetMapping(screen, Key, null);
                    var current = group == null ? null : (Tab[])GroupTabs.GetValue(group);
                    if (current != null && current.Contains(tab))
                        GroupTabs.SetValue(group, current.Where(item => item != tab).ToArray());
                    if (elements.Remove(element) && layout != null)
                        SizeLayout.Invoke(layout, null);
                }
                finally { UnityEngine.Object.Destroy(tab.gameObject); }
            }
        }

        sealed class GraphTabController : ITabController
        {
            readonly Action show;
            readonly Func<Task<bool>> hide;

            internal GraphTabController(Action show, Func<Task<bool>> hide) { this.show = show; this.hide = hide; }
            public void Show() => show();
            public Task<bool> TryHide() => hide();
        }
    }

    internal enum TabGraphMode { Graph, Simulator }

    internal sealed class TabOverflow : IDisposable
    {
        const float BarButtons = 74;
        // The live Back button occupies a sibling at the right edge of InventoryScreen.
        readonly RectTransform tabs, bar, controls, back;
        readonly RectMask2D mask;
        readonly Vector2 origin;
        readonly TabBarWheel wheel;
        readonly Image wheelSurface;
        float offset, limit, width;
        Tab selected;
        internal bool HasOverflow => limit > 0.5f;

        internal TabOverflow(Tab tab, GraphUi ui)
        {
            tabs = (RectTransform)tab.transform.parent;
            bar = (RectTransform)tabs.parent;
            back = bar.parent.GetComponentsInChildren<DefaultUIButton>(true)
                .Select(button => button.transform as RectTransform).FirstOrDefault(rect => rect?.parent == bar.parent);
            origin = tabs.anchoredPosition;
            mask = bar.GetComponent<RectMask2D>();
            if (mask != null)
                throw new NotSupportedException("Another extension already controls Character bar clipping");
            controls = GraphUi.Rect("AmmoGraph tab overflow", bar.parent);
            mask = bar.gameObject.AddComponent<RectMask2D>();
            mask.enabled = false;
            wheel = bar.gameObject.AddComponent<TabBarWheel>();
            wheel.Shift = amount => Shift(-amount * 135);
            var surface = GraphUi.Rect("AmmoGraph tab wheel surface", bar);
            GraphUi.Anchor(surface, 0, 0, 1, 1);
            surface.SetAsFirstSibling();
            wheelSurface = GraphUi.Paint(surface, Color.clear, true);
            wheelSurface.gameObject.SetActive(false);
            GraphUi.Top((RectTransform)ui.Button(controls, "‹", () => Shift(-250), 24).transform, 0, 0, 33, 30);
            GraphUi.Top((RectTransform)ui.Button(controls, "›", () => Shift(250), 24).transform, 37, 0, 33, 30);
            controls.gameObject.SetActive(false);
        }

        internal void Tick()
        {
            if (bar == null || tabs == null) return;
            float reserved = back != null ? Mathf.Max(0, -back.anchoredPosition.x + back.rect.width) : 0;
            float span = Mathf.Max(0, bar.rect.width - Mathf.Abs(origin.x) - reserved - 12);
            float extent = 0;
            foreach (Transform child in tabs)
                if (child.gameObject.activeSelf && child is RectTransform rect)
                    extent = Mathf.Max(extent, rect.anchoredPosition.x + rect.rect.xMax);
            float available = extent > span ? Mathf.Max(1, span - BarButtons) : span;
            float next = Mathf.Max(0, extent - available);
            if (Mathf.Abs(width - available) < 0.1f && Mathf.Abs(limit - next) < 0.1f)
                return;
            width = available;
            limit = next;
            mask.enabled = HasOverflow;
            mask.padding = new Vector4(0, 0, reserved + BarButtons + 10, 0);
            GraphUi.Anchor(controls, 1, 1, 1, 1, -reserved - BarButtons, -37, -reserved, -7);
            controls.gameObject.SetActive(HasOverflow);
            wheelSurface.gameObject.SetActive(HasOverflow);
            BringIntoView();
        }

        internal void RevealActive(Tab[] candidates, int index)
        {
            selected = index >= 0 && index < candidates.Length ? candidates[index] : null;
            BringIntoView();
        }

        void BringIntoView()
        {
            if (selected == null || !HasOverflow || !(selected.transform is RectTransform rect) || rect.parent != tabs)
            {
                SetOffset(offset);
                return;
            }
            float left = rect.anchoredPosition.x + rect.rect.xMin;
            float right = rect.anchoredPosition.x + rect.rect.xMax;
            SetOffset(Mathf.Min(Mathf.Max(offset, right - width), left));
        }

        void Shift(float amount) => SetOffset(offset + amount);
        void SetOffset(float value)
        {
            offset = Mathf.Clamp(value, 0, limit);
            if (tabs != null) tabs.anchoredPosition = origin - new Vector2(offset, 0);
        }

        internal int CountOwnedObjects(List<Transform> buffer)
        {
            int count = 0;
            if (controls != null)
            {
                controls.GetComponentsInChildren(true, buffer);
                count += buffer.Count;
            }
            return count + (wheelSurface != null ? 1 : 0);
        }

        public void Dispose()
        {
            if (tabs != null) tabs.anchoredPosition = origin;
            if (mask != null) mask.enabled = false;
            if (wheel != null) wheel.Shift = null;
            if (wheelSurface != null) UnityEngine.Object.Destroy(wheelSurface.gameObject);
            UnityEngine.Object.Destroy(controls.gameObject);
            UnityEngine.Object.Destroy(mask);
            UnityEngine.Object.Destroy(wheel);
        }
    }

    internal sealed class TabBarWheel : MonoBehaviour, IScrollHandler
    {
        internal Action<float> Shift { get; set; }
        public void OnScroll(PointerEventData eventData)
        {
            Shift?.Invoke(Mathf.Abs(eventData.scrollDelta.x) > 0.001f ? eventData.scrollDelta.x : eventData.scrollDelta.y);
        }
    }
}
