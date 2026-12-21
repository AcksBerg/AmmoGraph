using System.Collections;
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.HandBook;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Screens;
using EFT.UI.Settings;
using UnityEngine;

namespace AmmoGraph.Client
{
    public sealed class CharacterAdmission : MonoBehaviour
    {
        const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo CharacterButton = typeof(MenuScreen).GetField("_playerButton", Fields);
        static readonly FieldInfo ReconnectAvailable = typeof(MenuScreen).GetField("_reconnectAvailable", Fields);
        static readonly FieldInfo TaskbarButtons = typeof(MenuTaskBar).GetField("_toggleButtons", Fields);
        ClientPlugin client;
        EftScreenManager manager;
        MenuScreen menu;
        IEftSession session;
        InventoryScreen.InventoryScreenController character;
        HideoutCharacterWake hideoutWake;
        LobbyCharacterWake lobbyWake;
        DefaultUIButton mainButton;
        bool listening, stopping;
        NativeItemMenus itemMenus;
        NavigationRequest pendingItem;
        IEftSession pendingSession;
        float pendingUntil;
        internal bool Admitted { get; private set; }
        internal bool IsCurrent => Admitted && SessionReady && ReferenceEquals(session, ItemUiContext.Instance?.Session) &&
            character != null && ReferenceEquals(character, CurrentCharacter(manager, session));
        internal int MenuEnables { get; private set; }
        internal int ScreenEvents { get; private set; }

        internal static IEnumerator Bootstrap(ClientPlugin client)
        {
            if (typeof(MenuScreen).Module.ModuleVersionId != EftBindings.VerifiedModule ||
                CharacterButton?.FieldType != typeof(DefaultUIButton) || ReconnectAvailable?.FieldType != typeof(bool))
                yield break;
            float deadline = Time.realtimeSinceStartup + 90;
            while (client != null && Time.realtimeSinceStartup < deadline)
            {
                var manager = EftScreenManager.Instance;
                UIScreen screen;
                if (WorldFree && manager != null && manager.TryGetScreen(EEftScreenType.MainMenu, out screen) && screen is MenuScreen menu &&
                    CharacterButton?.GetValue(menu) is DefaultUIButton button && button != null)
                {
                    var child = new GameObject("AmmoGraph Character admission");
                    child.SetActive(false);
                    child.transform.SetParent(button.transform, false);
                    var receiver = child.AddComponent<CharacterAdmission>();
                    NativeMenuContext.RegisterMainThread();
                    receiver.manager = manager;
                    receiver.menu = menu;
                    receiver.mainButton = button;
                    receiver.client = client;
                    client.BindCharacterAdmission(receiver);
                    if (manager.TryGetScreen(EEftScreenType.Hideout, out screen) && screen is HideoutScreenRear rear)
                    {
                        var wake = new GameObject("AmmoGraph Hideout Character wake");
                        wake.SetActive(false);
                        wake.transform.SetParent(rear.transform, false);
                        receiver.hideoutWake = wake.AddComponent<HideoutCharacterWake>();
                        receiver.hideoutWake.Admission = receiver;
                        wake.SetActive(true);
                    }
                    child.SetActive(true);
                    yield break;
                }
                yield return null;
            }
        }

        internal static bool WorldFree => !Singleton<AbstractGame>.Instantiated && !Singleton<GameWorld>.Instantiated;
        bool SessionReady => client != null && menu != null && manager != null && ReferenceEquals(manager, EftScreenManager.Instance) &&
            Equals(ReconnectAvailable.GetValue(menu), false) && ItemUiContext.Instance?.Session != null;

        static HideoutPlayer LocalHideoutPlayer()
        {
            if (!(Singleton<AbstractGame>.Instance is HideoutGame game) || game.GetType() != typeof(HideoutGame) ||
                game.Status != GameStatus.Started || !(Singleton<GameWorld>.Instance is HideoutGameWorld world) ||
                world.GetType() != typeof(HideoutGameWorld) || !(world.MainPlayer is HideoutPlayer player))
                return null;
            var owner = game.PlayerOwner;
            return owner != null && !owner.IsGuest && ReferenceEquals(owner.HideoutPlayer, player) ? player : null;
        }

