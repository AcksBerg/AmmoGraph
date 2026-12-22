using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using EFT;

namespace AmmoGraph.Client
{
    public sealed class ClientApplication : IDisposable
    {
        readonly GameStateService game;
        readonly bool referenceEnabled, nativeEnabled;
        readonly Func<bool> admitted;
        readonly int ownerThread = Thread.CurrentThread.ManagedThreadId;
        long requestStarted;
        int requestSequence;
        readonly WorkspaceStore storage;
        readonly TimeSpan retryDelay = TimeSpan.FromSeconds(20);
        DateTimeOffset nextRefresh;
        IEftSession session;
        ReferenceDatasetService references;
        Task<ReferenceState> request;
        readonly List<Task<ReferenceState>> cancelledReferences = new List<Task<ReferenceState>>();
        CancellationTokenSource cancellation;
        NativeEditorData editorData;
        bool disposed;
        string localeOverride;
        float graphSaveAt = float.PositiveInfinity;
        internal StorageStatus? GraphSaveStatus { get; private set; }
        internal bool GraphSavePending => !float.IsPositiveInfinity(graphSaveAt);
        internal int PendingWorkspaceWrites { get; private set; }
        bool workspaceDirty;

        public GameState Game { get; private set; } = new GameState(ClientGameContext.Starting);
        internal int SessionRevision { get; private set; }
        public string Language { get; private set; } = "en";
        public ClientText Text => new ClientText(Language, Reference.Catalog);
        public ReferenceState Reference { get; private set; } = new ReferenceState(ReferenceStatus.Offline);
        public ApplicationState State { get; private set; }
        internal ReferenceTargetSettings ReferenceTargetSettings { get; }
        readonly SimulationSettings simulationSettings;
        public StorageStatus? InitialStorageStatus { get; private set; }
        public bool NativeAssemblySupported => LocalTemplateData.NativeSupported;
        public string NativeAvailabilityIssue => !NativeAssemblySupported ? "Native.UnsupportedAssembly" :
            !nativeEnabled || !Game.NativeAvailable ? "Native.Unavailable" : null;
        internal int PendingReferenceRequests =>
            (request?.IsCompleted == false ? 1 : 0) + cancelledReferences.FindAll(task => !task.IsCompleted).Count;
        internal bool NeedsWorkspaceCommit => workspaceDirty;
        bool IsAdmitted => !disposed && Thread.CurrentThread.ManagedThreadId == ownerThread && (admitted?.Invoke() ?? true);

        internal ClientApplication(string directory, bool observeGame = true, bool referenceEnabled = true, bool nativeEnabled = true,
            WorkspaceLoad retained = null, SimulationResult lastResult = null, bool commitRetainedWorkspace = false,
            Func<bool> admitted = null, ReferenceTargetSettings referenceTargetSettings = null, SimulationSettings simulationSettings = null,
            WorkspaceStore workspaceStorage = null)
        {
            this.admitted = admitted;
            ReferenceTargetSettings = referenceTargetSettings;
            this.simulationSettings = simulationSettings;
            if (!IsAdmitted) throw new InvalidOperationException("Workspace initialization requires the active Character menu.");
            this.referenceEnabled = referenceEnabled && observeGame;
            this.nativeEnabled = nativeEnabled && observeGame;
            if (observeGame) game = new GameStateService();
            storage = workspaceStorage ?? new WorkspaceStore(directory);
            if (retained == null)
            {
                long started = Stopwatch.GetTimestamp();
                retained = storage.Load();
                RuntimeDiagnostics.Current?.Event($"workspace load completed status={retained.Status}", RuntimeDiagnostics.Elapsed(started));
            }
            InitialStorageStatus = retained.Status;
            InstallWorkspace(retained.Workspace);
            if (lastResult != null) State.Simulation.RestoreResult(lastResult);
            if (commitRetainedWorkspace) QueueGraphSave();
        }

