using System;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using AmmoGraph.Client;

internal static class DiagnosticSettingsChecks
{
    static int checks;
    static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        checks++;
    }

    static void Main(string[] args)
    {
        // The managed test runs without a BepInEx chainloader, so initialize its path metadata first.
        typeof(BepInEx.Paths).GetMethod("SetExecutablePath", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(null, new object[] { Path.ChangeExtension(args[0], "exe"), null, null, null });
        var config = new ConfigFile(args[0], false);
        var defaults = new DiagnosticSettings(config, false);
        Check(defaults.Mode == DiagnosticStartupMode.Full && defaults.Interval == 5, "Full and five seconds by default");
        Check(defaults.Lifecycle == DiagnosticSettings.DefaultLogging && defaults.Performance == DiagnosticSettings.DefaultLogging &&
            defaults.Resources == DiagnosticSettings.DefaultLogging && defaults.Icons == DiagnosticSettings.DefaultLogging,
            "Build defaults for all logging switches");
        var expectations = new[]
        {
            (DiagnosticStartupMode.BootstrapOnly, false, false, false, false),
            (DiagnosticStartupMode.ApplicationOnly, true, false, false, false),
            (DiagnosticStartupMode.ReferenceOnly, true, true, false, true),
            (DiagnosticStartupMode.CharacterOnly, true, false, true, true),
            (DiagnosticStartupMode.Full, true, true, true, true)
        };
        var mode = config.Bind("Diagnostics", "DiagnosticStartupMode", DiagnosticStartupMode.Full);
        foreach (var expected in expectations)
        {
            mode.Value = expected.Item1;
            var settings = new DiagnosticSettings(config, false);
            Check(settings.Application == expected.Item2 && settings.Reference == expected.Item3 &&
                settings.Character == expected.Item4 && settings.ObserveGame == expected.Item5, "startup matrix " + expected.Item1);
            Check(defaults.Mode == DiagnosticStartupMode.Full, "Running settings are a startup snapshot");
        }
        foreach (string key in new[] { "EnableLifecycleLogging", "EnablePerformanceLogging", "EnableResourceTracking", "EnableIconDiagnostics" })
            config.Bind("Diagnostics", key, false).Value = false;
        Check(!new DiagnosticSettings(config, false).Recording, "All logging can be turned off in the same binary");
        var legacy = new DiagnosticSettings(config, true);
        Check(legacy.Lifecycle && !legacy.Performance && !legacy.Resources && !legacy.Icons, "Legacy launch flag enables lifecycle only");
        mode.Value = DiagnosticStartupMode.ReferenceOnly;
        config.Save();
        Check(new DiagnosticSettings(new ConfigFile(args[0], false), false).Mode == DiagnosticStartupMode.ReferenceOnly,
            "Saved selection reloads on restart");
        File.Delete(args[0]);
        Console.WriteLine(checks + " diagnostic settings checks passed (" + DiagnosticSettings.Build + ")");
    }
}
