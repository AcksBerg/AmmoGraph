using System.Collections;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.UI;
using EFT.UI.Screens;
using UnityEngine;

namespace AmmoGraph.Client
{
    public sealed class CharacterAdmission : MonoBehaviour
    {
        const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo CharacterButton = typeof(MenuScreen).GetField("_playerButton", Fields);
        static readonly FieldInfo ReconnectAvailable = typeof(MenuScreen).GetField("_reconnectAvailable", Fields);
        ClientPlugin client;
        EftScreenManager manager;
        MenuScreen menu;
        IEftSession session;
        InventoryScreen.InventoryScreenController character;
        HideoutCharacterWake hideoutWake;
        bool listening;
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
                    receiver.manager = manager;
                    receiver.menu = menu;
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
            {
                if (WorldFree) return inventory;
                // Leaving Hideout can retain the local game and world behind the menu.
                return LocalHideoutPlayer() != null && manager.TryGetScreen(EEftScreenType.Hideout, out var rearScreen) &&
                    rearScreen is HideoutScreenRear rear && rear != null && !rear.isActiveAndEnabled ? inventory : null;
            }
            var hideout = LocalHideoutPlayer();
            return inventory.GetType() == typeof(InventoryScreen.HideoutInventoryScreenController) && hideout != null &&
                ReferenceEquals(inventory.InventoryController, hideout.OriginalInventory) ? inventory : null;
        }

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
            if (listening || client == null || !WorldFree) return;
            if (SessionReady && manager.CurrentScreenController is MenuScreen.MainMenuScreenController)
                Listen();
            else
                StartCoroutine(VerifyNativeShow());
        }

        IEnumerator VerifyNativeShow()
        {
            // The native hierarchy can activate before the manager commits the controller.
            // Observe the next three frames of this specific activation only.
            for (int i = 0; i < 3; i++)
            {
                yield return null;
                if (client == null || !WorldFree || manager != EftScreenManager.Instance)
                    yield break;
                if (SessionReady && manager.CurrentScreenController is MenuScreen.MainMenuScreenController)
                {
                    Listen();
                    yield break;
                }
            }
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

            // Native menus reachable from the lobby Character tab. This listener does not
            // remain connected to generic screen transitions during a raid.
            bool hideout = IsLocalHideoutView(controller);
            // Hideout can retain its world on MainMenu. CurrentCharacter checks the
            // exact new controller separately when the user enters lobby Character.
            bool lobby = controller is MenuScreen.MainMenuScreenController && (WorldFree || LocalHideoutPlayer() != null) ||
                WorldFree && (kind == EEftScreenType.Trader || kind == EEftScreenType.Traders || kind == EEftScreenType.FleaMarket);
            if (!available || !eligible && !hideout && !lobby)
                Unlisten();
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
            if (!listening) return;
            manager.OnScreenChanged -= ScreenChanged;
            listening = false;
        }

        internal void Release()
        {
            Unlisten();
            Close();
            client = null;
            if (hideoutWake != null) Destroy(hideoutWake.gameObject);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            Unlisten();
            Close();
        }
    }

    internal sealed class HideoutCharacterWake : MonoBehaviour
    {
        internal CharacterAdmission Admission;
        void OnEnable() => Admission?.WakeFromHideout();
    }
}
