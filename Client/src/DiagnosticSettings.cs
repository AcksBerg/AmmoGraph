using System;
using BepInEx.Configuration;

namespace AmmoGraph.Client
{
    internal enum DiagnosticStartupMode { BootstrapOnly, ApplicationOnly, ReferenceOnly, CharacterOnly, Full }

    internal sealed class DiagnosticSettings
    {
        internal const string ReleaseVersion = ProductVersion.Value;
#if AMMOGRAPH_RUNTIME_DIAGNOSTICS
        internal const bool DefaultLogging = true;
        internal const string Build = ReleaseVersion + "-Development";
#else
        internal const bool DefaultLogging = false;
        internal const string Build = ReleaseVersion;
#endif
        internal readonly DiagnosticStartupMode Mode;
        internal readonly bool Lifecycle, Performance, Resources, Icons;
        internal readonly int Interval;
        internal bool Recording => Lifecycle || Performance || Resources || Icons;
        internal bool Application => Mode != DiagnosticStartupMode.BootstrapOnly;
        internal bool Reference => Mode == DiagnosticStartupMode.ReferenceOnly || Mode == DiagnosticStartupMode.Full;
        internal bool Character => Mode == DiagnosticStartupMode.CharacterOnly || Mode == DiagnosticStartupMode.Full;
        internal bool ObserveGame => Reference || Character;

        internal DiagnosticSettings(ConfigFile config, bool legacyLifecycle)
        {
            const string section = "Diagnostics";
            Mode = config.Bind(section, "DiagnosticStartupMode", DiagnosticStartupMode.Full,
                "Startup isolation mode. A full game restart is required.").Value;
            if (!Enum.IsDefined(typeof(DiagnosticStartupMode), Mode)) Mode = DiagnosticStartupMode.Full;
            Lifecycle = config.Bind(section, "EnableLifecycleLogging", DefaultLogging, "Log startup, reference work and shutdown. Restart to apply.").Value || legacyLifecycle;
            Performance = config.Bind(section, "EnablePerformanceLogging", DefaultLogging, "Measure process, frame and addon work. Restart to apply.").Value;
            Resources = config.Bind(section, "EnableResourceTracking", DefaultLogging, "Count addon-owned resources at sample intervals. Restart to apply.").Value;
            Icons = config.Bind(section, "EnableIconDiagnostics", DefaultLogging, "Summarize passive icon cache outcomes. Restart to apply.").Value;
            Interval = config.Bind(section, "PerformanceSampleIntervalSeconds", 5,
                new ConfigDescription("Interval for diagnostic summaries. Restart to apply.", new AcceptableValueRange<int>(1, 60))).Value;
        }
    }

}
