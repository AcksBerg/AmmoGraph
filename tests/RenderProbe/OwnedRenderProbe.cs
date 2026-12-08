using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using Comfort.Common;
using Diz.Jobs;
using Diz.Resources;
using EFT;
using EFT.AssetsManager;
using EFT.CameraControl;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.Rendering;

[BepInPlugin("com.acksberg.ammograph.client.tests.render", "AmmoGraph disposable render probe", "0.2.0")]
[BepInDependency("com.acksberg.ammograph.client")]
public sealed class OwnedRenderProbe : BaseUnityPlugin
{
    const string Guid = "com.acksberg.ammograph.client";
    const string Helmet = "5d5e9c74a4b9364855191c40";
    const string Carrier = "628dc750b910320f4c27a732";
    const string Plate = "656fa99800d62bcd2e024088";
    const string Belt = "6761b213607f9a6f79017aef";
    const string Altyn = "5aa7e276e5b5b000171d0647";
    const string Visor = "5aa7e373e5b5b000137b76f0";
    const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    bool started;
    int mainThread;
    CancellationTokenSource cancellation;

    enum PassStyle { NativeMaterial, IconMaterial, Albedo }

    sealed class Geometry
    {
        internal readonly Renderer Renderer;
        internal readonly Mesh Mesh;
        internal readonly Matrix4x4 Matrix;

        internal Geometry(Renderer renderer, Mesh mesh)
        {
            Renderer = renderer;
            Mesh = mesh;
            Matrix = renderer.localToWorldMatrix;
        }
    }

    void Update()
    {
        if (started || !Environment.GetCommandLineArgs().Contains("-ammograph-render-probe") ||
            !Chainloader.PluginInfos.TryGetValue(Guid, out var addon)) return;
        var app = Property(addon.Instance, "Application");
        if (Property(Property(app, "Game"), "Context")?.ToString() != "MainMenu") return;
        started = true;
        mainThread = Thread.CurrentThread.ManagedThreadId;
        cancellation = new CancellationTokenSource();
        Run(app, cancellation.Token);
    }

    async void Run(object application, CancellationToken token)
    {
        try
        {
            var catalog = application.GetType().GetMethod("GetEditorData", Internal).Invoke(application, null);
            foreach (var fixture in new[]
            {
                (Name: "helmet", Slot: "Headwear", Template: Helmet, Replace: (string)null),
                (Name: "altyn", Slot: "Headwear", Template: Altyn, Replace: (string)null),
                (Name: "altyn-visor", Slot: "Headwear", Template: Altyn, Replace: Visor),
                (Name: "carrier", Slot: "TacticalVest", Template: Carrier, Replace: (string)null),
                (Name: "carrier-swap", Slot: "TacticalVest", Template: Carrier, Replace: Plate),
                (Name: "plate", Slot: (string)null, Template: Plate, Replace: (string)null),
                (Name: "wtt-belt", Slot: (string)null, Template: Belt, Replace: (string)null)
            })
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var item = Detached(catalog, fixture.Slot, fixture.Template, fixture.Replace);
                    await DrawConfigured(fixture.Name, item, token);
                }
                catch (Exception issue) when (!(issue is OperationCanceledException))
                {
                    Logger.LogError("46 render " + fixture.Name + " failed " + issue.GetBaseException().Message);
                }
            }

