using BepInEx;
using System;
using System.IO;

namespace AmmoGraph.Client
{
    [BepInPlugin("com.acksberg.ammograph.client", "AmmoGraph.Client", "0.4.3")]
    public sealed class ClientPlugin : BaseUnityPlugin
    {
        public ClientApplication Application { get; private set; }
        ReferenceStatus lastReference;
        CharacterTabs character;
        bool shutdown, quitting;
        Action<string> lifecycle;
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
            lifecycle = Array.IndexOf(Environment.GetCommandLineArgs(), "-ammograph-lifecycle") >= 0
                ? (Action<string>)(message => Logger.LogInfo("AmmoGraph lifecycle · " + message)) : null;
            NativeMenuContext.CaptureMainThread();
#if AMMOGRAPH_DIAGNOSTICS
            diagnostic = CharacterUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
            editorDiagnostic = EditorUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
            usability = UsabilityDiagnostic.Create(Logger.LogInfo, Logger.LogError);
            protection = ProtectionDiagnostic.Create(Logger.LogInfo, Logger.LogError);
            if (usability != null) Logger.LogInfo("Phase 4.1 usability fixture initialized");
#endif
            string directory = Path.Combine(BepInEx.Paths.ConfigPath, "AmmoGraph.Client");
#if AMMOGRAPH_DIAGNOSTICS
            if (diagnostic != null) directory = diagnostic.Workspace;
            if (editorDiagnostic != null) directory = editorDiagnostic.Workspace;
            if (usability != null) directory = usability.Workspace;
            if (protection != null) directory = protection.Workspace;
#endif
            Application = new ClientApplication(directory);
            lifecycle?.Invoke("enabled");
            try { character = new CharacterTabs(Application, Logger.LogInfo); }
            catch (System.Exception error) { Logger.LogError(error); }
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
            Application?.Tick();
            try { character?.Tick(); }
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
            quitting = true;
            Shutdown();
        }

        void OnDisable() => Shutdown();
        void OnDestroy() => Shutdown();

        void Shutdown()
        {
            if (shutdown) return;
            shutdown = true;
            var tabs = character;
            character = null;
            var application = Application;
            lifecycle?.Invoke($"begin, quitting={quitting}, Character lease={tabs?.Attached == true}, " +
                $"visible view={tabs?.IsSelected == true}, {tabs?.View?.Editor?.LifecycleState ?? "no editor"}");
            Release(() => tabs?.Dispose(!quitting), "Character views and tab patches");
            Release(() => application?.Shutdown(quitting, lifecycle), "application");
            Release(NativeMenuContext.Disable, "native menu context");
            lifecycle?.Invoke("end");
        }

        void Release(Action cleanup, string resource)
        {
            try
            {
                cleanup();
                lifecycle?.Invoke("released " + resource);
            }
            catch (Exception error) { Logger.LogError("AmmoGraph cleanup failed for " + resource + ". " + error); }
        }
    }
}
