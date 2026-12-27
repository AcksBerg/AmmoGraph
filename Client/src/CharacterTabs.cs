using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EFT.UI;
using EFT.UI.Screens;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class CharacterTabs : IDisposable
    {
        internal const EInventoryTab Identity = (EInventoryTab)0x41474D4F;
        internal const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static readonly FieldInfo ScreenGroup = typeof(InventoryScreen).GetField("_tabs", Instance);
        internal static readonly FieldInfo GroupTabs = typeof(TabGroup).GetField("_tabs", Instance);
        static readonly MethodInfo SelectionHandler = AccessTools.Method(typeof(TabGroup), "SelectionChangedHandler", new[] { typeof(Tab), typeof(bool) });
        static readonly MethodInfo SetLastTab = typeof(InventoryScreen.InventoryScreenController).GetProperty("LastSelectedTab", Instance)?.GetSetMethod(true);
        static readonly FieldInfo SizeElements = typeof(TabSizeController).GetField("_tabs", Instance);
        static readonly MethodInfo SizeLayout = AccessTools.Method(typeof(TabSizeController), "UpdateLayout", Type.EmptyTypes);
        static readonly FieldInfo ElementOrder = typeof(TabElement).GetField("OrderNumber", Instance);

        readonly ClientApplication application;
        readonly Action<string> log;
        InventoryScreen screen;
        InventoryScreen rejectedScreen;
        TabGroup rejectedGroup;
        KeyValuePair<EInventoryTab, Tab>[] rejectedMapping;
        Tab[] rejectedOrder;
        InventoryScreen.InventoryScreenController controller;
        TabGroup group;
        TabLease lease;
        CharacterTabArtwork artwork;
        AmmoGraphView view;
        RectTransform ownedPanel;
        bool detaching, disposed;
        internal AmmoGraphView View => view;
        internal TabGraphMode Mode { get; set; }
        internal bool IsSelected => view != null && view.Active;
        internal bool Attached => lease != null;
        internal Tab AmmoTab => lease?.Tab;
        internal InventoryScreen Screen => screen;

        static readonly FieldInfo NativeTabController = typeof(Tab).GetField("Controller", Instance);
        static readonly FieldInfo NativeTabSelected = typeof(Tab).GetField("_selected", Instance);
        internal CharacterTabs(ClientApplication application, Action<string> log)
        {
            this.application = application;
            this.log = log;
            if (ScreenGroup == null || GroupTabs == null || SelectionHandler == null || SetLastTab == null ||
                SizeElements == null || SizeLayout == null || ElementOrder == null ||
                NativeTabController == null || NativeTabSelected == null)
                throw new NotSupportedException("Character tab signatures did not match the installed EFT assembly");
        }

        internal void Tick()
        {
            var manager = EftScreenManager.Instance;
            var state = application.State;
            var active = CharacterAdmission.CurrentCharacter(manager, ItemUiContext.Instance?.Session);
            if (application.Game.Context != ClientGameContext.Character || !application.Game.UiAvailable || state == null ||
                active == null ||
                !manager.TryGetScreen(EEftScreenType.Inventory, out var current) || !(current is InventoryScreen inventory) ||
                !inventory.isActiveAndEnabled)
            {
                if (screen != null) Detach(false);
                rejectedScreen = null;
                rejectedGroup = null;
                rejectedMapping = null;
                rejectedOrder = null;
                return;
            }
            var tabs = (TabGroup)ScreenGroup.GetValue(inventory);
            if (tabs == null || !NativeTabsReady(inventory, active, tabs))
                return;
            var map = inventory._tabDictionary;
            var order = (Tab[])GroupTabs.GetValue(tabs);
            // Some UI addons populate or replace the tab collection during screen setup.
            // Retry a failed registration when the actual collection changes.
            if (rejectedScreen == inventory && ReferenceEquals(rejectedGroup, tabs) &&
                rejectedMapping?.SequenceEqual(map) == true && rejectedOrder?.SequenceEqual(order) == true) return;
            bool missing = lease != null && (!map.TryGetValue(Identity, out var mapped) || mapped != lease.Tab || !order.Contains(lease.Tab));
            if (screen != inventory || !ReferenceEquals(group, tabs) || missing)
            {
                if (lease != null) Detach(true);
                try { Attach(inventory, active, tabs); }
                catch (Exception error)
                {
                    rejectedScreen = inventory;
                    rejectedGroup = tabs;
                    Detach(true);
                    rejectedMapping = inventory._tabDictionary.ToArray();
                    rejectedOrder = ((Tab[])GroupTabs.GetValue(tabs)).ToArray();
                    log("AmmoGraph could not attach to this Character tab collection. " + error);
                    return;
                }
            }

            var effective = (Tab[])GroupTabs.GetValue(group);
            if (!screen._tabDictionary.Values.SequenceEqual(effective) && SameTabs(screen._tabDictionary, effective))
            {
                effective = screen._tabDictionary.Values.ToArray();
                GroupTabs.SetValue(group, effective);
            }
            if (view?.Active == true && (lease.Tab == null || !lease.Tab.gameObject.activeInHierarchy ||
                group.SelectedTabIndex < 0 || group.SelectedTabIndex >= effective.Length || effective[group.SelectedTabIndex] != lease.Tab))
                view.Hide();
            if (state.PendingNavigation != null && !IsSelected) Activate();
            view?.Tick();
        }

        static bool NativeTabsReady(InventoryScreen screen, InventoryScreen.InventoryScreenController controller, TabGroup tabs)
        {
            // Lobby Gear and its selected native tab must have completed native initialization.
            if (!(controller is InventoryScreen.LobbyInventoryScreenController) || controller.InRaid ||
                screen._tabDictionary == null || !screen._tabDictionary.TryGetValue(EInventoryTab.Gear, out var gear) ||
                !(NativeTabController?.GetValue(gear) is ItemsPanel.ItemsTabController initialized) ||
                !ReferenceEquals(initialized._inventoryController, controller.InventoryController))
                return false;
            var ordered = (Tab[])GroupTabs.GetValue(tabs);
            int index = tabs.SelectedTabIndex;
            return ordered != null && index >= 0 && index < ordered.Length && Equals(NativeTabSelected?.GetValue(ordered[index]), true);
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
            log("AmmoGraph Character tab attached");
            RuntimeDiagnostics.Current?.Event("Character tab attach end", RuntimeDiagnostics.Elapsed(attachedAt));
#if AMMOGRAPH_DIAGNOSTICS
            CharacterUiDiagnostic.AfterRegistration(this);
#endif
        }

        void Show()
        {
            if (disposed || detaching || screen == null || !screen.isActiveAndEnabled ||
                lease?.Tab == null || !lease.Tab.gameObject.activeInHierarchy ||
                application.Game.Context != ClientGameContext.Character || !application.Game.UiAvailable ||
                !ReferenceEquals(CharacterAdmission.CurrentCharacter(EftScreenManager.Instance, ItemUiContext.Instance?.Session), controller)) return;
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
            TracePresentation("selected");
        }
        Task<bool> Hide()
        {
            if (view?.Active == true)
            {
                view.Hide();
                TracePresentation("hidden");
            }
            return Task.FromResult(true);
        }

        void TracePresentation(string transition)
        {
            var diagnostics = RuntimeDiagnostics.Current;
            if (diagnostics?.TrackResources != true || screen == null) return;
            var itemViews = screen.GetComponentsInChildren<EFT.UI.DragAndDrop.ItemView>(true);
            int alive = itemViews.Count(item => item != null);
            int active = itemViews.Count(item => item != null && item.isActiveAndEnabled);
            diagnostics.Event($"Character AmmoGraph {transition} native_item_views={alive} active={active} invalid_wrappers={itemViews.Length - alive}");
        }

        internal void Activate()
        {
            if (lease?.Tab != null && lease.Tab.gameObject.activeInHierarchy && !IsSelected)
                lease.Tab.HandlePointerClick(false);
        }

        internal TabLease Register(EInventoryTab key, string title, Action show, Func<Task<bool>> hide)
        {
            var map = screen._tabDictionary;
            var native = (Tab[])GroupTabs.GetValue(group);
            if (!SameTabs(map, native) || map.ContainsKey(key))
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
                // Layout managers may keep additional TabElements outside the original list.
                // Append after the current mapped tabs, preserving foreign artwork and order.
                var occupied = native.Select(item => item.GetComponent<TabElement>()).Concat(elements)
                    .Where(item => item != null && item != element);
                ElementOrder.SetValue(element, occupied.Select(item => (int)ElementOrder.GetValue(item)).DefaultIfEmpty(-1).Max() + 1);
                // A manually arranged row can disable native measurement for every visible
                // tab. Its cached Width values may all be zero, even on a fully drawn row.
                // Keep our disabled clone outside the native sizing list in that case.
                if (element.enabled) elements.Add(element);
                else AppendToPositionedRow(native, (RectTransform)tabClone.transform);
                tabClone.OnSelectionChanged += handler;
                SetMapping(screen, key, tabClone);
                GroupTabs.SetValue(group, screen._tabDictionary.Values.ToArray());
                if (element.enabled) SizeLayout.Invoke(layout, null);
                return owned;
            }
            catch
            {
                owned.Dispose();
                throw;
            }
        }

        void AppendToPositionedRow(Tab[] existing, RectTransform clone)
        {
            // Derive the stride from the two trailing visible siblings. The native
            // OrderNumber can be shared by multiple tabs cloned from the same template.
            var tail = existing.Where(tab => tab.gameObject.activeSelf && tab.transform.parent == clone.parent)
                .Select(tab => (RectTransform)tab.transform).Where(rect => rect.rect.width > 0)
                .OrderByDescending(rect => rect.anchoredPosition.x).Take(2).ToArray();
            if (tail.Length == 0) throw new InvalidOperationException("The manually positioned tab row has no visible anchors");
            var last = tail[0];
            float step = tail.Length == 2 ? last.anchoredPosition.x - tail[1].anchoredPosition.x : last.rect.width;
            clone.anchoredPosition = last.anchoredPosition + Vector2.right * step;
            float width = last.rect.width;
            // Keep the entire Back hit area free, including the padding around its localized caption.
            if (screen._backButton != null && screen._backButton.gameObject.activeSelf)
            {
                var back = (RectTransform)screen._backButton.transform;
                float backEdge = clone.InverseTransformPoint(back.TransformPoint(new Vector3(back.rect.xMin, 0))).x;
                float available = backEdge - clone.rect.xMin;
                if (available > 0) width = Mathf.Min(width, available);
            }
            clone.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            if (width < last.rect.width) FitCompactCaption(clone);
        }

        static void FitCompactCaption(RectTransform clone)
        {
            // The angled tab ends need clearance on both sides. Centre the cartridge
            // in the smaller leading inset for both normal and selected artwork.
            const float iconCenter = 24f, textStart = 34f, endInset = 16f;
            foreach (var image in clone.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            {
                if (image.name != "Icon") continue;
                var icon = image.rectTransform;
                icon.anchoredPosition = new Vector2(iconCenter - icon.rect.center.x, icon.anchoredPosition.y);
            }
            foreach (var label in clone.GetComponentsInChildren<TMP_Text>(true))
            {
                var rect = label.rectTransform;
                rect.offsetMin = new Vector2(textStart, rect.offsetMin.y);
                rect.offsetMax = new Vector2(-endInset, rect.offsetMax.y);
                // Let TMP tighten the letters before reducing the native font height.
                if (label.enableAutoSizing) label.characterWidthAdjustment = 18f;
            }
        }

        static bool SameTabs(IReadOnlyDictionary<EInventoryTab, Tab> map, Tab[] native) =>
            map != null && native != null && map.Count == native.Length && native.All(tab => tab != null) &&
            new HashSet<Tab>(map.Values).SetEquals(native);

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
                    artwork = null;
                    ownedPanel = null;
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
            Detach(restoreContent);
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
            return count;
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
                    bool removed = elements.Remove(element);
                    if (layout != null)
                    {
                        var liveElements = (List<TabElement>)SizeElements.GetValue(layout);
                        if (!ReferenceEquals(liveElements, elements)) removed |= liveElements.Remove(element);
                        if (removed && element != null && element.enabled) SizeLayout.Invoke(layout, null);
                    }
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
}