            try { await DrawConfigured("cancelled", Detached(catalog, "Headwear", Helmet, null), token, true); }
            catch (OperationCanceledException) { Logger.LogInfo("46 render cancellation released the checked-out model and lease"); }
        }
        catch (Exception issue) { Logger.LogError("46 render probe failed " + issue); }
        finally { Logger.LogInfo("46 render probe completed"); }
    }

    async Task DrawConfigured(string name, Item item, CancellationToken cancellationToken, bool cancelAfterCheckout = false)
    {
        if (item == null || item.Owner != null || item.CurrentAddress != null)
            throw new InvalidOperationException("The item is not a detached root");
        var assets = Singleton<IEasyAssets>.Instance;
        using (var localCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            var token = localCancel.Token;
            var lease = assets.Retain(item.GetPrefabPathsWithChildren(), null, token);
            GameObject model = null;
            var baked = new List<Mesh>();
            try
            {
                await EasyAssetsExtensions.LoadBundles(lease);
                RequireMainThread();
                token.ThrowIfCancellationRequested();
                var prefab = assets.GetAsset<GameObject>(item.Prefab);
                if (prefab == null || !lease.Finished) throw new NotSupportedException("Effective item asset unavailable");
                var pivot = prefab.GetComponent<PreviewPivot>()?.Icon;
                model = await Singleton<ObjectsFactory>.Instance.CreateItemAsync(item, ECameraType.Default, null, false,
                    JobYieldPriority.Immediate, token);
                RequireMainThread();
                if (model == null || model.activeInHierarchy)
                    throw new InvalidOperationException("Pool checkout did not supply an inactive model");
                if (cancelAfterCheckout) localCancel.Cancel();
                token.ThrowIfCancellationRequested();

                var geometry = CaptureGeometry(model, baked);
                var rotation = pivot != null ? pivot.rotation : Quaternion.Euler(12, 30, 0);
                if (rotation == new Quaternion(0, 0, 0, 0)) rotation = Quaternion.identity;
                var root = model.transform;
                var rotated = Matrix4x4.Rotate(rotation * Quaternion.Inverse(root.rotation)) * Matrix4x4.Translate(-root.position);
                var bounds = FramingBounds(geometry, rotated);
                var modelTransform = Matrix4x4.Translate(-bounds.center + (pivot?.hasOffset == true ? pivot.position : Vector3.zero)) * rotated;
                var framing = Mathf.Max(.1f, Mathf.Max(bounds.extents.x, bounds.extents.y) /
                    (pivot != null && pivot.boundsScale > .001f ? pivot.boundsScale : .85f));
                Logger.LogInfo($"46 render {name} authoredPivot={pivot != null} offset={pivot?.hasOffset} " +
                    $"authoredIcon={pivot?.overrideIcon != null} meshes={geometry.Count} baked={baked.Count} " +
                    "meshNames=" + string.Join(",", geometry.Select(mesh => mesh.Renderer.name + "/" + mesh.Mesh.name)));

                DrawFrame(name, geometry, modelTransform, framing, PassStyle.NativeMaterial);
                DrawFrame(name, geometry, modelTransform, framing, PassStyle.Albedo);
                DrawFrame(name, geometry, modelTransform, framing, PassStyle.IconMaterial);
                if (name == "helmet")
                    DrawFrame("helmet-rotated", geometry, Matrix4x4.Rotate(Quaternion.Euler(0, 40, 0)) * modelTransform,
                        framing * .88f, PassStyle.IconMaterial);
            }
            finally
            {
                foreach (var mesh in baked) Destroy(mesh);
                bool checkedOut = model != null;
                if (checkedOut) AssetPoolObject.ReturnToPool(model, true);
                lease.Release();
                Logger.LogInfo("46 render " + name + " returnToPoolCalled=" + checkedOut + " leaseReleased=true");
            }
        }
    }

    List<Geometry> CaptureGeometry(GameObject model, List<Mesh> baked)
    {
        var result = new List<Geometry>();
        var lodGroups = model.GetComponentsInChildren<LODGroup>(true).Select(group => group.GetLODs()).ToArray();
        var firstLod = new HashSet<Renderer>(lodGroups.Where(lods => lods.Length > 0).SelectMany(lods => lods[0].renderers));
        var lowerLods = new HashSet<Renderer>(lodGroups.SelectMany(lods => lods.Skip(1)).SelectMany(lod => lod.renderers));
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.enabled || !LocallyEnabled(renderer.transform, model.transform) ||
                (lowerLods.Contains(renderer) && !firstLod.Contains(renderer))) continue;
            if (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>()?.sharedMesh is Mesh source)
                result.Add(new Geometry(renderer, source));
            else if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
            {
                var bakedMesh = new Mesh { name = skinned.sharedMesh.name + " (owned bake)" };
                baked.Add(bakedMesh);
                skinned.BakeMesh(bakedMesh, false);
                if (bakedMesh.vertexCount != 0) result.Add(new Geometry(renderer, bakedMesh));
            }
        }
        if (result.Count == 0) throw new NotSupportedException("No enabled static or skinned mesh snapshots");
        return result;
    }

    static Bounds FramingBounds(List<Geometry> geometry, Matrix4x4 model)
    {
        var first = geometry[0];
        var bounds = new Bounds((model * first.Matrix).MultiplyPoint3x4(first.Mesh.bounds.center), Vector3.zero);
        foreach (var part in geometry)
        {
            var transform = model * part.Matrix;
            var box = part.Mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? box.min.x : box.max.x,
                    (corner & 2) == 0 ? box.min.y : box.max.y, (corner & 4) == 0 ? box.min.z : box.max.z);
                bounds.Encapsulate(transform.MultiplyPoint3x4(point));
            }
        }
        return bounds;
    }

    static bool LocallyEnabled(Transform child, Transform root)
    {
        for (; child != root; child = child.parent)
            if (!child.gameObject.activeSelf) return false;
        return true;
    }

    void DrawFrame(string name, List<Geometry> geometry, Matrix4x4 modelTransform, float framing, PassStyle style)
    {
        const int dimension = 256;
        var materials = new List<Material>();
        var target = new RenderTexture(dimension, dimension, 24, RenderTextureFormat.ARGB32);
        var readback = new Texture2D(dimension, dimension, TextureFormat.RGBA32, false);
        var commands = new CommandBuffer { name = "AmmoGraph owned material fixture" };
        var active = RenderTexture.active;
        var ambient = RenderSettings.ambientLight;
        bool previewKeyword = Shader.IsKeywordEnabled("WeaponPreview");
        try
        {
            var projection = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-framing, framing, -framing, framing, .01f, framing * 8), true);
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(new Vector3(0, 0, framing * 4));
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, true, Color.clear);
            commands.SetViewProjectionMatrices(view, projection);
            foreach (var part in geometry)
            {
                var borrowed = part.Renderer.sharedMaterials;
                for (int sub = 0; sub < part.Mesh.subMeshCount && sub < borrowed.Length; sub++)
                {
                    var source = borrowed[sub];
                    if (source == null) continue;
                    var material = style == PassStyle.Albedo
                        ? new Material(Shader.Find("Unlit/Texture")) { mainTexture = source.mainTexture }
                        : new Material(source);
                    materials.Add(material);
                    if (style == PassStyle.IconMaterial && source.shader.name != "Diffuse" &&
                        source.shader.name != "Standard" && !source.shader.name.Contains("_Icon"))
                    {
                        var icon = Shader.Find(source.shader.name + "_Icon") ?? Shader.Find("p0/Reflective/Bumped Specular SMap_Icon");
                        if (icon == null) throw new NotSupportedException("Named native icon shader is unavailable");
                        material.shader = icon;
                    }
                    var block = new MaterialPropertyBlock();
                    part.Renderer.GetPropertyBlock(block, sub);
                    if (block.isEmpty) part.Renderer.GetPropertyBlock(block);
                    int pass = style == PassStyle.Albedo ? 0 : material.FindPass("FORWARD");
                    if (pass < 0) pass = 0;
                    if (style != PassStyle.Albedo) Logger.LogInfo($"46 material {name}/{part.Renderer.name}/{sub} shader={material.shader.name} " +
                        $"texture={source.mainTexture?.name} pass={material.GetPassName(pass)} properties={!block.isEmpty}");
                    commands.DrawMesh(part.Mesh, modelTransform * part.Matrix, material, sub, pass, style == PassStyle.Albedo ? null : block);
                }
            }
            Graphics.ExecuteCommandBuffer(commands);
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, dimension, dimension), 0, 0);
            readback.Apply();
            var pixels = readback.GetPixels32();
            int visible = pixels.Count(pixel => pixel.a > 32);
            int color = pixels.Count(pixel => pixel.r + pixel.g + pixel.b > 40);
            string variant = style == PassStyle.Albedo ? "albedo" : style == PassStyle.IconMaterial ? "icon-material" : "native-material";
            File.WriteAllBytes(Path.Combine(Application.dataPath, $"phase46-render-{name}-{variant}.png"), ImageConversion.EncodeToPNG(readback));
            Logger.LogInfo($"46 render {name} {variant} coverage={visible} rgbPixels={color} " +
                $"ambientUnchanged={ambient == RenderSettings.ambientLight} previewKeywordUnchanged={previewKeyword == Shader.IsKeywordEnabled("WeaponPreview")}");
        }
        finally
        {
            RenderTexture.active = active;
            commands.Release();
            foreach (var material in materials) Destroy(material);
            Destroy(readback);
            target.Release();
            Destroy(target);
        }
    }

    internal static Item Detached(object catalog, string slot, string template, string replace, string replacementSlot = null)
    {
        var type = catalog.GetType();
        var create = (Func<string, Item>)Delegate.CreateDelegate(typeof(Func<string, Item>), catalog, type.GetMethod("Create", Internal));
        if (slot == null) return create(template);
        var spec = type.GetMethod("Default", Internal).Invoke(catalog, new object[] { slot, template });
        var specType = spec.GetType();
        if (replace != null)
        {
            var partSlot = replacementSlot ?? (slot == "Headwear" ? "mod_equipment" : "Front_plate");
            var children = ((IEnumerable)Property(spec, "Children")).Cast<object>().Where(child =>
                !string.Equals((string)Property(child, "Slot"), partSlot, StringComparison.OrdinalIgnoreCase)).ToList();
            children.Add(type.GetMethod("Default", Internal).Invoke(catalog, new object[] { partSlot, replace }));
            var parts = Array.CreateInstance(specType, children.Count);
            for (int i = 0; i < children.Count; i++) parts.SetValue(children[i], i);
            spec = Activator.CreateInstance(specType, new object[] { slot, template, Property(spec, "Durability"),
                Property(spec, "MaxDurability"), Property(spec, "Toggle"), Property(spec, "OriginalMaxDurability"), Property(spec, "RepairBuff"), parts });
        }
        var builderType = type.Assembly.GetType("AmmoGraph.Client.VirtualEquipmentBuilder", true);
        var builder = Activator.CreateInstance(builderType, Internal, null, new object[] { create, false }, null);
        return (Item)builderType.GetMethod("CreatePresentation", Internal).Invoke(builder, new[] { spec });
    }

    void RequireMainThread()
    {
        if (Thread.CurrentThread.ManagedThreadId != mainThread)
            throw new InvalidOperationException("A native rendering continuation left the Unity thread");
    }

    static object Property(object value, string name) =>
        value?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);

    void OnDisable()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
    }
}
