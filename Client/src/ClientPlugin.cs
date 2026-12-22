using BepInEx;
using BepInEx.Configuration;
using System;
using System.IO;
using System.Diagnostics;

namespace AmmoGraph.Client
{
    [BepInPlugin(PluginGuid, "AcksBerg-AmmoGraph", ProductVersion.LoaderValue)]
    public sealed class ClientPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.acksberg.ammograph";
        static DiagnosticSettings startupSettings;
        public ClientApplication Application { get; private set; }
        ReferenceStatus lastReference;
        CharacterTabs character;
        bool shutdown, quitting, nativeContext;
        RuntimeDiagnostics runtime;
        CharacterAdmission admission;
        WorkspaceLoad retainedWorkspace;
        WorkspaceStore workspaceStorage;
        string workspaceDirectory;
        bool commitRetainedWorkspace;
        SimulationResult retainedResult;
        NavigationRequest pendingItemNavigation;
        float pendingItemDeadline;
        bool bootstrapped;
        ContextMenuSettings itemMenuSettings;
        ReferenceTargetSettings referenceTargetSettings;
        SimulationSettings simulationSettings;
#if AMMOGRAPH_DIAGNOSTICS
        CharacterUiDiagnostic diagnostic;
        UsabilityDiagnostic usability;
        ProtectionDiagnostic protection;
        EditorUiDiagnostic editorDiagnostic;
        bool usabilityFirstUpdate;
#endif

        void OnEnable()
        {
            if (quitting) return;
            if (itemMenuSettings == null)
            {
                var config = LoadDiagnosticConfig();
                if (startupSettings == null)
                    startupSettings = new DiagnosticSettings(config,
                        Array.IndexOf(Environment.GetCommandLineArgs(), "-ammograph-lifecycle") >= 0);
                itemMenuSettings = new ContextMenuSettings(config);
                referenceTargetSettings = new ReferenceTargetSettings(config);
                simulationSettings = new SimulationSettings(config);
            }
            if (admission?.IsCurrent != true)
            {
                if (!bootstrapped)
                {
                    bootstrapped = true;
                    StartCoroutine(CharacterAdmission.Bootstrap(this));
                }
                enabled = false;
                return;
            }
            shutdown = false;
            var settings = startupSettings;
            runtime = settings.Recording ? new RuntimeDiagnostics(settings, BepInEx.Paths.ConfigPath, Logger.LogInfo) : null;
            long start = Stopwatch.GetTimestamp();
            runtime?.Event("plugin initialization begin");
            try { Initialize(settings); }
            finally { runtime?.Event("plugin initialization end", RuntimeDiagnostics.Elapsed(start)); }
        }

        ConfigFile LoadDiagnosticConfig()
        {
            var config = Config;
            string previous = Path.Combine(BepInEx.Paths.ConfigPath, "com.acksberg.ammograph.client.cfg");
            if (!File.Exists(previous) || File.Exists(config.ConfigFilePath)) return config;
            try
            {
                File.Copy(previous, config.ConfigFilePath);
                config.Reload();
            }
            catch (Exception error) { Logger.LogWarning("AmmoGraph settings migration: " + error.Message); }
            return config;
        }

