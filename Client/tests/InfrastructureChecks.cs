using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AmmoGraph.Client;
using Newtonsoft.Json;

internal static class InfrastructureChecks
{
    const string Template = "aaaaaaaaaaaaaaaaaaaaaaaa";
    const string Missing = "bbbbbbbbbbbbbbbbbbbbbbbb";
    static int checks;

    static void Main()
    {
        Reference().GetAwaiter().GetResult();
        StateAndStorage();
        ConfiguredTrials();
        NativeStartFailure();
        EditorConfiguration();
        NativeMagazineConfiguration();
        SimulationChart();
        SimulationHpAxis();
        Console.WriteLine(checks + " client infrastructure checks passed");
    }

    static async Task Reference()
    {
        var clock = DateTimeOffset.UtcNow;
        string original = new string('a', 64), changed = new string('b', 64), german = new string('c', 64);
        Graph();
        var transport = new Transport();
        var service = new ReferenceDatasetService(transport, () => clock);
        transport.Responses.Enqueue(Ok("en", original));
        var state = await service.Load("en", false, default);
        Require(state.Status == ReferenceStatus.Ready && state.Catalog.FindCartridge(Template).VariantId == Template &&
            state.Catalog.FindCartridge(Missing) == null, "validated DTOs resolve stable template identifiers");
        var first = state.Catalog;
        var cartridge = first.FindCartridge(Template);
        Require(ReferenceCatalog.DifferingAmmoFields(cartridge, "test", 1, 59, 0, 0, 0).Count == 0 &&
            ReferenceCatalog.DifferingAmmoFields(cartridge, "modded", 1, 60, 0, 0, 0).SequenceEqual(new[] { "Caliber", "Damage" }),
            "effective client differences remain distinct from the intact reference record");
        Require((await service.Load("en", false, default)).Catalog == first && transport.Calls == 1, "fresh conditional cache avoids repeated network requests");
        clock += ReferenceDatasetService.RefreshInterval;
        transport.Responses.Enqueue(new ReferenceResponse(304, Tag(original)));
        Require((await service.Load("en", false, default)).Catalog == first && transport.LastTag == Tag(original),
            "expired cache revalidates with its ETag");

        transport.Responses.Enqueue(Ok("de", german));
        var localized = await service.Load("ge", false, default);
        Require(localized.Catalog.Data.Language == "de" && transport.LastLocale == "de" && transport.LastTag == null,
            "game alias selects another validated locale cache");
        Require(new ClientText("de", localized.Catalog)["Damage"] == "Schaden" &&
            new ClientText("fr")["Native.Completed"] == "Native simulation completed.", "exported localization and local English fallback");
        Require(new ClientText("en")["Editor.Pellets"] == "Pellet hit chance (%)" &&
            new ClientText("de")["Editor.Pellets"] == "Schrot-Trefferchance (%)", "pellet hit chance captions in English and German");
        Require(new ClientText("en")[ClientText.PlatesOverhaulDiagnosticsKey] == ClientText.PlatesOverhaulDiagnosticsMessage &&
            new ClientText("de")[ClientText.PlatesOverhaulDiagnosticsKey].Contains("F12-Menü") &&
            new ClientText("de")[ClientText.PlatesOverhaulDiagnosticsKey].Contains("Enable Diagnostic Logging"),
            "Plates Overhaul diagnostic guidance is localized and identifies the actual setting");

        transport.Responses.Enqueue(Ok("en", changed));
        Require((await service.Load("en", true, default)).Catalog.Data.Revision == changed, "new server revision replaces the locale");
        foreach (var status in new[] { 404, 426, 503, 401 })
        {
            transport.Responses.Enqueue(new ReferenceResponse(status));
            var outcome = await service.Load("en", true, default);
            var expected = status == 404 ? ReferenceStatus.InterfaceMissing : status == 426 ? ReferenceStatus.Incompatible :
                status == 503 ? ReferenceStatus.ServerStarting : ReferenceStatus.SessionUnavailable;
            Require(outcome.Status == expected && outcome.Catalog == null, "HTTP " + status + " does not expose stale reference data");
        }
        transport.Responses.Enqueue(new ReferenceResponse(200, Tag(changed), "{"));
        Require((await service.Load("en", false, default)).Status == ReferenceStatus.InvalidData, "invalid response invalidates earlier cached success");
        transport.Responses.Enqueue(Ok("en", changed, major: 2));
        Require((await service.Load("en", true, default)).Status == ReferenceStatus.Incompatible, "future major is recognized");
        transport.Responses.Enqueue(Ok("en", changed, cappedAsNumber: true));
        Require((await service.Load("en", true, default)).Status == ReferenceStatus.InvalidData, "numeric capped STK is rejected");
        transport.Responses.Enqueue(new ReferenceResponse(200, Tag(original), Dataset("en", changed)));
        Require((await service.Load("en", true, default)).Status == ReferenceStatus.InvalidData, "mismatched ETag and payload revision rejected");
        transport.Responses.Enqueue(null);
        Require((await service.Load("en", true, default)).Status == ReferenceStatus.TransportFailure, "temporary connection failure reported");
    }

