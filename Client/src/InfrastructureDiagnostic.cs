using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AmmoGraph.Client
{
    internal sealed class InfrastructureDiagnostic : IDiagnosticJob
    {
        const string Pso = "58864a4f2459770fcc257101";
        readonly ClientApplication application;
        readonly string directory;
        readonly Action<object> info;
        readonly bool missing;
        ReferenceCatalog first, localized;
        Task<StorageStatus> write;
        Task<WorkspaceLoad> restore;
        int stage;

        internal InfrastructureDiagnostic(Action<object> info, bool missing)
        {
            this.info = info;
            this.missing = missing;
            directory = Path.Combine(Path.GetTempPath(), "AmmoGraph.Client.Probe", Guid.NewGuid().ToString("N"));
            application = new ClientApplication(directory);
        }

        public bool HasFiredLiveShot => false;

        public bool Advance(double budgetMilliseconds, double frameDelta)
        {
            application.Tick();
            var state = application.State;
            var reference = application.Reference;
            if (state == null)
                return false;
            if (stage == 0)
            {
                if (reference.Status == ReferenceStatus.Offline || reference.Status == ReferenceStatus.Loading)
                    return false;
                if (missing)
                {
                    Require(reference.Status == ReferenceStatus.InterfaceMissing, "legacy server detected");
                    info("Phase 2 reference InterfaceMissing, local history state available");
                    StartSimulation(state, Pso);
                    return false;
                }
                Require(reference.Status == ReferenceStatus.Ready, "reference readiness " + reference.Status + " " + reference.Diagnostic);
                first = reference.Catalog;
                Require(first.FindCartridge(Pso) != null && first.Data.Metrics.Any(metric => metric.Representation == "referenceStk"),
                    "catalog template and STK definitions");
                info($"Phase 2 reference Ready, {first.Data.Language}, {first.Data.Ammunition.Count} variants, {first.Data.Revision}");
                application.SelectReferenceLocaleForProbe(first.Data.Language == "de" ? "en" : "ge");
                stage++;
                return false;
            }
            if (stage == 1)
            {
                if (reference.Status != ReferenceStatus.Ready || ReferenceEquals(reference.Catalog, first))
                    return false;
                localized = reference.Catalog;
                Require(localized.Data.Language != first.Data.Language && localized.Data.Revision != first.Data.Revision, "localized revision");
                Require(application.RefreshReference(), "explicit conditional revalidation");
                stage++;
                return false;
            }
            if (stage == 2)
            {
                if (reference.Status != ReferenceStatus.Ready)
                    return false;
                Require(ReferenceEquals(reference.Catalog, localized), "conditional response reuses the validated dataset");
                var local = LocalTemplateData.Observe(localized, Pso);
                Require(local.Status == LocalTemplateStatus.Compatible && local.Penetration.HasValue, "effective client observation");
                info($"Phase 2 locale {localized.Data.Language}, cached 304, provenance separated, context {application.Game.Context}");
                StartSimulation(state, localized.FindCartridge(Pso).VariantId);
                return false;
            }
            if (stage == 3)
            {
                if (state.Simulation.Running)
                    return false;
                var result = state.Simulation.MostRecentResult;
                Require(result?.Status == SimulationStatus.Completed && result.Runs.Count == 10, "completed ten native runs after cleanup");
                state.KeepResult("probe-run", result);
                state.Simulation.SetDraft(new SimulationRequest(new[] { Pso }, Array.Empty<EquipmentSpec>(), "RibcageUp"));
                state.PutPreset("probe-b", "Probe B", state.Simulation.Draft);
                state.SetComparison(new[] { "probe-run" });
                Require(state.Simulation.ResultOutdated, "draft marks previous result outdated");
                Require(state.Simulation.Start(), "application starts a second native request");
                stage++;
                return false;
            }
            if (stage == 4)
            {
                Require(state.Simulation.Running, "second request remains in progress when observed");
                if (state.Simulation.FinishedRuns == 0)
                    return false;
                state.Simulation.Cancel();
                stage++;
                return false;
            }
            if (stage == 5)
            {
                if (state.Simulation.Running)
                    return false;
                Require(state.Simulation.LastAttempt?.Status == SimulationStatus.Cancelled &&
                    state.Simulation.MostRecentResult == state.Results[0].Result &&
                    state.Simulation.Draft == state.Presets[1].Request, "cancellation preserves the draft and completed result");
                info("Phase 2 application observed progress and cancelled a second request after native cleanup");
                write = application.SaveLocal();
                stage++;
                return false;
            }
            if (stage == 6)
            {
                if (!write.IsCompleted)
                    return false;
                Require(write.GetAwaiter().GetResult() == StorageStatus.Saved, "workspace saved");
                restore = Task.Run(() => new WorkspaceStore(directory).Load());
                stage++;
                return false;
            }
            if (!restore.IsCompleted)
                return false;
            var workspace = restore.GetAwaiter().GetResult().Workspace;
            Require(workspace?.Results.Count == 1 && workspace.Presets.Count == 2 &&
                workspace.Draft.FiringOrder.Count == 1 && workspace.Results[0].Result.Request.FiringOrder.Count == 2 &&
                workspace.Results[0].Result.Runs.Count == 10 && workspace.Graph.SelectedVariant == Pso,
                "settings, presets and immutable observations restored");
            info("Phase 2 application completed native 10/10, local settings, two presets and immutable historical result restored");
            return true;
        }

        void StartSimulation(ApplicationState state, string variant)
        {
            state.Graph.SelectedVariant = variant;
            state.Simulation.SetDraft(new SimulationRequest(new[] { Pso, Pso }, Array.Empty<EquipmentSpec>(), "RibcageUp"));
            state.PutPreset("probe-a", "Probe A", state.Simulation.Draft);
            Require(state.Simulation.Start(), "application simulation manual start");
            stage = 3;
        }

        static void Require(bool expected, string message)
        {
            if (!expected)
                throw new InvalidOperationException("Phase 2 diagnostic failed " + message);
        }

        public void Dispose()
        {
            application.Dispose();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
