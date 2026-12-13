using BepInEx.Configuration;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceTargetSettings
    {
        internal const string Section = "Reference Target";
        internal const string BrightnessKey = "Brightness (%)";
        internal const string InsertOutlineKey = "Show insert outline toggle";
        internal const int DefaultBrightnessPercent = 210;
        internal const float DefaultBrightness = DefaultBrightnessPercent / 100f;

        readonly ConfigEntry<int> brightness;
        readonly ConfigEntry<bool> showInsertOutlineToggle;

        internal ReferenceTargetSettings(ConfigFile config)
        {
            brightness = config.Bind(Section, BrightnessKey, DefaultBrightnessPercent,
                new ConfigDescription("Adjust the preview lighting. 100% is the original reference lighting.",
                    new AcceptableValueRange<int>(35, 300)));
            showInsertOutlineToggle = config.Bind(Section, InsertOutlineKey, false,
                "Show the insert outline checkbox above the plate outline checkbox in the Reference Target.");
        }

        internal float Brightness => brightness.Value / 100f;
        internal bool ShowInsertOutlineToggle => showInsertOutlineToggle.Value;
    }
}