        internal static InventoryScreen.InventoryScreenController CurrentCharacter(EftScreenManager manager, IEftSession session)
        {
            if (session == null || !(manager?.CurrentScreenController is InventoryScreen.InventoryScreenController inventory) ||
                inventory.ScreenType != EEftScreenType.Inventory || inventory.InRaid || !ReferenceEquals(inventory.Session, session) ||
                !manager.TryGetScreen(EEftScreenType.MainMenu, out var screen) || !(screen is MenuScreen menu) ||
                !Equals(ReconnectAvailable?.GetValue(menu), false))
                return null;
            if (inventory.GetType() == typeof(InventoryScreen.LobbyInventoryScreenController))
                return WorldFreeOrRetainedHideout(manager) ? inventory : null;
            var hideout = LocalHideoutPlayer();
            return inventory.GetType() == typeof(InventoryScreen.HideoutInventoryScreenController) && hideout != null &&
                ReferenceEquals(inventory.InventoryController, hideout.OriginalInventory) ? inventory : null;
        }

        static bool WorldFreeOrRetainedHideout(EftScreenManager manager) => WorldFree ||
            LocalHideoutPlayer() != null && manager.TryGetScreen(EEftScreenType.Hideout, out var rearScreen) &&
            rearScreen is HideoutScreenRear rear && rear != null && !rear.isActiveAndEnabled;

        internal static bool AllowsMenuArtwork => WorldFree ||
            CurrentCharacter(EftScreenManager.Instance, ItemUiContext.Instance?.Session) != null;

        internal void WakeFromHideout()
        {
            if (SessionReady && IsLocalHideoutView(manager.CurrentScreenController))
                Listen();
        }

        static bool IsLocalHideoutView(object controller) =>
            (controller is HideoutScreenRear.HideoutScreenController ||
                controller is EftBattleUIScreen.HideoutBattleUIScreenController) && LocalHideoutPlayer() != null;

        void OnEnable()
        {
            MenuEnables++;
            if (client == null || stopping) return;
            mainButton.OnClick.AddListener(WakeFromMenu);
            BindLobbyWake();
            WakeFromMenu();
        }

        void OnDisable()
        {
            if (mainButton != null) mainButton.OnClick.RemoveListener(WakeFromMenu);
        }

        void BindLobbyWake()
        {
            if (lobbyWake != null) return;
            var taskbar = MonoBehaviourSingleton<PreloaderUI>.Instance?.MenuTaskBar;
            if (taskbar == null ||
                !(TaskbarButtons?.GetValue(taskbar) is Dictionary<EMenuType, AnimatedToggle> buttons) ||
                !buttons.TryGetValue(EMenuType.Player, out var button) || button == null) return;
            var child = new GameObject("AmmoGraph lobby Character wake");
            child.SetActive(false);
            child.transform.SetParent(taskbar.transform, false);
            lobbyWake = child.AddComponent<LobbyCharacterWake>();
            lobbyWake.Admission = this;
            lobbyWake.CharacterButton = button;
            child.SetActive(true);
        }

        void WakeFromMenu()
        {
            if (TryWake()) return;
            if (lobbyWake != null && lobbyWake.isActiveAndEnabled)
                lobbyWake.Retry();
            else if (isActiveAndEnabled)
            {
                StopAllCoroutines();
                StartCoroutine(VerifyNativeShow());
            }
        }

        internal IEnumerator VerifyNativeShow()
        {
            // Screen activation can precede both the controller commit and world teardown.
            // Retry on a visible native lobby object, and again on explicit Character navigation.
            float deadline = Time.realtimeSinceStartup + 10;
            do
            {
                yield return null;
                if (!CanWaitForMenu() || TryWake()) yield break;
            }
            while (Time.realtimeSinceStartup < deadline);
        }

        bool CanWaitForMenu()
        {
            if (stopping || client == null || menu == null || manager != EftScreenManager.Instance) return false;
            var controller = manager.CurrentScreenController;
            return controller is MenuScreen.MainMenuScreenController ||
                controller?.GetType() == typeof(InventoryScreen.LobbyInventoryScreenController) ||
                IsLocalHideoutView(controller) ||
                WorldFreeOrRetainedHideout(manager) && (controller == null ||
                    CanReturnThroughTaskbar(controller.ScreenType, controller, ItemUiContext.Instance?.Session));
        }

        internal bool TryWake()
        {
            if (stopping || client == null) return false;
            if (listening) return true;
            if (!SessionReady) return false;
            var controller = manager.CurrentScreenController;
            if (controller == null) return false;
            var active = ItemUiContext.Instance.Session;
            if (CurrentCharacter(manager, active) == null && !IsLocalHideoutView(controller) &&
                !CanReturnThroughTaskbar(controller.ScreenType, controller, active)) return false;
            Listen();
            // An activation or button event can arrive after the native screen change.
            ScreenChanged(controller.ScreenType);
            return listening;
        }

