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
        var target = new ReferenceTargetSettings(config);
        Check(target.Brightness == 2.10f && !target.ShowInsertOutlineToggle, "Reference lighting defaults to 210% with the insert toggle hidden");
        var brightness = config.Bind(ReferenceTargetSettings.Section, ReferenceTargetSettings.BrightnessKey, 210);
        var inserts = config.Bind(ReferenceTargetSettings.Section, ReferenceTargetSettings.InsertOutlineKey, false);
        brightness.Value = 20;
        Check(target.Brightness == .35f, "Reference lighting uses the existing lower bound");
        brightness.Value = 350;
        Check(target.Brightness == 3f, "Reference lighting uses the existing upper bound");
        brightness.Value = 125;
        inserts.Value = true;
        Check(target.Brightness == 1.25f && target.ShowInsertOutlineToggle, "Reference Target settings reflect live changes");
        var simulations = new SimulationSettings(config);
        var runCount = config.Bind("Ballistics Simulator", "Simulation runs", 10);
        Check(simulations.RunCount == 10, "Simulation runs default to ten");
        runCount.Value = 9;
        Check(simulations.RunCount == 10, "Simulation run minimum is ten");
        runCount.Value = 101;
        Check(simulations.RunCount == 100, "Simulation run maximum is one hundred");
        runCount.Value = 37;
        var itemMenus = new ContextMenuSettings(config);
        Check(itemMenus.ShowEmptyMagazineCalibers.Value && itemMenus.ImportMagazinesIntoSimulator.Value,
            "Empty magazine graph shortcut is independently enabled");
        itemMenus.ShowEmptyMagazineCalibers.Value = false;
        Check(itemMenus.ImportMagazinesIntoSimulator.Value && !itemMenus.ShowEmptyMagazineCalibers.Value,
            "Empty magazine switch preserves loaded magazine import");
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
        brightness.Value = 70;
        config.Save();
        Check(new DiagnosticSettings(new ConfigFile(args[0], false), false).Mode == DiagnosticStartupMode.ReferenceOnly,
            "Saved selection reloads on restart");
        var restoredTarget = new ReferenceTargetSettings(new ConfigFile(args[0], false));
        Check(restoredTarget.Brightness == .70f && restoredTarget.ShowInsertOutlineToggle, "Saved Reference Target settings take precedence over defaults");
        var reloaded = new ConfigFile(args[0], false);
        Check(new SimulationSettings(reloaded).RunCount == 37 && !new ContextMenuSettings(reloaded).ShowEmptyMagazineCalibers.Value,
            "Saved count and shortcut preference are restored on restart");
        File.Delete(args[0]);
        Console.WriteLine(checks + " configuration checks passed (" + DiagnosticSettings.Build + ")");
    }
}