    static void Graph()
    {
        var document = Newtonsoft.Json.Linq.JObject.Parse(Dataset("en", new string('a', 64)));
        var rows = (Newtonsoft.Json.Linq.JArray)document["ammunition"];
        var baseline = rows[0];
        baseline["name"] = "9×18 baseline";
        baseline["caliber"] = "9×18 test";
        baseline["caliberId"] = "Caliber9x18";
        var sample = baseline.DeepClone();
        sample["templateId"] = sample["variantId"] = Missing;
        sample["name"] = "Candidate";
        sample["defaultExclusionReason"] = "Configured";
        sample["values"]["Damage"] = 64;
        sample["referenceShotsToKill"]["ShotsToKillClass1"]["state"] = "success";
        sample["referenceShotsToKill"]["ShotsToKillClass1"]["shots"] = 100;
        sample["referenceShotsToKill"]["ShotsToKillClass1"]["successfulRuns"] = 10;
        rows.Add(sample);
        ((Newtonsoft.Json.Linq.JObject)document["metrics"][0])["graphAxis"] = true;
        var reference = new ReferenceCatalog(document.ToObject<ReferenceDataset>(ClientJson.Create()));
        var catalog = new GraphCatalog(reference);
        var preferences = new GraphPreferences { Calibers = new[] { "Caliber9x18" }, Search = "9x18" };
        var localization = new ClientText("en", reference);
        foreach (string language in new[] { "en", "de" })
        {
            var menuLanguage = new ClientText(language);
            Require(menuLanguage["Import.ShowAmmo"] == "AmmoGraph" &&
                menuLanguage["Import.ShowMagazineCalibers"] == "AmmoGraph" &&
                menuLanguage["Import.Simulator"].Length <= 16,
                "compact native item-menu captions in " + language);
            Require(menuLanguage["Editor.ImpactAngleTooltip"].Contains(language == "de" ? "Ricochet-Chance" : "ricochet chance") &&
                menuLanguage["Editor.ImpactAngleTooltip"].Contains("0°"), "impact angle and ricochet explanation in " + language);
        }
        Require(catalog.Selector(preferences).Visible(localization, null).Single().VariantId == Template,
            "graph remains searchable while original exclusions are enforced");
        var hiddenAmmo = catalog.Selector(preferences).Navigate(Missing);
        Require(hiddenAmmo.VariantId == Missing && preferences.Calibers.Length == 1 && preferences.SelectedVariant == Missing &&
            preferences.Search == "" && catalog.Selector(preferences).Visible(localization, Missing).Length == 2 &&
            catalog.Selector(preferences).Visible(localization, null).Length == 1,
            "ID navigation selects the row and reveals an exclusion temporarily");
        Require(catalog.Selector(preferences).Navigate("missing-id") == null && preferences.SelectedVariant == Missing,
            "missing navigation template preserves current selection");
        var included = catalog.Selector(preferences).Visible(localization, Missing);
        var sorted = catalog.Selector(preferences).Sort(included, localization, "ShotsToKillClass1");
        Require(sorted[0].VariantId == Missing && GraphCatalog.Value(sorted[0], "ShotsToKillClass1") == 100 &&
            GraphCatalog.Value(sorted[1], "ShotsToKillClass1") == null &&
            catalog.Display(sorted[1], "ShotsToKillClass1", preferences, localization) == "100+",
            "successful 100 sorts before capped and capped has no numeric coordinate");
        var delta = catalog.Compare(sorted[1], sorted[0], "ShotsToKillClass1");
        var damage = catalog.Compare(sorted[1], sorted[0], "Damage");
        Require(delta.Quality == 1 && !delta.Delta.HasValue && damage.Quality == 1 && damage.Delta == 5,
            "STK and ordinary deltas use direction without inventing numeric caps");
        preferences.XAxis = "UnavailableAxis";
        preferences.YAxis = "DisabledAxis";
        preferences.AxisAttributes = new[] { "Damage" };
        preferences.TooltipAttributes = Array.Empty<string>();
        Require(catalog.TooltipKeys(preferences).SequenceEqual(new[] { "Damage" }),
            "shared tooltip falls back to the effective plotted axes when stored axes are unavailable");
        preferences.TooltipAttributes = new[] { "ShotsToKillClass1", "Damage", "Damage", "missing-metric" };
        Require(catalog.TooltipKeys(preferences).SequenceEqual(new[] { "ShotsToKillClass1", "Damage" }) &&
            catalog.TooltipKeys(preferences).Select(key => catalog.Display(sorted[0], key, preferences, localization))
                .SequenceEqual(new[] { "100", "64" }), "tooltip metrics preserve configured order and display values");
        Require(localization["Editor.Search"] == "Search..." && new ClientText("de")["Editor.Search"] == "Suchen...",
            "all template pickers share a short localized search placeholder");
        Require(GraphCatalog.AmmoPickerStat(catalog, reference.FindCartridge(Missing), "Damage", "Editor.DamageAbbreviation",
                preferences, localization) == "DMG 64" &&
            GraphCatalog.AmmoPickerStat(catalog, reference.FindCartridge("missing-cartridge"), "Damage", "Editor.DamageAbbreviation",
                preferences, localization) == "DMG —", "picker and result heading share cartridge reference formatting and a missing value");
        var failedRow = (Newtonsoft.Json.Linq.JObject)sample.DeepClone();
        failedRow["referenceShotsToKill"]["ShotsToKillClass1"]["state"] = "failed";
        failedRow["referenceShotsToKill"]["ShotsToKillClass1"]["shots"] = Newtonsoft.Json.Linq.JValue.CreateNull();
        var failed = failedRow.ToObject<ReferenceAmmo>(ClientJson.Create());
        var missingRow = (Newtonsoft.Json.Linq.JObject)sample.DeepClone();
        missingRow["referenceShotsToKill"] = new Newtonsoft.Json.Linq.JObject();
        var missing = missingRow.ToObject<ReferenceAmmo>(ClientJson.Create());
        Require(catalog.Display(failed, "ShotsToKillClass1", preferences, localization) == localization["Graph.FailedStk"] &&
            catalog.Display(missing, "ShotsToKillClass1", preferences, localization) == "—" &&
            catalog.Compare(failed, sorted[0], "ShotsToKillClass1") == null &&
            catalog.Compare(sorted[0], missing, "ShotsToKillClass1") == null &&
            catalog.DeltaText(catalog.Compare(sorted[1], sorted[0], "ShotsToKillClass1")).Trim() == "↓",
            "table STK values preserve failure, missing data and direction without fabricated differences");
        preferences.Calibers = Array.Empty<string>();
        preferences.CaliberSelectionInitialized = true;
        catalog.Initialize(preferences);
        Require(preferences.Calibers.Length == 0, "intentional clear remains clear on reference reload");
        preferences.PersonalCaliberNames["9x18"] = "Personal";
        Require(catalog.CaliberName(sorted[0], preferences, localization) == "Personal", "personal caliber names retain stable identifiers");
        preferences.Search = "unrelated";
        preferences.CaliberSearch = "unrelated";
        Require(catalog.Selector(preferences).NavigateCalibers(new[] { "Caliber9x18", "unavailable" }) &&
            preferences.Calibers.SequenceEqual(new[] { "Caliber9x18" }) && preferences.Search == "" && preferences.CaliberSearch == "" &&
            preferences.SelectedVariant == null && preferences.CaliberSelectionInitialized,
            "magazine navigation selects available compatible caliber groups and clears unrelated search");
        preferences.IncludedDefaultTemplates = new[] { Missing };
        preferences.Calibers = new[] { "Caliber9x18" };
        Require(catalog.Selector(preferences).Visible(localization, null).Length == 2, "default exclusions are reversible");
        var variant = baseline.DeepClone();
        variant["templateId"] = variant["variantId"] = "cccccccccccccccccccccccc";
        variant["caliberId"] = "Caliber12g:load";
        variant["variant"] = "load";
        rows.Add(variant);
        var pellet = variant.DeepClone();
        pellet["variantId"] = "cccccccccccccccccccccccc:pellet";
        pellet["caliberId"] = "Caliber12g:pellet";
        pellet["variant"] = "pellet";
        rows.Add(pellet);
        var multi = new GraphCatalog(new ReferenceCatalog(document.ToObject<ReferenceDataset>(ClientJson.Create())));
        preferences.ShowPellets = false;
        Require(multi.Selector(preferences).NavigateCalibers(new[] { "Caliber9x18", "Caliber12g" }) &&
            preferences.Calibers.SequenceEqual(new[] { "Caliber12g:load", "Caliber9x18" }),
            "multi-caliber magazine navigation honors whole-cartridge and pellet visibility");
        preferences.ShowPellets = true;
        preferences.ExcludedCalibers = new[] { "Caliber9x18" };
        Require(multi.Selector(preferences).NavigateCalibers(new[] { "Caliber9x18", "Caliber12g" }) &&
            preferences.Calibers.SequenceEqual(new[] { "Caliber12g:load", "Caliber12g:pellet" }),
            "magazine navigation honors exclusions and selects enabled pellet variant");
    }

