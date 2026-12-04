using BepInEx;
using System.IO;

namespace AmmoGraph.Client
{
    [BepInPlugin("com.acksberg.ammograph.client", "AmmoGraph.Client", "0.4.0")]
    public sealed class ClientPlugin : BaseUnityPlugin
    {
        public ClientApplication Application { get; private set; }
        ReferenceStatus lastReference;
        CharacterTabs character;
#if AMMOGRAPH_DIAGNOSTICS
        CharacterUiDiagnostic diagnostic;
        EditorUiDiagnostic editorDiagnostic;
#endif

        void OnEnable()
        {
            NativeMenuContext.CaptureMainThread();
#if AMMOGRAPH_DIAGNOSTICS
            diagnostic = CharacterUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
            editorDiagnostic = EditorUiDiagnostic.Create(Logger.LogInfo, Logger.LogError);
#endif
            string directory = Path.Combine(BepInEx.Paths.ConfigPath, "AmmoGraph.Client");
#if AMMOGRAPH_DIAGNOSTICS
            if (diagnostic != null) directory = diagnostic.Workspace;
            if (editorDiagnostic != null) directory = editorDiagnostic.Workspace;
#endif
            Application = new ClientApplication(directory);
            try { character = new CharacterTabs(Application, Logger.LogInfo); }
            catch (System.Exception error) { Logger.LogError(error); }
        }

        void Update()
        {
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

        void OnDisable()
        {
            try { character?.Dispose(); }
            finally
            {
                character = null;
                try { Application?.Dispose(); }
                finally { NativeMenuContext.Disable(); }
            }
        }
    }
}
