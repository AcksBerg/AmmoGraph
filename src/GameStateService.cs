using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Screens;

namespace AmmoGraph.Client
{
    public enum ClientGameContext
    {
        Starting, MainMenu, Character, Traders, FleaMarket, Hideout, Matchmaking, RaidInitializing,
        ActiveRaid, SessionLost, Logout, OtherMenu, Shutdown
    }

    public sealed class GameState
    {
        public ClientGameContext Context { get; }
        public string CharacterTab { get; }
        public bool UiAvailable { get; }
        public bool NativeAvailable { get; }
        public bool NativeFlightAvailable { get; }

        internal GameState(ClientGameContext context, string tab = null, bool nativeAllowed = true, bool flightAllowed = true)
        {
            Context = context;
            CharacterTab = tab;
            bool safeMenu = context == ClientGameContext.MainMenu || context == ClientGameContext.Character ||
                context == ClientGameContext.Traders || context == ClientGameContext.FleaMarket;
            NativeAvailable = safeMenu && nativeAllowed;
            NativeFlightAvailable = NativeAvailable && flightAllowed;
            UiAvailable = safeMenu;
        }
    }

    internal sealed class GameStateService
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo Tabs = typeof(InventoryScreen).GetField("_tabs", Fields);
        static readonly FieldInfo GroupTabs = typeof(TabGroup).GetField("_tabs", Fields);
        static readonly FieldInfo TabMap = typeof(InventoryScreen).GetField("_tabDictionary", Fields);
        bool hasLoggedIn;
        internal IEftSession Session { get; private set; }

        internal GameState Read()
        {
            var manager = EftScreenManager.Instance;
            var screenController = manager?.CurrentScreenController;
            EEftScreenType? screen = screenController?.ScreenType;
            Session = ItemUiContext.Instance?.Session;
            if (screen == EEftScreenType.Login || screen == EEftScreenType.RestorePassword)
            {
                Session = null;
                return new GameState(hasLoggedIn ? ClientGameContext.Logout : ClientGameContext.Starting);
            }
            if (Session == null)
                return new GameState(hasLoggedIn ? ClientGameContext.SessionLost : ClientGameContext.Starting);
            hasLoggedIn = true;
            var character = CharacterAdmission.CurrentCharacter(manager, Session);
            if (character != null)
                return new GameState(ClientGameContext.Character, ReadTab(manager), flightAllowed: CharacterAdmission.WorldFree);
            if (screenController is InventoryScreen.MatchmakingInventoryScreenController)
                return new GameState(ClientGameContext.Matchmaking);
            if (screenController is EftBattleUIScreen.HideoutBattleUIScreenController || IsHideout(screen))
                return new GameState(ClientGameContext.Hideout);
            if (screen == EEftScreenType.BattleUI || screen == EEftScreenType.TransferItemsInRaid ||
                screenController is InventoryScreen.InventoryScreenController inventory && inventory.InRaid)
                return new GameState(ClientGameContext.ActiveRaid);
            if (!CharacterAdmission.WorldFree)
                return new GameState(ClientGameContext.RaidInitializing);

            switch (screen)
            {
                case EEftScreenType.MainMenu: return new GameState(ClientGameContext.MainMenu);
                case EEftScreenType.Trader:
                case EEftScreenType.Traders: return new GameState(ClientGameContext.Traders);
                case EEftScreenType.TraderDialog: return new GameState(ClientGameContext.Traders, nativeAllowed: false);
                case EEftScreenType.FleaMarket: return new GameState(ClientGameContext.FleaMarket);
                case EEftScreenType.SelectRaidSide:
                case EEftScreenType.SelectLocation:
                case EEftScreenType.MapPoints:
                case EEftScreenType.KeyAccess:
                case EEftScreenType.MatchMakerAccept:
                case EEftScreenType.Insurance:
                case EEftScreenType.OfflineRaid:
                case EEftScreenType.Reconnect: return new GameState(ClientGameContext.Matchmaking);
                case EEftScreenType.FinalCountdown:
                case EEftScreenType.TimeHasCome: return new GameState(ClientGameContext.RaidInitializing);
                default: return new GameState(ClientGameContext.OtherMenu);
            }
        }

        static bool IsHideout(EEftScreenType? screen) => screen == EEftScreenType.Hideout ||
            screen == EEftScreenType.HideoutAreaItemsTransfer || screen == EEftScreenType.HideoutAreaMannequinEquipment ||
            screen == EEftScreenType.HideoutCircleOfCultists;

        static string ReadTab(EftScreenManager manager)
        {
            if (!manager.TryGetScreen(EEftScreenType.Inventory, out var screen) || !(screen is InventoryScreen inventory) ||
                !(Tabs?.GetValue(inventory) is TabGroup group) ||
                !(TabMap?.GetValue(inventory) is IReadOnlyDictionary<EInventoryTab, Tab> values))
                return null;
            int index = group.SelectedTabIndex;
            var ordered = GroupTabs?.GetValue(group) as Tab[];
            if (ordered == null || index < 0 || index >= ordered.Length) return null;
            foreach (var entry in values)
                if (entry.Value == ordered[index])
                    return entry.Key == CharacterTabs.Identity ? "AmmoGraph" : entry.Key.ToString();
            return null;
        }
    }
}
