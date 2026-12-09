using BepInEx;
using System;
using System.IO;
using System.Diagnostics;

namespace AmmoGraph.Client
{
    [BepInPlugin("com.acksberg.ammograph.client", "AmmoGraph.Client", DiagnosticSettings.ReleaseVersion)]
    public sealed class ClientPlugin : BaseUnityPlugin
    {
        static DiagnosticSettings startupSettings;
        public ClientApplication Application { get; private set; }
        ReferenceStatus lastReference;
        CharacterTabs character;
        bool shutdown, quitting, nativeContext;
        RuntimeDiagnostics runtime;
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
            shutdown = false;
            var settings = startupSettings ?? (startupSettings = new DiagnosticSettings(Config,
                Array.IndexOf(Environment.GetCommandLineArgs(), "-ammograph-lifecycle") >= 0));
            runtime = settings.Recording ? new RuntimeDiagnostics(settings, BepInEx.Paths.ConfigPath, Logger.LogInfo) : null;
            long start = Stopwatch.GetTimestamp();
            runtime?.Event("plugin initialization begin");
            try { Initialize(settings); }
            finally { runtime?.Event("plugin initialization end", RuntimeDiagnostics.Elapsed(start)); }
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
            Application = new ClientApplication(directory, settings.ObserveGame, settings.Reference, settings.Character);
            if (!settings.Character) return;
            ReferenceTargetPreview.Enabled = Config.Bind("Experimental", "EnableNativeReferenceTarget", false,
                "Enable the experimental interactive Reference Target for local user acceptance. Restart EFT to apply.").Value;
            try { character = new CharacterTabs(Application, Logger.LogInfo); }
            catch (Exception error) { Logger.LogError(error); }
        }

        void Update()
        {
            if (shutdown) return;
#if AMMOGRAPH_DIAGNOSTICS
            if (usability != null && !usabilityFirstUpdate)
            {
                usabilityFirstUpdate = true;
                Logger.LogInfo("Phase 4.1 usability fixture entered Unity Update");
            }
#endif
            if (Application != null)
                using (RuntimeDiagnostics.Measure(DiagnosticWork.ApplicationTick)) Application.Tick();
            try
            {
                if (character != null)
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.CharacterTick)) character.Tick();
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

        void OnApplicationQuit()
        {
            runtime?.Event("application quit entry", essential: true);
            quitting = true;
            Shutdown();
        }

        void OnDisable()
        {
            runtime?.Event("plugin OnDisable entry", essential: true);
            Shutdown();
        }

        void OnDestroy()
        {
            runtime?.Event("plugin OnDestroy entry", essential: true);
            Shutdown();
        }

        void Shutdown()
        {
            if (shutdown) return;
            shutdown = true;
            var tabs = character;
            character = null;
            var application = Application;
            long start = Stopwatch.GetTimestamp();
            runtime?.Event($"shutdown begin quitting={quitting} character_lease={tabs?.Attached == true} " +
                $"visible_view={tabs?.IsSelected == true} {tabs?.View?.Editor?.LifecycleState ?? "no editor"}", essential: true);
            Release(() => tabs?.Dispose(!quitting), tabs != null, "Character");
            Action<string> trace = runtime == null ? null : (Action<string>)(message => runtime.Event(message, essential: true));
            Release(() => application?.Shutdown(quitting, trace), application != null, "application");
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