    static void ConfiguredTrials()
    {
        int configured = 100;
        var adapter = new Adapter(() => true);
        using (var service = new SimulationApplicationService(() => adapter, () => true, _ => true, () => configured))
        {
            var request = new SimulationRequest(new[] { Template }, Array.Empty<EquipmentSpec>(), "Eyes");
            service.SetDraft(request);
            Require(service.Start() && service.ActiveRequest.RunCount == 100 && request.RunCount == 10,
                "F12 count captured in active launch snapshot");
            configured = 11;
            Require(service.SynchronizeRunCount() && service.Draft.RunCount == 11 && service.ActiveRequest.RunCount == 100,
                "F12 change updates next draft and leaves active count intact");
            for (int step = 0; step < 20; step++) service.Advance();
            var result = service.MostRecentResult;
            Require(!service.Running && result?.Runs.Count == 100 && result.Request.RunCount == 100 && service.ResultOutdated,
                "100-run execution finishes and changed count invalidates the displayed result");
            var copy = JsonConvert.DeserializeObject<SimulationResult>(JsonConvert.SerializeObject(result));
            Require(WorkspaceStore.IsCompleted(copy) && copy.Request.RunCount == 100 && copy.KillPercent == 0,
                "100-run persisted completed result remains valid");
            Require(!WorkspaceStore.IsCompleted(new SimulationResult(result.Adapter, result.LoadedDataProvenance, result.ReferencePose, result.Assumptions,
                    result.Request, SimulationStatus.Completed, null, result.Runs.Take(99))),
                "99 observations cannot complete a 100-run request");
            Require(service.Start(), "next launch uses new count");
            for (int step = 0; step < 3; step++) service.Advance();
            Require(service.MostRecentResult?.Runs.Count == 11 && service.CanShowResults, "nonmultiple-of-five count completes exactly");
        }
    }

    static void NativeStartFailure()
    {
        var adapter = new Adapter(() => true);
        using (var service = new SimulationApplicationService(() => adapter, () => true, _ => true))
        {
            service.SetDraft(new SimulationRequest(new[] { Template }, Array.Empty<EquipmentSpec>(), "Eyes"));
            adapter.StartFailure = new Exception("Native start failed", new Exception("Injected external dependency failure"));
            Require(!service.Start() && !service.Running && service.Issue == "Native.Failed" &&
                service.IssueDetail == "Injected external dependency failure",
                "Unexpected native start errors publish their underlying cause instead of escaping the UI");
            adapter.StartFailure = null;
            Require(service.Start(), "A native start error leaves the application ready for a retry");
            service.Advance();
            service.Advance();
            Require(service.LastAttempt?.Status == SimulationStatus.Completed,
                "Retry after an unexpected native start error completes");
        }
    }

