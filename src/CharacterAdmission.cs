using System.Collections;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Screens;
using UnityEngine;

namespace AmmoGraph.Client
{
    // The native lobby Character button supplies the wake signal. The Inventory view is also used in raids.
    public sealed class CharacterAdmission : MonoBehaviour
    {
        const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo CharacterButton = typeof(MenuScreen).GetField("_playerButton", Fields);
        static readonly FieldInfo ReconnectAvailable = typeof(MenuScreen).GetField("_reconnectAvailable", Fields);
        ClientPlugin client;
        EftScreenManager manager;
        MenuScreen menu;
        IEftSession session;
        InventoryScreen.LobbyInventoryScreenController character;
        bool listening;
        internal bool Admitted { get; private set; }
        internal bool IsCurrent => Admitted && SessionReady && ReferenceEquals(session, ItemUiContext.Instance?.Session) &&
            ReferenceEquals(character, manager.CurrentScreenController) && character != null && !character.InRaid;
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
                    child.SetActive(true);
                    yield break;
                }
                yield return null;
            }
        }

        internal static bool WorldFree => !Singleton<AbstractGame>.Instantiated && !Singleton<GameWorld>.Instantiated;
        bool SessionReady => client != null && menu != null && manager != null && ReferenceEquals(manager, EftScreenManager.Instance) &&
            WorldFree && Equals(ReconnectAvailable.GetValue(menu), false) && ItemUiContext.Instance?.Session != null;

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
            var lobby = controller as InventoryScreen.LobbyInventoryScreenController;
            bool eligible = available && kind == EEftScreenType.Inventory && lobby != null &&
                lobby.GetType() == typeof(InventoryScreen.LobbyInventoryScreenController) && !lobby.InRaid;
            if (Admitted && (!eligible || !IsCurrent)) Close();
            if (eligible && !Admitted)
            {
                session = ItemUiContext.Instance.Session;
                character = lobby;
                Admitted = true;
                client.SetCharacterAdmission(true);
            }

            // Native menus reachable from the lobby Character tab. This listener does not
            // remain connected to generic screen transitions during a raid.
            if (!available || !eligible && !(controller is MenuScreen.MainMenuScreenController) &&
                kind != EEftScreenType.Trader && kind != EEftScreenType.Traders && kind != EEftScreenType.FleaMarket)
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
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            Unlisten();
            Close();
        }
    }
}