        void Listen()
        {
            if (listening) return;
            listening = true;
            manager.OnScreenChanged += ScreenChanged;
        }

        void ScreenChanged(EEftScreenType kind)
        {
            ScreenEvents++;
            itemMenus?.RetireMenu();
            var controller = manager.CurrentScreenController;
            bool available = SessionReady;
            var current = available && kind == EEftScreenType.Inventory ? CurrentCharacter(manager, ItemUiContext.Instance.Session) : null;
            bool eligible = current != null;
            if (Admitted && (!eligible || !IsCurrent)) Close();
            if (eligible && !Admitted)
            {
                session = ItemUiContext.Instance.Session;
                character = current;
                Admitted = true;
                client.SetCharacterAdmission(true);
            }
            if (pendingItem != null)
            {
                var request = pendingItem;
                bool accepted = eligible && ReferenceEquals(pendingSession, session) && Time.realtimeSinceStartup <= pendingUntil;
                ClearItemRequest();
                if (accepted) client.ApplyItemNavigation(request);
            }

            if (available && (eligible || HasShopSession(ItemUiContext.Instance.Session)))
            {
                if (itemMenus == null && client.ItemMenusEnabled)
                    try { itemMenus = new NativeItemMenus(this, client.ItemMenuSettings, client.ReportItemMenuError); }
                    catch (Exception error) { client.ReportItemMenuError(error); }
            }
            else ReleaseItemMenus();

            if (!available || !eligible && !IsLocalHideoutView(controller) &&
                !CanReturnThroughTaskbar(kind, controller, ItemUiContext.Instance.Session))
            {
                Unlisten();
                if (CanWaitForMenu() && lobbyWake != null && lobbyWake.isActiveAndEnabled)
                    lobbyWake.RetryLater();
            }
        }

        bool CanReturnThroughTaskbar(EEftScreenType kind, IScreenController<EEftScreenType> controller, IEftSession active)
        {
            // These lobby screens can switch directly to Character through the shared taskbar.
            if (controller is MenuScreen.MainMenuScreenController)
                return WorldFree || LocalHideoutPlayer() != null;
            if (!WorldFreeOrRetainedHideout(manager)) return false;
            switch (kind)
            {
                case EEftScreenType.Trader:
                case EEftScreenType.Traders:
                case EEftScreenType.FleaMarket:
                    return true;
                case EEftScreenType.EditBuild:
                    return controller is EditBuildScreen.EditBuildScreenController builds && ReferenceEquals(builds.Session, active);
                case EEftScreenType.Handbook:
                    return controller is HandbookScreen.HandbookScreenController handbook && ReferenceEquals(handbook.Session, active);
                case EEftScreenType.NewsHub:
                    return controller is NewsHubScreen.NewsHubScreenController news && ReferenceEquals(news.session, active);
                case EEftScreenType.Settings:
                    return controller is SettingsScreen.SettingsScreenController settings &&
                        settings.GetType() == typeof(SettingsScreen.SettingsScreenController) && ReferenceEquals(settings.BackEndSession, active);
                default:
                    return false;
            }
        }

        bool HasShopSession(IEftSession active)
        {
            if (active == null || !WorldFreeOrRetainedHideout(manager)) return false;
            var controller = manager.CurrentScreenController;
            if (controller is TraderScreensGroup.TraderScreenController trader)
                return trader.GetType() == typeof(TraderScreensGroup.TraderScreenController) && ReferenceEquals(trader.Session, active);
            return controller is TradingScreen.RagfairScreenController flea &&
                flea.GetType() == typeof(TradingScreen.RagfairScreenController) && ReferenceEquals(flea.Session, active);
        }

        internal bool AllowsItemSource(ItemUiContext context, ItemContext source)
        {
            if (!listening || !SessionReady || context == null || !ReferenceEquals(context, ItemUiContext.Instance) ||
                context.Session == null || source?.Item == null)
                return false;
            if (IsCurrent)
            {
                switch (source.ViewType)
                {
                    case EItemViewType.Inventory:
                    case EItemViewType.InventoryWithoutDiscard:
                    case EItemViewType.Search:
                    case EItemViewType.SearchMinimal:
                    case EItemViewType.Hideout:
                    case EItemViewType.HideoutAreaStash:
                        return ReferenceEquals(source.Item.Owner, character.InventoryController);
                }
            }
            if (!HasShopSession(context.Session)) return false;
            if (manager.CurrentScreenController is TraderScreensGroup.TraderScreenController trader)
                return source.ViewType == EItemViewType.TradingTrader ||
                    source.ViewType == EItemViewType.TradingPlayer && ReferenceEquals(source.Item.Owner, trader.StashController);
            return source.ViewType == EItemViewType.Ragfair;
        }

