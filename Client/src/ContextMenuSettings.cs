using BepInEx.Configuration;

namespace AmmoGraph.Client
{
    internal sealed class ContextMenuSettings
    {
        const string Section = "Context Menu";
        internal readonly ConfigEntry<bool> ShowAmmoInGraph;
        internal readonly ConfigEntry<bool> ShowAmmoBoxesInGraph;
        internal readonly ConfigEntry<bool> ImportMagazinesIntoSimulator;
        internal readonly ConfigEntry<bool> ShowEmptyMagazineCalibers;
        internal readonly ConfigEntry<bool> ImportProtectionIntoSimulator;

        internal ContextMenuSettings(ConfigFile config)
        {
            ShowAmmoInGraph = config.Bind(Section, nameof(ShowAmmoInGraph), true, "Show ammunition in Ammo Graph.");
            ShowAmmoBoxesInGraph = config.Bind(Section, nameof(ShowAmmoBoxesInGraph), true, "Show ammunition boxes in Ammo Graph.");
            ShowEmptyMagazineCalibers = config.Bind(Section, nameof(ShowEmptyMagazineCalibers), true, "Show compatible calibers of empty magazines in Ammo Graph.");
            ImportMagazinesIntoSimulator = config.Bind(Section, nameof(ImportMagazinesIntoSimulator), true, "Import magazines into Simulator.");
            ImportProtectionIntoSimulator = config.Bind(Section, nameof(ImportProtectionIntoSimulator), true, "Import protection into Simulator.");
        }
    }
}