        void Initialize(DiagnosticSettings settings)
        {
            if (!settings.Application) return;
            if (settings.Character)
            {
                NativeMenuContext.CaptureMainThread();
                nativeContext = true;
            }
#if AMMOGRAPH_DIAGNOSTICS
            if (settings.Mode == DiagnosticStartupMode.Full)
            {
                diagnostic = CharacterUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
                editorDiagnostic = EditorUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
                usability = UsabilityDiagnostic.Create(Logger.LogInfo, Logger.LogError);
                protection = ProtectionDiagnostic.Create(Logger.LogInfo, Logger.LogError);
                if (usability != null) Logger.LogInfo("Phase 4.1 usability fixture initialized");
            }
#endif
            string directory = Path.Combine(BepInEx.Paths.ConfigPath, "AmmoGraph.Client");
#if AMMOGRAPH_DIAGNOSTICS
            if (diagnostic != null) directory = diagnostic.Workspace;
            if (editorDiagnostic != null) directory = editorDiagnostic.Workspace;
            if (usability != null) directory = usability.Workspace;
            if (protection != null) directory = protection.Workspace;
#endif
            if (workspaceStorage == null || workspaceDirectory != directory)
            {
                workspaceDirectory = directory;
                workspaceStorage = new WorkspaceStore(directory);
            }
            Application = new ClientApplication(directory, settings.ObserveGame, settings.Reference, settings.Character,
                retainedWorkspace, retainedResult, commitRetainedWorkspace, () => !quitting && admission?.IsCurrent == true,
                referenceTargetSettings, simulationSettings, workspaceStorage);
            retainedWorkspace = null;
            retainedResult = null;
            commitRetainedWorkspace = false;
            if (!settings.Character) return;
            try { character = new CharacterTabs(Application, Logger.LogInfo); }
            catch (Exception error) { Logger.LogError(error); }
        }

        void Update()
        {
            if (shutdown) return;
            if (admission?.IsCurrent != true)
            {
                if (admission?.Admitted == true) admission.RevokePluginAdmission();
                else enabled = false;
                return;
            }
#if AMMOGRAPH_DIAGNOSTICS
            if (usability != null && !usabilityFirstUpdate)
            {
                usabilityFirstUpdate = true;
                Logger.LogInfo("Phase 4.1 usability fixture entered Unity Update");
            }
#endif
            if (Application != null)
                using (RuntimeDiagnostics.Measure(DiagnosticWork.ApplicationTick))
                    Application.Tick(character?.IsSelected == true);
            try
            {
                if (character != null)
                {
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.CharacterTick)) character.Tick();
                    ApplyPendingItemNavigation();
                }
            }
            catch (System.Exception error)
            {
                Logger.LogError(error);
                try { character?.Dispose(); }
                catch (System.Exception cleanup) { Logger.LogError(cleanup); }
                character = null;
            }
#if AMMOGRAPH_DIAGNOSTICS
            diagnostic?.Tick(Application, character);
            editorDiagnostic?.Tick(Application, character);
            usability?.Tick(Application, character);
            protection?.Tick(Application, character);