        internal void NavigateFromItem(IEftSession sourceSession, NavigationRequest request)
        {
            ClearItemRequest();
            if (!SessionReady || !ReferenceEquals(sourceSession, ItemUiContext.Instance.Session))
            {
                NativeItemMenus.Warn("Import.SourceChanged");
                return;
            }
            if (IsCurrent)
            {
                client.ApplyItemNavigation(request);
                return;
            }
            var taskbar = FindObjectOfType<MenuTaskBar>();
            if (!HasShopSession(sourceSession) || taskbar == null ||
                !(TaskbarButtons?.GetValue(taskbar) is Dictionary<EMenuType, AnimatedToggle> buttons) ||
                !buttons.TryGetValue(EMenuType.Player, out var button) || button == null || !button.isActiveAndEnabled)
            {
                NativeItemMenus.Warn("Import.NavigationUnavailable");
                return;
            }
            pendingItem = request;
            pendingSession = sourceSession;
            pendingUntil = Time.realtimeSinceStartup + 5;
            try { button.onValueChanged.Invoke(true); }
            catch
            {
                ClearItemRequest();
                throw;
            }
            if (pendingItem != null) StartCoroutine(ExpireItemRequest(request));
        }

        IEnumerator ExpireItemRequest(NavigationRequest request)
        {
            yield return new WaitForSecondsRealtime(5);
            if (ReferenceEquals(pendingItem, request))
            {
                ClearItemRequest();
                if (SessionReady && HasShopSession(ItemUiContext.Instance.Session))
                    NativeItemMenus.Warn("Import.NavigationUnavailable");
            }
        }

        void ClearItemRequest()
        {
            pendingItem = null;
            pendingSession = null;
        }

        void ReleaseItemMenus()
        {
            var lease = itemMenus;
            itemMenus = null;
            try { lease?.Dispose(); }
            catch (Exception error) { client?.ReportItemMenuError(error); }
        }

        internal void Close()
        {
            if (!Admitted) return;
            Admitted = false;
            session = null;
            character = null;
            client?.SetCharacterAdmission(false);
        }

        void Unlisten()
        {
            StopAllCoroutines();
            ClearItemRequest();
            ReleaseItemMenus();
            if (!listening) return;
            manager.OnScreenChanged -= ScreenChanged;
            listening = false;
        }

        void OnApplicationQuit()
        {
            stopping = true;
            Unlisten();
        }

        internal void RevokePluginAdmission()
        {
            bool retry = !IsCurrent && CanWaitForMenu();
            Unlisten();
            Close();
            if (retry && lobbyWake != null && lobbyWake.isActiveAndEnabled)
                lobbyWake.RetryLater();
        }

        internal void Release()
        {
            stopping = true;
            Unlisten();
            Close();
            client = null;
            if (lobbyWake != null) Destroy(lobbyWake.gameObject);
            if (hideoutWake != null) Destroy(hideoutWake.gameObject);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            stopping = true;
            Unlisten();
            Close();
            if (lobbyWake != null) Destroy(lobbyWake.gameObject);
        }
    }

    internal sealed class LobbyCharacterWake : MonoBehaviour
    {
        internal CharacterAdmission Admission;
        internal AnimatedToggle CharacterButton;

        void OnEnable()
        {
            CharacterButton.onValueChanged.AddListener(SelectCharacter);
            Retry();
        }

        void OnDisable()
        {
            if (CharacterButton != null) CharacterButton.onValueChanged.RemoveListener(SelectCharacter);
            StopAllCoroutines();
        }

        void SelectCharacter(bool selected)
        {
            if (selected && isActiveAndEnabled) Retry();
        }

        internal void Retry()
        {
            StopAllCoroutines();
            if (Admission != null && !Admission.TryWake()) RetryLater();
        }

        internal void RetryLater()
        {
            StopAllCoroutines();
            if (Admission != null && isActiveAndEnabled) StartCoroutine(Admission.VerifyNativeShow());
        }
    }

    internal sealed class HideoutCharacterWake : MonoBehaviour
    {
        internal CharacterAdmission Admission;
        void OnEnable() => Admission?.WakeFromHideout();
    }
}
