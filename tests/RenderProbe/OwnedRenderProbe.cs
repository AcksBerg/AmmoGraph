using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Bootstrap;
using Comfort.Common;
using Diz.Jobs;
using Diz.Resources;
using EFT;
using EFT.AssetsManager;
using EFT.CameraControl;
using EFT.InventoryLogic;
using EFT.UI.WeaponModding;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[BepInPlugin("com.acksberg.ammograph.client.tests.render", "AmmoGraph disposable render probe", "0.1.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class OwnedRenderProbe : BaseUnityPlugin
{
    const string Guid = "com.acksberg.ammograph.client";
    bool started;
    CancellationTokenSource cancellation;
    static readonly Vector3 Offset = new Vector3(10000, 10000, 10000);
    const int FixtureLayer = 31;

    void Update()
    {
        if (started || !Environment.GetCommandLineArgs().Contains("-ammograph-render-probe") ||
            !Chainloader.PluginInfos.TryGetValue(Guid, out var addon)) return;
        var app = Property(addon.Instance, "Application");
        if (Property(Property(app, "Game"), "Context")?.ToString() != "MainMenu") return;
        started = true;
        cancellation = new CancellationTokenSource();
        Run(app, cancellation.Token);
    }

    async void Run(object application, CancellationToken token)
    {
        try
        {
            await CameraIsolation();
            var catalog = application.GetType().GetMethod("GetEditorData", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(application, null);
            foreach (var fixture in new[]
            {
                (Slot: "Headwear", Template: "5d5e9c74a4b9364855191c40"),
                (Slot: "TacticalVest", Template: "628dc750b910320f4c27a732")
            })
            {
                token.ThrowIfCancellationRequested();
                await DrawConfigured(catalog, fixture.Slot, fixture.Template, token);
            }
        }
        catch (Exception issue) { Logger.LogError("45 Render probe failed " + issue); }
        finally { Logger.LogInfo("45 Render probe completed"); }
    }

    async System.Threading.Tasks.Task CameraIsolation()
    {
        var scene = SceneManager.CreateScene("AmmoGraph camera probe A");
        var other = SceneManager.CreateScene("AmmoGraph camera probe B");
        GameObject cameraObject = null, a = null, b = null;
        Material red = null, green = null;
        RenderTexture target = null;
        Texture2D readback = null;
        var ambient = RenderSettings.ambientLight;
        bool keyword = Shader.IsKeywordEnabled("WeaponPreview");
        try
        {
            var shader = Shader.Find("Unlit/Color");
            if (shader == null) throw new NotSupportedException("Unlit/Color was unavailable");
            red = new Material(shader) { color = Color.red };
            green = new Material(shader) { color = Color.green };
            a = Marker(scene, Offset + Vector3.left, red);
            b = Marker(other, Offset + Vector3.right, green);
            cameraObject = new GameObject("AmmoGraph camera probe");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = Offset + Vector3.back * 5;
            camera.orthographic = true;
            camera.orthographicSize = 1.8f;
            camera.cullingMask = 1 << FixtureLayer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.farClipPlane = 12;
            target = new RenderTexture(64, 64, 16, RenderTextureFormat.ARGB32);
            readback = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            camera.targetTexture = target;
            camera.scene = scene;
            camera.Render();
            Read(target, readback);
            var local = readback.GetPixel(14, 32);
            var foreign = readback.GetPixel(50, 32);
            Logger.LogInfo($"45 Camera.scene localRed={local.r > .6f} foreignGreen={foreign.g > .6f} " +
                $"ambientRestored={ambient == RenderSettings.ambientLight} previewKeywordRestored={keyword == Shader.IsKeywordEnabled("WeaponPreview")}");
            camera.targetTexture = null;
        }
        finally
        {
            if (a != null) Destroy(a);
            if (b != null) Destroy(b);
            if (cameraObject != null) Destroy(cameraObject);
            if (target != null) { target.Release(); Destroy(target); }
            if (readback != null) Destroy(readback);
            if (red != null) Destroy(red);
            if (green != null) Destroy(green);
            await Wait(SceneManager.UnloadSceneAsync(scene));
            await Wait(SceneManager.UnloadSceneAsync(other));
        }
    }

    async System.Threading.Tasks.Task DrawConfigured(object catalog, string slot, string template, CancellationToken cancellationToken)
    {
        var item = Detached(catalog, slot, template);
        var assets = Singleton<IEasyAssets>.Instance;
        var token = assets.Retain(item.GetPrefabPathsWithChildren(), null, cancellationToken);
        GameObject model = null;
        RenderTexture target = null;
        Texture2D readback = null;
        CommandBuffer commands = null;
        var materials = new List<Material>();
        try
        {
            await EasyAssetsExtensions.LoadBundles(token);
            cancellationToken.ThrowIfCancellationRequested();
            var prefab = assets.GetAsset<GameObject>(item.Prefab);
            if (prefab == null || !token.Finished) throw new NotSupportedException("Effective item asset unavailable");
            var authored = prefab.GetComponent<PreviewPivot>()?.Icon?.overrideIcon;
            Logger.LogInfo($"45 Prefab {template} authoredIcon={authored != null} " +
                string.Join(",", prefab.GetComponentsInChildren<MonoBehaviour>(true).Where(part => part != null)
                    .Select(part => part.GetType().Name).Distinct().Take(16)));

            model = await Singleton<ObjectsFactory>.Instance.CreateItemAsync(item, ECameraType.Default, null, false,
                JobYieldPriority.Immediate, cancellationToken);
            if (model == null || item.Owner != null || item.CurrentAddress != null)
                throw new InvalidOperationException("Detached native model was unavailable");
            // Draw only inactive mesh snapshots. The experimental pass uses its own materials and matrices.
            bool wasActive = model.activeInHierarchy;
            model.SetActive(false);
            var meshes = model.GetComponentsInChildren<MeshFilter>(true).Where(mesh => mesh.sharedMesh != null &&
                mesh.GetComponent<MeshRenderer>() != null).ToArray();
            if (meshes.Length == 0) throw new NotSupportedException("Fixture has no static meshes");
            Bounds bounds = meshes[0].GetComponent<MeshRenderer>().bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.GetComponent<MeshRenderer>().bounds);
            float size = Mathf.Max(.1f, bounds.extents.magnitude * 1.1f);
            var shift = Matrix4x4.Translate(-bounds.center);
            var rotation = Matrix4x4.Rotate(Quaternion.Euler(12, 30, 0));
            var projection = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-size, size, -size, size, .01f, size * 8), true);
            var toward = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(new Vector3(0, 0, size * 4));
            var shader = Shader.Find("Unlit/Texture");
            if (shader == null) throw new NotSupportedException("Unlit/Texture was unavailable");
            commands = new CommandBuffer { name = "AmmoGraph owned model fixture" };
            target = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGB32);
            readback = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(toward, projection);
            foreach (var mesh in meshes)
            {
                var borrowed = mesh.GetComponent<MeshRenderer>().sharedMaterials;
                for (int sub = 0; sub < mesh.sharedMesh.subMeshCount && sub < borrowed.Length; sub++)
                {
                    if (borrowed[sub] == null) continue;
                    var material = new Material(shader) { mainTexture = borrowed[sub].mainTexture };
                    materials.Add(material);
                    commands.DrawMesh(mesh.sharedMesh, rotation * shift * mesh.transform.localToWorldMatrix, material, sub, 0);
                }
            }
            var previous = RenderTexture.active;
            try { Graphics.ExecuteCommandBuffer(commands); }
            finally { RenderTexture.active = previous; }
            Read(target, readback);
            int pixels = readback.GetPixels32().Count(pixel => pixel.a > 32);
            Logger.LogInfo($"45 Configured model {template} active_on_checkout={wasActive} static_meshes={meshes.Length} covered_pixels={pixels}");
            if (pixels == 0) throw new InvalidOperationException("Owned pass produced no visible mesh pixels");
        }
        finally
        {
            commands?.Release();
            foreach (var material in materials) Destroy(material);
            if (readback != null) Destroy(readback);
            if (target != null) { target.Release(); Destroy(target); }
            if (model != null) AssetPoolObject.ReturnToPool(model, true);
            token.Release();
        }
    }

    static Item Detached(object catalog, string slot, string template)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = catalog.GetType();
        var spec = type.GetMethod("Default", flags).Invoke(catalog, new object[] { slot, template });
        var create = (Func<string, Item>)Delegate.CreateDelegate(typeof(Func<string, Item>), catalog, type.GetMethod("Create", flags));
        var builderType = type.Assembly.GetType("AmmoGraph.Client.VirtualEquipmentBuilder", true);
        var builder = Activator.CreateInstance(builderType, flags, null, new object[] { create, false }, null);
        return (Item)builderType.GetMethod("CreatePresentation", flags).Invoke(builder, new[] { spec });
    }

    static GameObject Marker(Scene scene, Vector3 position, Material material)
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.SetActive(false);
        marker.layer = FixtureLayer;
        marker.transform.position = position;
        marker.transform.localScale *= .6f;
        marker.GetComponent<MeshRenderer>().sharedMaterial = material;
        Destroy(marker.GetComponent<Collider>());
        SceneManager.MoveGameObjectToScene(marker, scene);
        marker.SetActive(true);
        return marker;
    }

    static void Read(RenderTexture target, Texture2D image)
    {
        var previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
        }
        finally { RenderTexture.active = previous; }
    }

    static async System.Threading.Tasks.Task Wait(AsyncOperation operation)
    {
        if (operation == null) return;
        while (!operation.isDone) await System.Threading.Tasks.Task.Yield();
    }

    static object Property(object value, string name) =>
        value?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);

    void OnDisable()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
    }
}