#endif
            if (runtime?.SamplesEnabled == true) runtime.Frame(Application, character);
            if (Application == null || Application.Reference.Status == lastReference)
                return;
            lastReference = Application.Reference.Status;
            if (lastReference == ReferenceStatus.Loading || lastReference == ReferenceStatus.Offline)
                return;
            var data = Application.Reference.Catalog?.Data;
            Logger.LogInfo(data == null ? Application.Text["Reference." + lastReference] :
                $"Reference Ready · {data.Language} · {data.Ammunition.Count} variants · {data.Revision}");
        }

        internal void BindCharacterAdmission(CharacterAdmission receiver) => admission = receiver;

        internal bool ItemMenusEnabled => !quitting && (startupSettings == null || startupSettings.Character && startupSettings.Application);
        internal ContextMenuSettings ItemMenuSettings => itemMenuSettings;

        internal void ReportItemMenuError(Exception error) => Logger.LogWarning("AmmoGraph item menu: " + error.Message);

        internal void ApplyItemNavigation(NavigationRequest request)
        {
            if (admission?.IsCurrent != true || character == null || Application?.State == null)
            {
                NativeItemMenus.Warn("Import.NavigationUnavailable");
                return;
            }
            pendingItemNavigation = request;
            pendingItemDeadline = UnityEngine.Time.realtimeSinceStartup + 5;
        }

        void ApplyPendingItemNavigation()
        {
            if (pendingItemNavigation == null) return;
            if (UnityEngine.Time.realtimeSinceStartup > pendingItemDeadline)
            {
                pendingItemNavigation = null;
                NativeItemMenus.Warn("Import.NavigationUnavailable");
                return;
            }
            if (!character.Attached) return;
            var request = pendingItemNavigation;
            pendingItemNavigation = null;
            try { CommitItemNavigation(request); }
            catch (Exception error)
            {
                ReportItemMenuError(error);
                NativeItemMenus.Warn("Import.Unsupported");
            }
        }

        void CommitItemNavigation(NavigationRequest request)
        {
            var state = Application.State;
            var simulation = state.Simulation;
            if ((request.Magazine != null || request.Protection != null) && simulation.Running)
            {
                NativeItemMenus.Warn("Import.SimulationRunning");
                return;
            }
            if (request.Magazine != null)
            {
                var draft = simulation.Draft ?? EditorDraft.Empty;
                using (var native = new NativeEditorData())
                {
                    var issue = native.MagazineIssue(EditorDraft.Import(draft, request.Magazine));
                    if (issue != null)
                    {
                        runtime?.Event("item import refused key=" + issue.Key);
                        NativeItemMenus.Warn(issue.Key, issue.Detail);
                        return;
                    }
                    string caliber = native.Describe(request.Magazine.FiringOrder[0])?.Caliber;
                    if (!string.IsNullOrEmpty(caliber)) state.SimulatorCaliber = caliber;
                }
            }
            state.Navigate(request);
            character.Activate();
        }

        internal void SetCharacterAdmission(bool active)
        {
            if (this == null || quitting || enabled == active) return;
            runtime?.Event("Character admission " + (active ? "open" : "closed"));
            enabled = active;
        }

        void OnApplicationQuit()
        {
            runtime?.Event("application quit entry", essential: true);
            quitting = true;
            Shutdown();
        }

        void OnDisable()
        {
            runtime?.Event("plugin OnDisable entry", essential: true);
            if (admission?.Admitted == true) admission.RevokePluginAdmission();
            Shutdown();
        }

        void OnDestroy()
        {
            runtime?.Event("plugin OnDestroy entry", essential: true);
            Shutdown();
            if (admission != null) admission.Release();
        }

        void Shutdown()
        {
            if (shutdown) return;
            shutdown = true;
            pendingItemNavigation = null;
            var tabs = character;
            character = null;
            var application = Application;
            long start = Stopwatch.GetTimestamp();
            runtime?.Event($"shutdown begin quitting={quitting} character_lease={tabs?.Attached == true} " +
                $"visible_view={tabs?.IsSelected == true} {tabs?.View?.Editor?.LifecycleState ?? "no editor"}", essential: true);
            Release(() => tabs?.Dispose(!quitting), tabs != null, "Character");
            Action<string> trace = runtime == null ? null : (Action<string>)(message => runtime.Event(message, essential: true));
            Release(() => application?.Shutdown(trace), application != null, "application");
            if (application?.State != null)
            {
                retainedWorkspace = new WorkspaceLoad(application.InitialStorageStatus ?? StorageStatus.Ready,
                    application.State.Snapshot());
                retainedResult = application.State.Simulation.MostRecentResult;
                commitRetainedWorkspace = application.NeedsWorkspaceCommit;
            }
            if (nativeContext) Release(NativeMenuContext.Disable, true, "native menu context");
            else runtime?.Event("shutdown skipped native menu context", essential: true);
            nativeContext = false;
            runtime?.Event("shutdown end", RuntimeDiagnostics.Elapsed(start), essential: true);
            runtime?.Dispose();
            runtime = null;
        }

        void Release(Action cleanup, bool initialized, string resource)
        {
            if (!initialized)
            {
                runtime?.Event("shutdown skipped " + resource, essential: true);
                return;
            }
            long start = Stopwatch.GetTimestamp();
            runtime?.Event("shutdown begin " + resource, essential: true);
            try
            {
                cleanup();
                runtime?.Event("shutdown end " + resource, RuntimeDiagnostics.Elapsed(start), essential: true);
            }
            catch (Exception error)
            {
                Logger.LogError("AmmoGraph cleanup failed for " + resource + ". " + error);
                runtime?.Event("shutdown failed " + resource + " error=" + error.GetType().Name,
                    RuntimeDiagnostics.Elapsed(start), essential: true);
            }
        }
    }
}