    static void StateAndStorage()
    {
        var request = new SimulationRequest(new[] { Template }, Array.Empty<EquipmentSpec>(), "Eyes");
        var another = new SimulationRequest(new[] { Missing }, Array.Empty<EquipmentSpec>(), "Eyes");
        bool context = true;
        var adapter = new Adapter(() => context);
        var simulation = new SimulationApplicationService(() => adapter, () => context, id => id == Template);
        var app = new ApplicationState(new LocalWorkspace(), simulation);
        app.Navigate(new NavigationRequest(Template, request));
        app.Graph.Search = "مقارنة";
        Require(!simulation.Running && app.Graph.SelectedVariant == Template && app.TakeNavigation().Simulation == request,
            "screen-independent navigation updates draft without starting native work");
        Require(simulation.Start() && simulation.FinishedRuns == 0, "manual application start");
        simulation.SetDraft(another);
        simulation.Advance();
        Require(simulation.FinishedRuns == 5 && simulation.Running && simulation.MostRecentResult == null,
            "progress visible until cleanup publishes terminal result");
        simulation.Advance();
        var complete = simulation.MostRecentResult;
        Require(complete?.Runs.Count == 10 && complete.Request == request && simulation.ResultOutdated, "execution snapshot survives draft edits");
        Require(simulation.ValidateDraft() == "Native.MissingTemplate" && TemplateReferences.Missing(another, id => id == Template).Single() == Missing,
            "missing loaded template detected without editing request");

        simulation.SetDraft(request);
        Require(!simulation.CanShowResults, "returning to the previous input after an invalidation still requires a successful run");
        Require(simulation.Start(), "start a second execution");
        simulation.Cancel();
        simulation.Advance();
        Require(simulation.LastAttempt.Status == SimulationStatus.Cancelled && simulation.MostRecentResult == complete &&
            simulation.Draft == request && !simulation.CanShowResults, "cancellation leaves invalidation and completed observations intact");
        Require(simulation.Start(), "start a context-loss execution");
        context = false;
        simulation.Advance();
        Require(simulation.LastAttempt.Status == SimulationStatus.ContextLost && simulation.MostRecentResult == complete,
            "native context-loss status is forwarded");
        context = true;
        adapter.Unsupported = true;
        Require(!simulation.Start() && simulation.Issue == "Native.Unsupported", "unsupported adapter surfaced separately");

        app.KeepResult("past", complete);
        app.PutPreset("p1", "First", request);
        app.PutPreset("p2", "Second", another);
        app.PutPreset("p1", "Edited", another);
        app.SelectedPreset = "p2";
        app.SetComparison(new[] { "past" });
        app.Graph.ExcludedMagazines = new[] { Missing };
        app.ProtectionTilePicker = true;
        var snapshot = app.Snapshot();
        var restoredEligibility = new ApplicationState(ClientJson.Read<LocalWorkspace>(ClientJson.Write(snapshot), 128),
            new SimulationApplicationService(() => null, () => true, _ => true));
        Require(restoredEligibility.Simulation.MostRecentResult != null && !restoredEligibility.Simulation.CanShowResults,
            "workspace restore retains the invalidation latch and its immutable result");
        adapter.Unsupported = false;
        Require(simulation.Start(), "replacement request starts after the fault is removed");
        simulation.Advance();
        simulation.Advance();
        Require(simulation.CanShowResults && !simulation.ResultOutdated, "successful matching replacement unlocks results");
        simulation.SetDraft(ClientJson.Read<SimulationRequest>(ClientJson.Write(request), 32));
        Require(simulation.CanShowResults, "an independently reconstructed matching request retains access");
        app.Graph.ExcludedMagazines[0] = Template;
        app.Graph.Search = "later edit";

        string directory = Path.Combine(Path.GetTempPath(), "AmmoGraph-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new WorkspaceStore(directory);
            Require(store.Save(snapshot) == StorageStatus.Saved, "persistent workspace save");
            string file = Path.Combine(directory, "workspace.json");
            var originalResult = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["LatestSimulation"];
            snapshot.ReferenceYaw = 35;
            Require(store.Save(snapshot) == StorageStatus.Saved &&
                Newtonsoft.Json.Linq.JToken.DeepEquals(originalResult, Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["LatestSimulation"]),
                "camera-only save preserves the serialized immutable result");
            string valid = File.ReadAllText(file);
            var timestamp = File.GetLastWriteTimeUtc(file);
            string future = valid.Replace("\"SchemaVersion\":2", "\"SchemaVersion\":9");
            Require(future.Length == valid.Length && future != valid, "same-size external workspace modification fixture");
            File.WriteAllText(file, future);
            File.SetLastWriteTimeUtc(file, timestamp);
            Require(store.Save(snapshot) == StorageStatus.Incompatible && File.ReadAllText(file) == future,
                "cached workspace validation detects external changes even with matching size and timestamp");
            File.WriteAllText(file, valid);
            var versionOne = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file));
            versionOne["SchemaVersion"] = 1;
            File.WriteAllText(file, versionOne.ToString());
            var loaded = store.Load();
            var restored = new ApplicationState(loaded.Workspace,
                new SimulationApplicationService(() => adapter, () => context, id => id == Template));
            Require(loaded.Status == StorageStatus.Ready && loaded.Workspace.SchemaVersion == LocalWorkspace.CurrentSchema &&
                restored.Graph.Search == "مقارنة" &&
                restored.Presets.Count == 2 && restored.Results[0].Result.Request.FiringOrder[0] == Template &&
                restored.Presets[0].Request.FiringOrder[0] == Missing && restored.SelectedPreset == "p2" &&
                restored.ComparisonResults[0] == "past" && restored.Graph.ExcludedMagazines.SequenceEqual(new[] { Missing }), "restoration preserves graph, missing-template presets and immutable history");
            Require(restored.ProtectionTilePicker && restored.Snapshot().ProtectionTilePicker,
                "global Protection picker layout survives persistence and reconstruction");
            var preciseTarget = new PreciseTargetSelection(PreciseTargetSelection.CurrentVersion, "installed pose", new string('b', 64),
                new TargetPoint(0, 0, 4), new TargetPoint(0, 0, -1), "native chest", new TargetPoint(0, 0, 0),
                new TargetPoint(0, 0, 1), PreciseTargetSelection.VisualRevision(request.Equipment));
            var precise = new SimulationRequest(request.FiringOrder, request.Equipment, request.HitZone, request.Approach,
                request.PelletHitPercent, request.Seed, request.MagazineTemplate, request.EditorPattern, request.ImportedMagazineCapacity,
                request.NativePattern, TargetSelectionKind.Precise, preciseTarget);
            var stale = EditorDraft.WithEquipment(precise, new[] { new EquipmentSpec("Headwear", "different helmet") });
            var preciseStore = new WorkspaceStore(Path.Combine(directory, "precise"));
            restored.PutPreset("precise", "Precise", precise);
            restored.Simulation.SetDraft(stale);
            Require(!restored.ShowPlateOutline && !restored.ShowIntegratedOutline, "legacy workspace defaults to hidden outlines");
            var oldPlatePreference = new ApplicationState(new LocalWorkspace { ShowPlateOutline = true },
                new SimulationApplicationService(() => null, () => true, _ => true));
            Require(oldPlatePreference.ShowPlateOutline && !oldPlatePreference.ShowIntegratedOutline,
                "an older plate preference does not enable insert outlines");
            restored.ShowPlateOutline = true;
            restored.ShowIntegratedOutline = true;
            Require(restored.SetReferenceYaw(-33) && restored.ReferenceYaw == 327 &&
                !restored.SetReferenceYaw(687) && ReferenceEquals(restored.Simulation.Draft, stale),
                "cosmetic yaw normalizes without editing the saved native ray");
            Require(restored.SetReferenceRotation(327, -75) && restored.ReferencePitch == 285 &&
                !restored.SetReferenceRotation(687, 645) && ReferenceEquals(restored.Simulation.Draft, stale),
                "cosmetic pitch normalizes and preserves the immutable target");
            Require(preciseStore.Save(restored.Snapshot()) == StorageStatus.Saved, "workspace saves precise presets and invalidated drafts");
            var mixed = preciseStore.Load();
            Require(mixed.Status == StorageStatus.Ready && mixed.Workspace.Draft.TargetKind == TargetSelectionKind.Precise &&
                !mixed.Workspace.Draft.TargetMatchesEquipment && mixed.Workspace.Presets.Single(value => value.Id == "precise")
                    .Request.PreciseTarget.RayOrigin.Z == 4 && mixed.Workspace.Results[0].Result.Request.TargetKind == TargetSelectionKind.Legacy,
                "workspace restores precise data and legacy history while stale equipment still blocks the precise request");
            var yawState = new ApplicationState(mixed.Workspace, new SimulationApplicationService(() => null, () => true, _ => true));
            Require(yawState.ShowPlateOutline && yawState.ShowIntegratedOutline &&
                ReferenceEquals(yawState.Simulation.Draft, mixed.Workspace.Draft),
                "workspace restores explicit outline choices independently of the precise request");
            Require(yawState.ReferencePitch == 285 && oldPlatePreference.ReferencePitch == null &&
                yawState.SetReferenceRotation(327, float.NaN) && yawState.ReferencePitch == null &&
                !yawState.SetReferenceRotation(327, null), "workspace restores pitch, defaults legacy pitch and ignores non-finite angles");
            Require(yawState.SetReferenceRotation(327, 90) && yawState.SetReferenceRotation(null, null) &&
                yawState.ReferenceYaw == null && yawState.ReferencePitch == null && ReferenceEquals(yawState.Simulation.Draft, mixed.Workspace.Draft),
                "camera reset clears both view angles without editing the target");
            yawState.SetReferenceRotation(327, null);
            Require(yawState.ReferenceYaw == 327 && yawState.Simulation.Draft.PreciseTarget.RayOrigin.Z == 4 &&
                yawState.SetReferenceYaw(float.PositiveInfinity) && yawState.ReferenceYaw == null &&
                !yawState.SetReferenceYaw(float.NaN), "workspace restores yaw and ignores non-finite cosmetic values");
            Require(store.Save(app.Snapshot()) == StorageStatus.Saved, "atomic replacement creates previous copy");
            File.WriteAllText(file, "{broken");
            Require(store.Load().Status == StorageStatus.Recovered && store.Load().Workspace.Graph.Search == "مقارنة",
                "corrupt primary recovers the previous valid revision");
            Require(store.Save(snapshot) == StorageStatus.Saved && Directory.GetFiles(directory, "*.damaged-*").Length == 1,
                "saving after recovery preserves damaged primary");
            File.WriteAllText(file, "{\"Graph\":{\"Search\":\"legacy\"}}");
            Require(store.Load().Workspace.Graph.Search == "legacy" && store.Load().Workspace.SchemaVersion == LocalWorkspace.CurrentSchema,
                "versionless prototype settings are migrated");
            File.WriteAllText(file, "{\"Graph\":{\"AxisAttributes\":[\"Damage\"],\"YAxisAttributes\":[\"PenetrationPower\"],\"XAxis\":\"Damage\",\"YAxis\":\"PenetrationPower\"}}");
            var axes = store.Load().Workspace.Graph;
            Require(axes.AxisAttributes.SequenceEqual(new[] { "Damage", "PenetrationPower" }) &&
                axes.XAxis == "Damage" && axes.YAxis == "PenetrationPower", "legacy axes merge into a shared set with independent selections");
            File.WriteAllText(file, "{\"Graph\":{\"AxisAttributes\":[\"Damage\"],\"YAxisAttributes\":[]}}");
            Require(store.Load().Workspace.Graph.AxisAttributes.Length == 0, "an empty legacy axis list preserves the default all-axis set");
            File.WriteAllText(file, "{\"schemaVersion\":999}");
            Require(store.Load().Status == StorageStatus.Incompatible && store.Save(snapshot) == StorageStatus.Incompatible,
                "future schema and historical file preserved");
            Require(new WorkspaceStore(file).Save(snapshot) == StorageStatus.WriteFailed && File.Exists(file),
                "failed write leaves existing file intact");
        }
        finally { Directory.Delete(directory, true); }
    }

    static void NativeMagazineConfiguration()
    {
        const string magazine = "cccccccccccccccccccccccc";
        var old = new SimulationRequest(new[] { Template, Missing, Template }, Array.Empty<EquipmentSpec>(), "Eyes",
            ImpactApproach.Above, 42, 4, magazine, null, 30);
        var cells = new[] { new CartridgeGroup(Template, 1), null, new CartridgeGroup(Missing, 3), null, new CartridgeGroup(Template, 2) };
        var pattern = new NativeMagazinePattern(cells, 1, 2);
        cells[1] = cells[0];
        Require(pattern.Cells.Count == 5 && pattern.Cells[1] == null && pattern.Cells[3] == null && pattern.HasRepeatingAmmo &&
            pattern.Section(4) == 0 && pattern.Section(3) == 1 && pattern.Section(1) == 2,
            "native magazine preserves nullable positions and asymmetric section boundaries");
        var cleared = pattern.WithCell(2, null);
        Require(!cleared.HasRepeatingAmmo && cleared.Cells[0].Count == 1 && cleared.Cells[4].Count == 2 &&
            !pattern.Retain(id => id == Template).HasRepeatingAmmo && pattern.Cells[2].Count == 3,
            "clearing or filtering a cartridge preserves other cell positions, counts and the source pattern");
        var edited = EditorDraft.WithNativePattern(old, magazine, pattern, old.FiringOrder);
        var target = EditorDraft.WithTarget(edited, "NeckFront", ImpactApproach.Front, 50);
        var persisted = ClientJson.Read<SimulationRequest>(ClientJson.Write(target), 64);
        Require(persisted.NativePattern.TopCount == 1 && persisted.NativePattern.BottomCount == 2 &&
            persisted.NativePattern.Cells[1] == null && persisted.NativePattern.Cells[2].Count == 3 &&
            persisted.FiringOrder.SequenceEqual(old.FiringOrder) && old.NativePattern == null && old.ImportedMagazineCapacity == 30,
            "native pattern and exact firing order round-trip while a historical partial request stays intact");
        var preferredOrder = new[] { "A", "B", "C" };
        Require(EditorDraft.InitialCaliber(preferredOrder, new[] { "B" }, new[] { "A", "B" }) == "B" &&
            EditorDraft.InitialCaliber(preferredOrder, new[] { "B", "A" }, new[] { "B", "A" }) == "A" &&
            EditorDraft.InitialCaliber(preferredOrder, new[] { "C" }, new[] { "B", "A" }) == "A",
            "initial caliber prefers eligible graph selections in graph order, then falls back to the effective catalog");
        var many = EditorDraft.WithMagazine(old, Enumerable.Range(0, 7).Select(i => i % 2 == 0 ? Template : Missing), magazine);
        Require(EditorDraft.LegacyPatternCandidate(many) == null && many.FiringOrder.Count == 7,
            "an unrepresentable legacy order is not truncated to five cells");
        bool rejected = false;
        try { new NativeMagazinePattern(cells, 3, 2); }
        catch (ArgumentException) { rejected = true; }
        Require(rejected, "native partition must allocate at least one repeating cell");
    }

    static string Tag(string revision) => "\"" + revision + "\"";

    static void EditorConfiguration()
    {
        const string fixtureMagazine = "cccccccccccccccccccccccc";
        var mutableOrder = new[] { Template, Missing, Template };
        var import = new MagazineImport(fixtureMagazine, 30, mutableOrder);
        mutableOrder[0] = Missing;
        var draft = EditorDraft.Import(EditorDraft.Empty, import);
        Require(draft.FiringOrder.SequenceEqual(new[] { Template, Missing, Template }) && draft.ImportedMagazineCapacity == 30 &&
            draft.FiringOrder.Count < draft.ImportedMagazineCapacity && draft.EditorPattern == null,
            "partial magazine import preserves capacity and exact detached order");
        Require(EditorDraft.Import(draft, new MagazineImport(fixtureMagazine, 30, Array.Empty<string>())).FiringOrder.Count == 0 &&
            EditorDraft.CartridgeId(Template + ":pellet") == Template && EditorDraft.CartridgeId(Template) == Template,
            "empty import remains empty and pellet variants resolve to the physical cartridge");
        var pattern = new MagazinePattern(new[] { new CartridgeGroup(Template, 1) },
            new[] { new CartridgeGroup(Missing, 1), new CartridgeGroup(Template, 2) },
            new[] { new CartridgeGroup(Missing, 1) }, 6);
        var patterned = EditorDraft.ApplyPattern(draft, pattern);
        Require(patterned.FiringOrder.SequenceEqual(new[] { Template, Missing, Template, Template, Missing, Missing }) &&
            patterned.EditorPattern == pattern && patterned.ImportedMagazineCapacity == 30,
            "pattern reserves the explicit end, trims the last middle repetition and retains imported capacity");
        var emptyMiddle = new MagazinePattern(pattern.Start, null, pattern.End, 6);
        Require(EditorDraft.ApplyPattern(draft, emptyMiddle).FiringOrder.Count == 0 &&
            EditorDraft.ApplyPattern(draft, emptyMiddle).EditorPattern == emptyMiddle,
            "incomplete pattern remains editable without an executable sequence");
        var plate = new EquipmentSpec("front", Template, 30, 40, true, 50, null, null);
        var back = new EquipmentSpec("back", Missing);
        var vest = new EquipmentSpec("vest", Template, children: new[] { plate, back });
        var head = new EquipmentSpec("head", Missing);
        var roots = new[] { vest, head };
        var path = new[] { vest.Slot, plate.Slot };
        var worn = EditorDraft.WithCondition(plate, 17, 26);
        var changed = EditorDraft.Replace(roots, path, EditorDraft.WithToggle(worn, false));
        var withCondition = EditorDraft.Replace(roots, path, worn);
        Require(vest.VisualKey == withCondition[0].VisualKey && vest.VisualKey != changed[0].VisualKey &&
            worn.ForArtwork().Durability == null && worn.ForArtwork().MaxDurability == null &&
            worn.ForArtwork().OriginalMaxDurability == null && worn.Durability == 17,
            "visual equipment key ignores detached condition and preserves nested visible toggles");
        var destroyed = EditorDraft.Replace(withCondition, path, EditorDraft.WithCondition(worn, 0, 26));
        Require(EquipmentSpec.SameCoverage(vest, withCondition[0], float.Epsilon) &&
            !EquipmentSpec.SameCoverage(withCondition[0], destroyed[0], float.Epsilon) &&
            destroyed[0].VisualKey == withCondition[0].VisualKey,
            "coverage invalidates when a nested plate is destroyed while its artwork stays current");
        Require(EditorDraft.At(roots, path).Durability == 30 && EditorDraft.At(changed, path).Durability == 17 &&
            EditorDraft.At(changed, path).MaxDurability == 26 && EditorDraft.At(changed, path).OriginalMaxDurability == 50 &&
            EditorDraft.At(changed, path).Toggle == false && changed[0].Children[1] == back && changed[1] == head,
            "nested immutable edits preserve parent context, siblings and all three condition values");
        bool rejected = false;
        try { EditorDraft.WithCondition(worn, 51, 51); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Require(rejected && EditorDraft.At(EditorDraft.Replace(changed, path, null), path) == null,
            "editor rejects excess durability and can remove a specific optional branch");
        var target = EditorDraft.WithTarget(EditorDraft.WithEquipment(patterned, changed), "NeckFront", ImpactApproach.Front, 35);
        var roundTrip = ClientJson.Read<SimulationRequest>(ClientJson.Write(target), 64);
        Require(roundTrip.FiringOrder.SequenceEqual(target.FiringOrder) && roundTrip.EditorPattern.Expand().SequenceEqual(target.FiringOrder) &&
            EditorDraft.At(roundTrip.Equipment, path).MaxDurability == 26 && roundTrip.HitZone == "NeckFront" &&
            roundTrip.Approach == ImpactApproach.Front && roundTrip.PelletHitPercent == 35 && roundTrip.RunCount == 10,
            "serialized editor configuration keeps explicit order, pattern, nested condition and target values");
        Require(TemplateReferences.Missing(target, id => id != Missing).Contains(Missing), "unavailable template remains in its serialized draft");
        var retained = EditorDraft.ForCaliber(target, false, _ => true);
        var cleared = EditorDraft.ForCaliber(target, true, id => id == Template);
        Require(retained.MagazineTemplate == null && retained.FiringOrder.SequenceEqual(target.FiringOrder) &&
            retained.EditorPattern == target.EditorPattern && retained.HitZone == target.HitZone &&
            cleared.FiringOrder.Count == 0 && cleared.EditorPattern == null && cleared.MagazineTemplate == fixtureMagazine &&
            ReferenceEquals(EditorDraft.ForCaliber(target, true, _ => true), target),
            "caliber proposal clears only the incompatible magazine or loading data");
        var simulation = new SimulationApplicationService(() => null, () => true, _ => true);
        var state = new ApplicationState(new LocalWorkspace(), simulation);
        simulation.SetDraft(target);
        state.Navigate(new NavigationRequest(import));
        Require(state.TakeNavigation().Magazine == import && simulation.Draft.FiringOrder.SequenceEqual(import.FiringOrder) &&
            simulation.Draft.HitZone == target.HitZone && simulation.Draft.Equipment[0] == target.Equipment[0] && !simulation.Running,
            "magazine navigation edits only magazine values and retains target and equipment");
        Require(state.TakeNavigation() == null, "detached magazine navigation is consumed once");
        var afterImport = simulation.Draft;
        state.Navigate(new NavigationRequest(variantId: Missing));
        Require(state.TakeNavigation().VariantId == Missing && ReferenceEquals(simulation.Draft, afterImport),
            "ammunition navigation cannot replace the physical magazine or simulator draft");
        state.SimulatorCaliber = "Caliber9x19PARA";
        state.SimulatorRightSide = state.SimulatorHeadDetail = true;
        var restored = ClientJson.Read<LocalWorkspace>(ClientJson.Write(state.Snapshot()), 64);
        Require(restored.SimulatorCaliber == state.SimulatorCaliber && restored.SimulatorRightSide && restored.SimulatorHeadDetail &&
            restored.Graph.Calibers.Length == 0 && restored.Draft.FiringOrder.SequenceEqual(import.FiringOrder),
            "simulator caliber and target presentation round-trip independently from graph filters");
    }
    static ReferenceResponse Ok(string language, string revision, int major = 1, bool cappedAsNumber = false) =>
        new ReferenceResponse(200, Tag(revision), Dataset(language, revision, major, cappedAsNumber));

    static string Dataset(string language, string revision, int major = 1, bool cappedAsNumber = false) =>
        JsonConvert.SerializeObject(new
        {
            interfaceMajor = major, interfaceMinor = 0, serverVersion = "0.25.5", minimumSptVersion = "4.1.6", revision, language,
            languages = new[] { new { id = "en", name = "English" }, new { id = "de", name = "Deutsch" } },
            metrics = new[] {
                new { id = "Damage", label = "Damage", representation = "number", betterDirection = 1 },
                new { id = "ShotsToKillClass1", label = "STK", representation = "referenceStk", betterDirection = -1 }
            },
            ammunition = new[] { new {
                templateId = Template, variantId = Template, caliberId = "test", name = "Ammo", caliber = "Test",
                variant = "cartridge", values = new { Damage = 59 },
                referenceShotsToKill = new { ShotsToKillClass1 = new
                    { state = "capped", shots = cappedAsNumber ? (int?)100 : null, successfulRuns = 1 } }
            } },
            armor = Array.Empty<object>(), carriers = Array.Empty<object>(),
            defaults = new {
                caliberNames = new Dictionary<string,string>(), excludedCalibers = Array.Empty<string>(),
                excludedTemplateIds = Array.Empty<string>(), excludedNameMarkers = Array.Empty<string>()
            },
            text = new { Damage = language == "de" ? "Schaden" : "Damage" }
        });

    static SimulationResult Completed(SimulationRequest request, SimulationStatus status)
    {
        var runs = status != SimulationStatus.Completed ? Array.Empty<MagazineResult>() : Enumerable.Range(1, request.RunCount).Select(index =>
            new MagazineResult(index, index, SimulationStatus.Completed, null, new[] {
                new CartridgeResult(1, Template, 59, 440, 381, true, 1, 0, 0, Array.Empty<BodyHealth>(), Array.Empty<ArmorObservation>(),
                    Array.Empty<ProjectileObservation>(), Array.Empty<ImpactObservation>())
            })).ToArray();
        return new SimulationResult("fixture", "loaded sampled fingerprint", "pose", Array.Empty<string>(), request, status, null, runs);
    }

    static void SimulationChart()
    {
        var sequence = new[] { Template, Missing, Template, Missing };
        var request = new SimulationRequest(sequence, Array.Empty<EquipmentSpec>(), "Eyes");
        var runs = Enumerable.Range(1, 10).Select(index =>
        {
            int fired = index <= 3 ? 2 : index <= 6 ? 3 : 4;
            var shots = Enumerable.Range(1, fired).Select(shot => ChartCartridge(shot, sequence[shot - 1],
                index > 6 || (shot < fired), (shot > 1), index == 10 && shot == 4, index)).ToArray();
            return new MagazineResult(index, index, SimulationStatus.Completed, null, shots);
        }).ToArray();
        var result = new SimulationResult("fixture", "local", "reference", Array.Empty<string>(), request,
            SimulationStatus.Completed, null, runs, measuredImpactHealthLoss: true, measuredArmorContacts: true);
        var chart = new SimulationChartData(result);
        var final = chart.Shots[3];
        Require(chart.Shots.Select(shot => shot.Template).SequenceEqual(sequence) && chart.Shots.Select(shot => shot.Fired).SequenceEqual(new[] { 10, 10, 7, 4 }),
            "chart retains the mixed firing order and excludes post-death observations from fired samples");
        Require(final.Damage == 7.5 && final.Blunt == 2.25 && final.Impact == 5.25 && final.Blunt + final.Impact == final.Damage &&
            final.Cumulative == 30 && final.Cohort == 10 && result.Cartridges[3].MeanCumulativeDamage == 37.5,
            "stack adds native applied components and cumulative uses the original cohort rather than conditional samples");
        Require(chart.Shots[0].Penetration == 0 && chart.Shots[0].PenetrationSamples == 10 && final.Penetrations == 3 &&
            final.PenetrationSamples == 3 && final.Penetration == 100 && final.Roots == 8 && final.Selected == 4,
            "penetration excludes inapplicable cartridges and does not divide by pellet count");
        Require(chart.Armor.Length == 2 && chart.Armor[0].Initial.Percent == 50 && chart.Armor[0].Initial.RepairMax == 40 &&
            final.Armor[chart.Armor[0].Id].Durability == 0 && final.Armor[chart.Armor[0].Id].Samples == 4 &&
            final.Armor[chart.Armor[1].Id].Durability == 30,
            "armor preserves nested paths, repair caps, initial condition, unchanged components and depletion");
        Require(result.SuccessfulKills == 6 && result.SurvivingTargets == 4 && result.KillPercent == 60 &&
            result.MeanDeathShot == 2.5 && result.MinimumDeathShot == 2 && result.MaximumDeathShot == 3 && chart.LethalMarkers.Select(marker => marker.Shot).SequenceEqual(new[] { 2d, 2.5, 3d }) &&
            chart.Shots.Length == 4, "native lethal markers retain their exact coordinates and survivors define the actual plot extent");
        var trial = new SimulationChartData(result, runs[0]);
        Require(trial.LethalMarkers.Length == 1 && trial.LethalMarkers[0].Shot == 2 &&
            trial.LethalMarkers[0].Id == SimulationChartData.TrialDeath && trial.Shots.Length == 2 &&
            trial.Armor.Length == 1 && trial.Armor[0].Path == "ArmorVest/Plate" &&
            trial.Shots[0].Armor.ContainsKey(trial.Armor[0].Id),
            "individual extent excludes unfired rounds and the first condition is available before the first actual contact");
        var survivor = new SimulationChartData(result, runs[9]);
        Require(survivor.LethalMarkers.Length == 0 && survivor.Shots.Length == 4 && survivor.Shots[3].Damage == 0,
            "a legitimate fired miss remains visible and a surviving trial has no lethal marker");
        var early = new SimulationResult("fixture", "local", "reference", Array.Empty<string>(), request,
            SimulationStatus.Completed, null, Enumerable.Range(1, 10).Select(index => new MagazineResult(index, index,
            SimulationStatus.Completed, null, Enumerable.Range(1, 2).Select(shot => ChartCartridge(shot, sequence[shot - 1],
            shot < 2, false, false, index)))), measuredImpactHealthLoss: true, measuredArmorContacts: true);
        var tied = new SimulationChartData(early);
        Require(tied.LethalMarkers.Length == 1 && tied.LethalMarkers[0].Shot == 2 &&
            tied.LethalMarkers[0].Id == SimulationChartData.TrialDeath && tied.Shots.Length == 2 &&
            early.Request.FiringOrder.Count == 4, "identical aggregate deaths use one lethal marker and omit only globally unfired positions");
        var unprotected = Completed(new SimulationRequest(new[] { Template }, Array.Empty<EquipmentSpec>(), "Eyes"), SimulationStatus.Completed);
        Require(new SimulationChartData(unprotected).LethalMarkers.Length == 0 && new SimulationChartData(unprotected).Shots.Length == 1,
            "an unprotected surviving cohort shows all actual shots and no lethal markers");
        var options = new SimulationChartPreferences();
        options.Set(SimulationChartData.Cumulative, false);
        Require(chart.HpMaximum(options) == 50, "small visible stacks use the 50 HP floor");
        options.Set("armor/never-present", false);
        options.SetAll(new[] { SimulationChartData.Blunt, SimulationChartData.Impact, SimulationChartData.Cumulative,
            chart.Armor[0].Id, chart.Armor[1].Id }, false);
        options.Set(chart.Armor[1].Id, true);
        options.Set(SimulationChartData.MeanDeath, false);
        options.Set(tied.LethalMarkers[0].Id, false);
        Require(options.Visible(chart.Armor[1].Id) && !options.Visible(chart.Armor[0].Id) && chart.HpMaximum(options) == 50 &&
            !options.Visible("armor/never-present") && options.Visible(SimulationChartData.EarliestDeath) &&
            !options.Visible(SimulationChartData.MeanDeath) && options.Visible(SimulationChartData.LatestDeath) &&
            chart.Shots[1].Armor.Count == 2, "collapsed marker visibility preserves the independent aggregate keys and hidden armor observations");
        var workspace = ClientJson.Read<LocalWorkspace>(ClientJson.Write(new LocalWorkspace { LatestSimulation = result, SimulationChart = options }), 128);
        Require(WorkspaceStore.IsCompleted(workspace.LatestSimulation) && workspace.LatestSimulation.MeasuredImpactHealthLoss &&
            workspace.LatestSimulation.MeasuredArmorContacts && workspace.SimulationChart.Visible(chart.Armor[1].Id) &&
            !workspace.SimulationChart.Visible(SimulationChartData.MeanDeath) &&
            !workspace.SimulationChart.Visible(SimulationChartData.Blunt), "workspace round-trip keeps latest results and independent chart preferences");
        var legacy = ClientJson.Read<LocalWorkspace>("{\"SchemaVersion\":2,\"SimulationChart\":{\"UntilDeath\":true,\"Series\":{\"death\":false,\"death/latest\":true}}}", 128);
        var migrated = legacy.SimulationChart.Copy();
        Require(legacy.LatestSimulation == null && migrated.Visible(SimulationChartData.Blunt) &&
            !migrated.Visible(SimulationChartData.MeanDeath) && !migrated.Visible(SimulationChartData.TrialDeath) &&
            migrated.Visible(SimulationChartData.LatestDeath) && !ClientJson.Write(migrated).Contains("UntilDeath"),
            "obsolete extent is ignored and explicit marker preferences survive legacy migration");
        var old = new SimulationResult("legacy", "local", "pose", Array.Empty<string>(), request, SimulationStatus.Completed, null, runs);
        Require(!new SimulationChartData(old).Shots[0].Blunt.HasValue && !new SimulationChartData(old).MeasuredArmorContacts &&
            new SimulationChartData(old).Armor.Length == 0 && old.Runs[0].Cartridges[0].Armor.Count == 3,
            "historical armor stays stored and requires a rerun before showing contacted armor");
    }

    static void SimulationHpAxis()
    {
        var limits = new[]
        {
            new KeyValuePair<float, int>(0, 50), new KeyValuePair<float, int>(25, 50),
            new KeyValuePair<float, int>(45, 50), new KeyValuePair<float, int>(50, 100),
            new KeyValuePair<float, int>(85, 100), new KeyValuePair<float, int>(100, 150),
            new KeyValuePair<float, int>(157, 200), new KeyValuePair<float, int>(250, 300),
            new KeyValuePair<float, int>(425, 500), new KeyValuePair<float, int>(700, 800),
            new KeyValuePair<float, int>(499.99f, 550), new KeyValuePair<float, int>(500, 550),
            new KeyValuePair<float, int>(500.01f, 600), new KeyValuePair<float, int>(1500, 1650)
        };
        var preferences = new SimulationChartPreferences();
        foreach (var limit in limits)
        {
            var chart = new SimulationChartData(HpResult(new[] { HpCartridge(1, 2000, limit.Key, 0) }));
            Require(chart.HpMaximum(preferences) == limit.Value, $"axis maps {limit.Key} HP to {limit.Value} HP");
        }

        var stacked = new SimulationChartData(HpResult(new[]
        {
            HpCartridge(1, 1000, 80, 80), HpCartridge(2, 840, 60, 60)
        }));
        Require(stacked.HpMaximum(preferences) == 350, "cumulative damage uses all fired positions and can set the axis");
        preferences.Set(SimulationChartData.Cumulative, false);
        Require(stacked.HpMaximum(preferences) == 200, "both visible segments contribute to the stack");
        preferences.Set(SimulationChartData.Blunt, false);
        Require(stacked.HpMaximum(preferences) == 100, "impact alone sets the axis");
        preferences.Set(SimulationChartData.Blunt, true);
        preferences.Set(SimulationChartData.Impact, false);
        Require(stacked.HpMaximum(preferences) == 100, "blunt alone sets the axis");
        preferences.Set(SimulationChartData.Blunt, false);
        Require(stacked.HpMaximum(preferences) == 50, "all HP series hidden leaves the 50 HP floor");
        preferences.Set(SimulationChartData.Cumulative, true);
        Require(stacked.HpMaximum(preferences) == 350, "cumulative alone sets the axis");

        var mixed = HpResult(new[] { HpCartridge(1, 1000, 425, 0) }, new[] { HpCartridge(1, 1000, 25, 0) });
        preferences = new SimulationChartPreferences();
        Require(new SimulationChartData(mixed).HpMaximum(preferences) == 100 &&
            new SimulationChartData(mixed, mixed.Runs[0]).HpMaximum(preferences) == 500 &&
            new SimulationChartData(mixed, mixed.Runs[1]).HpMaximum(preferences) == 50,
            "axis uses aggregated cartridge measurements or the selected trial");
    }

    static SimulationResult HpResult(CartridgeResult[] first, CartridgeResult[] remaining = null)
    {
        var request = new SimulationRequest(Enumerable.Repeat(Template, first.Length), Array.Empty<EquipmentSpec>(), "Eyes");
        var runs = Enumerable.Range(1, SimulationRequest.MagazineRuns).Select(index =>
            new MagazineResult(index, index, SimulationStatus.Completed, null, index == 1 ? first : remaining ?? first));
        return new SimulationResult("fixture", "local", "pose", Array.Empty<string>(), request, SimulationStatus.Completed, null,
            runs, measuredImpactHealthLoss: true);
    }

    static CartridgeResult HpCartridge(int shot, float before, float blunt, float impact)
    {
        var armor = Array.Empty<ArmorObservation>();
        var hits = new[]
        {
            new ImpactObservation(1, 0, 1, "Head", "Eyes", null, 30, blunt, blunt, true, true, true, true, armor),
            new ImpactObservation(1, 0, 1, "Head", "Eyes", null, 30, impact, impact, true, true, false, false, armor)
        };
        return new CartridgeResult(shot, Template, 20, before, before - (blunt + impact), true, 1, 0, 0,
            Array.Empty<BodyHealth>(), armor, new[] { new ProjectileObservation(1, 0, 1, false, ProjectileDisposition.Contact) }, hits);
    }

    static CartridgeResult ChartCartridge(int shot, string template, bool alive, bool penetrated, bool missed, int trial)
    {
        var armor = new[] { new ArmorObservation("ArmorVest/Plate", Template, 4, Math.Max(0, 40 - 10 * shot),
            Math.Max(0, 30 - 10 * shot), 40, 60), new ArmorObservation("Headwear/Mount/Insert", Template, 4, 30, 30, 40, 60),
            new ArmorObservation("ArmorVest/Back_plate", Template, 4, 40, 40, 40, 60) };
        var contacts = armor.Select((piece, index) => new ArmorObservation(piece.SlotPath, piece.Template, piece.ArmorClass,
            piece.Before, piece.After, piece.Max, piece.OriginalMax,
            shot == 2 && index == (trial <= 6 ? 0 : 1) ? (int?)1 : null)).ToArray();
        var impacts = new[]
        {
            new ImpactObservation(1, 0, 1, "Head", "Eyes", null, 30, 15, 3, true, true, true, true, contacts),
            new ImpactObservation(1, 0, 1, "Head", "Eyes", missed ? "Plate" : null, 30, 15, 7, true, !missed, !penetrated, false, armor)
        };
        if (missed && shot > 1) impacts = new[] { new ImpactObservation(1, 0, 1, "Common", "None", null, 30, 15,
            0, false, false, false, false, armor) };
        float before = 110 - shot * 10;
        float after = before - (missed && shot > 1 ? 0 : 10);
        return new CartridgeResult(shot, template, 20, before, after, alive, 2, 0, 0, Array.Empty<BodyHealth>(), armor,
            new[] { new ProjectileObservation(1, 0, 1, false, missed && shot > 1 ? ProjectileDisposition.Miss : ProjectileDisposition.Contact),
                new ProjectileObservation(2, 0, 2, false, ProjectileDisposition.Unselected) }, impacts);
    }

    sealed class Adapter : IBallisticsAdapter
    {
        readonly Func<bool> context;
        internal bool Unsupported;
        internal Exception StartFailure;
        internal Adapter(Func<bool> context) { this.context = context; }
        public string Identity => "fixture";
        public IReadOnlyList<HitZoneDescriptor> GetHitZones() => Array.Empty<HitZoneDescriptor>();
        public ISimulationExecution Start(SimulationRequest request, CancellationToken cancellation = default)
        {
            if (StartFailure != null) throw StartFailure;
            if (Unsupported) throw new NotSupportedException();
            return new Execution(request, cancellation, context);
        }
        public void Dispose() { }
    }

    sealed class Execution : ISimulationExecution
    {
        readonly SimulationRequest request;
        readonly CancellationToken cancellation;
        readonly Func<bool> context;
        public int FinishedRuns { get; private set; }
        public SimulationResult Result { get; private set; }
        internal Execution(SimulationRequest request, CancellationToken cancellation, Func<bool> context)
        {
            this.request = request; this.cancellation = cancellation; this.context = context;
        }
        public bool Advance(double budgetMilliseconds = 2)
        {
            if (cancellation.IsCancellationRequested || !context())
                Result = Completed(request, cancellation.IsCancellationRequested ? SimulationStatus.Cancelled : SimulationStatus.ContextLost);
            else if ((FinishedRuns = Math.Min(request.RunCount, FinishedRuns + 5)) == request.RunCount)
                Result = Completed(request, SimulationStatus.Completed);
            return Result != null;
        }
        public void Dispose() { }
    }

    sealed class Transport : IReferenceTransport
    {
        internal readonly Queue<ReferenceResponse> Responses = new Queue<ReferenceResponse>();
        internal int Calls;
        internal string LastTag, LastLocale;
        public Task<ReferenceResponse> Fetch(string language, string tag, CancellationToken cancellation)
        {
            Calls++;
            LastTag = tag;
            LastLocale = language;
            var response = Responses.Dequeue();
            return response == null ? Task.FromException<ReferenceResponse>(new HttpRequestException("probe")) : Task.FromResult(response);
        }
    }

    static void Require(bool expected, string message)
    {
        if (!expected)
            throw new InvalidOperationException("FAIL " + message);
        Console.WriteLine("PASS " + message);
        checks++;
    }
}
