using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EFT;

namespace AmmoGraph.Client
{
    public sealed class ClientApplication : IDisposable
    {
        readonly GameStateService game = new GameStateService();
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
            !Game.NativeAvailable ? "Native.Unavailable" : null;

        internal ClientApplication(string directory)
        {
            storage = new WorkspaceStore(directory);
            startup = Task.Run(() => storage.Load());
        }

        internal void Tick()
        {
            if (disposed)
                return;
            if (State == null && startup.IsCompleted)
            {
                var loaded = startup.GetAwaiter().GetResult();
                InitialStorageStatus = loaded.Status;
                State = new ApplicationState(loaded.Workspace ?? new LocalWorkspace(),
                    new SimulationApplicationService(() => new NativeBallisticsAdapter(), CanSimulate, LocalTemplateData.Exists));
            }
            TickWorkspaceSave();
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

        bool CanSimulate() => Game.NativeAvailable && NativeAssemblySupported;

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
            if (disposed || session == null || !Game.UiAvailable || request != null)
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
                request = null;
                cancellation.Dispose();
                cancellation = null;
                nextRefresh = DateTimeOffset.UtcNow + (Reference.Status == ReferenceStatus.Ready
                    ? ReferenceDatasetService.RefreshInterval : retryDelay);
            }
        }

        void BeginReference(bool force)
        {
            if (Reference.Catalog == null)
                Reference = new ReferenceState(ReferenceStatus.Loading, Language);
            try
            {
                if (references == null)
                    references = new ReferenceDatasetService(new SptReferenceTransport());
                cancellation = new CancellationTokenSource();
                request = references.Load(Language, force, cancellation.Token);
            }
            catch (Exception error)
            {
                cancellation?.Dispose();
                cancellation = null;
                Reference = new ReferenceState(ReferenceStatus.TransportFailure, Language, diagnostic: error.GetType().Name);
                nextRefresh = DateTimeOffset.UtcNow + retryDelay;
            }
        }

        void ResetReference(bool changedSession)
        {
            var token = cancellation;
            cancellation = null;
            request = null;
            if (changedSession)
                references = null;
            Reference = new ReferenceState(ReferenceStatus.Offline);
            nextRefresh = DateTimeOffset.MinValue;
            try { token?.Cancel(); }
            finally { token?.Dispose(); }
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
            pendingSave = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                return storage.Save(snapshot);
            });
            return pendingSave;
        }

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
                    trace?.Invoke("reference pending=" + (request != null && !request.IsCompleted));
                    ResetReference(true);
                    trace?.Invoke("reference request cancelled or already complete");
                }
                finally
                {
                    try { ResetEditorData(); }
                    finally
                    {
                        try
                        {
                            trace?.Invoke("native execution active=" + (State?.Simulation.Running == true));
                            State?.Simulation.Dispose();
                            trace?.Invoke("simulation disposed");
                        }
                        finally
                        {
                            Game = new GameState(ClientGameContext.Shutdown);
                            session = null;
                            trace?.Invoke("workspace write pending=" + !pendingSave.IsCompleted);
                            // The queued write uses only detached data and filesystem work on the thread pool.
                            // Native cleanup and reference work are never waited on here.
                            if (quitting && !pendingSave.Wait(TimeSpan.FromMilliseconds(750)))
                                throw new IOException("AmmoGraph workspace write did not finish before Unity shutdown.");
                            if (pendingSave.IsCompleted)
                            {
                                var result = pendingSave.GetAwaiter().GetResult();
                                trace?.Invoke("workspace write " + result);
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
