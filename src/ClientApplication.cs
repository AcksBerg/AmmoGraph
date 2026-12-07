using System;
using System.IO;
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
        int queuedWrites;
        long workspaceStarted, requestStarted;
        int requestSequence;
        readonly WorkspaceStore storage;
        readonly Task<WorkspaceLoad> startup;
        readonly TimeSpan retryDelay = TimeSpan.FromSeconds(20);
        DateTimeOffset nextRefresh;
        IEftSession session;
        ReferenceDatasetService references;
        Task<ReferenceState> request;
        CancellationTokenSource cancellation;
        NativeEditorData editorData;
        bool disposed;
        string localeOverride;
        float graphSaveAt = float.PositiveInfinity;
        Task<StorageStatus> graphSave;
        internal StorageStatus? GraphSaveStatus { get; private set; }
        internal bool GraphSavePending => graphSave != null || !float.IsPositiveInfinity(graphSaveAt);
        Task<StorageStatus> pendingSave = Task.FromResult(StorageStatus.Saved);

        public GameState Game { get; private set; } = new GameState(ClientGameContext.Starting);
        internal int SessionRevision { get; private set; }
        public string Language { get; private set; } = "en";
        public ClientText Text => new ClientText(Language, Reference.Catalog);
        public ReferenceState Reference { get; private set; } = new ReferenceState(ReferenceStatus.Offline);
        public ApplicationState State { get; private set; }
        public StorageStatus? InitialStorageStatus { get; private set; }
        public bool NativeAssemblySupported => LocalTemplateData.NativeSupported;
        public string NativeAvailabilityIssue => !NativeAssemblySupported ? "Native.UnsupportedAssembly" :
            !nativeEnabled || !Game.NativeAvailable ? "Native.Unavailable" : null;
        internal int PendingReferenceRequests => request?.IsCompleted == false ? 1 : 0;
        internal int PendingWorkspaceWrites => Volatile.Read(ref queuedWrites);

        internal ClientApplication(string directory, bool observeGame = true, bool referenceEnabled = true, bool nativeEnabled = true)
        {
            this.referenceEnabled = referenceEnabled && observeGame;
            this.nativeEnabled = nativeEnabled && observeGame;
            workspaceStarted = Stopwatch.GetTimestamp();
            RuntimeDiagnostics.Current?.Event($"application initialization begin game_observation={observeGame} reference={this.referenceEnabled}");
            if (observeGame) game = new GameStateService();
            storage = new WorkspaceStore(directory);
            RuntimeDiagnostics.Current?.Event("workspace load scheduled pending=1");
            startup = Task.Run(() => storage.Load());
            RuntimeDiagnostics.Current?.Event("application initialization end", RuntimeDiagnostics.Elapsed(workspaceStarted));
        }

        internal void Tick()
        {
            if (disposed)
                return;
            if (State == null && startup.IsCompleted)
            {
                var loaded = startup.GetAwaiter().GetResult();
                InitialStorageStatus = loaded.Status;
                RuntimeDiagnostics.Current?.Event($"workspace load observed status={loaded.Status} pending=0", RuntimeDiagnostics.Elapsed(workspaceStarted));
                State = new ApplicationState(loaded.Workspace ?? new LocalWorkspace(),
                    new SimulationApplicationService(() => new NativeBallisticsAdapter(), CanSimulate, LocalTemplateData.Exists));
            }
            TickWorkspaceSave();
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
            State?.Simulation.Advance();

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
            if (request == null && DateTimeOffset.UtcNow >= nextRefresh)
                BeginReference(false);
        }

        bool CanSimulate() => nativeEnabled && Game.NativeAvailable && NativeAssemblySupported;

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
            if (disposed || !referenceEnabled || session == null || !Game.UiAvailable || request != null)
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
            graphSaveAt = UnityEngine.Time.unscaledTime + 0.65f;
            GraphSaveStatus = null;
        }

        void TickWorkspaceSave()
        {
            if (graphSave != null && graphSave.IsCompleted)
            {
                GraphSaveStatus = graphSave.Status == TaskStatus.RanToCompletion ? graphSave.Result : StorageStatus.WriteFailed;
                graphSave = null;
                RuntimeDiagnostics.Current?.Event("debounced workspace save completed status=" + GraphSaveStatus);
            }
            if (graphSave == null && UnityEngine.Time.unscaledTime >= graphSaveAt)
            {
                graphSaveAt = float.PositiveInfinity;
                graphSave = SaveLocal();
            }
        }

        public Task<StorageStatus> SaveLocal()
        {
            if (disposed || State == null)
                return Task.FromResult(StorageStatus.WriteFailed);
            var snapshot = State.Snapshot();
            var previous = pendingSave;
            int queued = System.Threading.Interlocked.Increment(ref queuedWrites);
            RuntimeDiagnostics.Current?.Event("workspace save scheduled pending=" + queued);
            pendingSave = Task.Run(() => Persist(previous, snapshot));
            return pendingSave;
        }

        async Task<StorageStatus> Persist(Task<StorageStatus> previous, LocalWorkspace snapshot)
        {
            try
            {
                await previous.ConfigureAwait(false);
                return storage.Save(snapshot);
            }
            finally { FinishedWrite(); }
        }

        void FinishedWrite() => System.Threading.Interlocked.Decrement(ref queuedWrites);

        public void Dispose() => Shutdown(false, null);

        internal void Shutdown(bool quitting, Action<string> trace)
        {
            if (disposed)
                return;
            try
            {
                if (!float.IsPositiveInfinity(graphSaveAt) && State != null)
                    SaveLocal();
            }
            finally
            {
                disposed = true;
                try
                {
                    trace?.Invoke($"application workspace load status={startup.Status}");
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
                            long saveStart = Stopwatch.GetTimestamp();
                            trace?.Invoke("workspace write check begin pending=" + PendingWorkspaceWrites);
                            // The queued write uses only detached data and filesystem work on the thread pool.
                            // Native cleanup and reference work are never waited on here.
                            if (quitting && !pendingSave.Wait(TimeSpan.FromMilliseconds(750)))
                                throw new IOException("AmmoGraph workspace write did not finish before Unity shutdown.");
                            if (pendingSave.IsCompleted)
                            {
                                var result = pendingSave.GetAwaiter().GetResult();
                                trace?.Invoke(FormattableString.Invariant($"workspace write check end status={result} elapsed_ms={RuntimeDiagnostics.Elapsed(saveStart):F3}"));
                                if (quitting && result != StorageStatus.Saved)
                                    throw new IOException("AmmoGraph could not save the workspace before Unity shutdown. " + result);
                            }
                        }
                    }
                }
            }
        }
    }
}