        void InstallWorkspace(LocalWorkspace workspace)
        {
            State = new ApplicationState(workspace ?? new LocalWorkspace(),
                new SimulationApplicationService(() => new NativeBallisticsAdapter(), CanSimulate, LocalTemplateData.Exists,
                    simulationSettings == null ? (Func<int>)null : () => simulationSettings.RunCount));
        }

        internal void Tick(bool admitReference = true)
        {
            if (!IsAdmitted)
                return;
            cancelledReferences.RemoveAll(task => task.IsCompleted);
            if (UnityEngine.Time.unscaledTime >= graphSaveAt) SaveWorkspace();
            if (game == null) return;
            IEftSession currentSession = null;
            try
            {
                Game = game.Read();
                currentSession = game.Session;
            }
            catch (Exception error) when (error is TypeLoadException || error is MissingMemberException || error is FileNotFoundException)
            {
                Game = new GameState(ClientGameContext.OtherMenu);
            }
            var simulation = State?.Simulation;
            if (simulation?.SynchronizeRunCount() == true) QueueGraphSave();
            var previousResult = simulation?.MostRecentResult;
            if (simulation?.Running == true)
                using (RuntimeDiagnostics.Measure(DiagnosticWork.NativeFlightSlice)) simulation.Advance();
            if (!ReferenceEquals(previousResult, simulation?.MostRecentResult)) QueueGraphSave();

            var language = ClientText.LanguageCode(localeOverride ?? LocalizationManager.Instance?.Culture);
            if (language != Language)
            {
                Language = language;
                ResetReference(false);
                ResetEditorData();
            }
            if (!ReferenceEquals(session, currentSession))
            {
                session = currentSession;
                SessionRevision++;
                ResetReference(true);
                ResetEditorData();
            }
            if (!referenceEnabled) return;
            if (session == null || !Game.UiAvailable)
            {
                if (Reference.Status != ReferenceStatus.Offline)
                    ResetReference(false);
                return;
            }
            ObserveReference();
            if (admitReference && request == null && DateTimeOffset.UtcNow >= nextRefresh)
                BeginReference(false);
        }

        internal bool CanSimulate() => IsAdmitted && nativeEnabled && Game.NativeFlightAvailable && NativeAssemblySupported;

        internal NativeEditorData GetEditorData()
        {
            if (editorData?.IsCurrent != true)
            {
                ResetEditorData();
                editorData = new NativeEditorData();
            }
            return editorData;
        }

        internal NativeMagazinePresetImport[] ReadGameMagazinePresets() => NativeMagazinePresetImport.Snapshot(session);

        void ResetEditorData()
        {
            editorData?.Dispose();
            editorData = null;
        }

        internal void SelectReferenceLocaleForProbe(string language) => localeOverride = language;

        public bool RefreshReference()
        {
            if (!IsAdmitted || !referenceEnabled || session == null || !Game.UiAvailable || request != null)
                return false;
            BeginReference(true);
            return true;
        }

        void ObserveReference()
        {
            if (request == null || !request.IsCompleted)
                return;
            try { Reference = request.GetAwaiter().GetResult(); }
            catch (Exception error)
            {
                var cause = error.GetBaseException();
                Reference = new ReferenceState(ReferenceStatus.TransportFailure, Language, diagnostic: cause.GetType().Name + " " + cause.Message + "\n" + cause.StackTrace);
            }
            finally
            {
                RuntimeDiagnostics.Current?.Event($"reference completed request={requestSequence} status={Reference.Status} pending=0", RuntimeDiagnostics.Elapsed(requestStarted));
                request = null;
                cancellation.Dispose();
                cancellation = null;
                nextRefresh = DateTimeOffset.UtcNow + (Reference.Status == ReferenceStatus.Ready
                    ? ReferenceDatasetService.RefreshInterval : retryDelay);
            }
        }

