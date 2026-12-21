using BepInEx.Configuration;

namespace AmmoGraph.Client
{
    internal sealed class SimulationSettings
    {
        readonly ConfigEntry<int> runCount;

        internal SimulationSettings(ConfigFile config)
        {
            runCount = config.Bind("Ballistics Simulator", "Simulation runs", SimulationRequest.MagazineRuns,
                new ConfigDescription("Independent magazine trials per simulation. Changes apply to the next simulation.",
                    new AcceptableValueRange<int>(SimulationRequest.MinimumMagazineRuns, SimulationRequest.MaximumMagazineRuns)));
        }

        internal int RunCount => runCount.Value;
    }
}