        void BeginReference(bool force)
        {
            if (!referenceEnabled) return;
            requestStarted = Stopwatch.GetTimestamp();
            requestSequence++;
            RuntimeDiagnostics.Current?.Event($"reference scheduling begin request={requestSequence} locale={Language} manual={force} pending=0");
            if (Reference.Catalog == null)
                Reference = new ReferenceState(ReferenceStatus.Loading, Language);
            try
            {
                if (references == null)
                    references = new ReferenceDatasetService(new SptReferenceTransport());
                cancellation = new CancellationTokenSource();
                request = references.Load(Language, force, cancellation.Token);
                RuntimeDiagnostics.Current?.Event($"reference scheduling end request={requestSequence} pending={(request.IsCompleted ? 0 : 1)}", RuntimeDiagnostics.Elapsed(requestStarted));
            }
            catch (Exception error)
            {
                cancellation?.Dispose();
                cancellation = null;
                Reference = new ReferenceState(ReferenceStatus.TransportFailure, Language, diagnostic: error.GetType().Name);
                RuntimeDiagnostics.Current?.Event($"reference scheduling failed request={requestSequence} error={error.GetType().Name}", RuntimeDiagnostics.Elapsed(requestStarted));
                nextRefresh = DateTimeOffset.UtcNow + retryDelay;
            }
        }

        void ResetReference(bool changedSession)
        {
            var token = cancellation;
            var abandoned = request;
            cancellation = null;
            request = null;
            if (abandoned?.IsCompleted == false) cancelledReferences.Add(abandoned);
            if (changedSession)
                references = null;
            Reference = new ReferenceState(ReferenceStatus.Offline);
            nextRefresh = DateTimeOffset.MinValue;
            if (token == null) return;
            var runtime = RuntimeDiagnostics.Current;
            long start = Stopwatch.GetTimestamp();
            runtime?.Event($"reference cancellation begin request={requestSequence} pending={abandoned?.IsCompleted == false}");
            try { token.Cancel(); }
            finally
            {
                token.Dispose();
                runtime?.Event($"reference cancellation end request={requestSequence} task_status={abandoned?.Status.ToString() ?? "unavailable"}",
                    RuntimeDiagnostics.Elapsed(start));
            }
        }

        internal void QueueGraphSave()
        {
            if (disposed) return;
            graphSaveAt = UnityEngine.Time.unscaledTime + 0.65f;
            GraphSaveStatus = null;
            workspaceDirty = true;
        }

        public Task<StorageStatus> SaveLocal() => Task.FromResult(SaveWorkspace());

        StorageStatus SaveWorkspace()
        {
            if (!IsAdmitted || PendingWorkspaceWrites != 0) return StorageStatus.Deferred;
            graphSaveAt = float.PositiveInfinity;
            long started = Stopwatch.GetTimestamp();
            PendingWorkspaceWrites = 1;
            try
            {
                var status = storage.Save(State.Snapshot());
                workspaceDirty = status != StorageStatus.Saved;
                GraphSaveStatus = status;
                if (!workspaceDirty) InitialStorageStatus = StorageStatus.Ready;
                return status;
            }
            finally
            {
                PendingWorkspaceWrites = 0;
                RuntimeDiagnostics.Current?.Event($"workspace save completed status={GraphSaveStatus}", RuntimeDiagnostics.Elapsed(started));
            }
        }

        public void Dispose() => Shutdown(null);

        internal void Shutdown(Action<string> trace)
        {
            if (disposed) return;
            disposed = true;
            try
            {
                trace?.Invoke("reference reset begin pending=" + (request != null && !request.IsCompleted));
                ResetReference(true);
                trace?.Invoke("reference reset end");
            }
            finally
            {
                try
                {
                    trace?.Invoke("editor data disposal begin owned=" + (editorData != null));
                    ResetEditorData();
                    trace?.Invoke("editor data disposal end");
                }
                finally
                {
                    try
                    {
                        trace?.Invoke("simulation disposal begin native_execution_active=" + (State?.Simulation.Running == true));
                        State?.Simulation.Dispose();
                        trace?.Invoke("simulation disposal end");
                    }
                    finally
                    {
                        Game = new GameState(ClientGameContext.Shutdown);
                        session = null;
                    }
                }
            }
        }
    }
}
