using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using UnityEngine;
using Object = UnityEngine.Object;
using IconSettings = IconCreatorBase<EFT.InventoryLogic.Item, ItemIcon>.IconRenderSettings;

namespace AmmoGraph.Client
{
    internal static class NativeIconCapture
    {
        static readonly int ShadowTexture = Shader.PropertyToID("_Shadow");
#if AMMOGRAPH_DIAGNOSTICS
        internal static Action AfterRender { get; set; }
#endif

        // This is a synchronous native framing and camera pass. Neither the camera, the
        // lighting changes nor the active pooled model may survive a yield.
        internal static NativeItemArt Capture(ItemIconCreator creator, Camera prefab, GameObject model, PreviewPivot pivot, IntVec2 size)
        {
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour.enabled && behaviour.GetType().Assembly != typeof(Item).Assembly)
                    throw new NotSupportedException("The detached icon model has an unverified enabled script");
            var active = RenderTexture.active;
            var settings = IconSettings.Store();
            var transform = model.transform;
            var priorParent = transform.parent;
            var priorPosition = transform.localPosition;
            var priorRotation = transform.localRotation;
            var priorScale = transform.localScale;
            var priorActive = model.activeSelf;
            var parts = model.GetComponentsInChildren<Transform>(true);
            var priorLayers = Array.ConvertAll(parts, part => part.gameObject.layer);
            var materials = new Dictionary<Renderer, Material[]>();
            var ownedMaterials = new HashSet<Material>();
            var targets = new List<RenderTexture>(4);
            var parent = new GameObject("AmmoGraph icon capture");
            parent.SetActive(false);
            Texture2D texture = null;
            Camera camera = null;
            try
            {
                camera = Object.Instantiate(prefab, parent.transform, false);
                camera.enabled = false;
                camera.gameObject.SetActive(true);
                var shadow = camera.GetComponent<IconShadow>();
                if (shadow == null) throw new NotSupportedException("The native camera has no IconShadow");
                foreach (var behaviour in camera.GetComponentsInChildren<Behaviour>(true))
                {
                    if (behaviour == camera || behaviour == shadow || behaviour is Light) continue;
                    if (behaviour == null || behaviour.GetType().Assembly.GetName().Name != "Assembly-CSharp-firstpass" ||
                        behaviour.GetType().FullName != "UnityStandardAssets.ImageEffects.Antialiasing")
                        throw new NotSupportedException("Unexpected native icon camera component");
                    behaviour.enabled = false;
                }
                shadow.enabled = false;
                camera.transform.position = new Vector3(0, -10, -1);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.useOcclusionCulling = false;
                camera.cullingMask = 1 << LayersMaskController.WeaponPreview;
                var staged = Temporary(targets, size.X * 2, size.Y * 2, true);
                camera.targetTexture = staged;

                transform.SetParent(camera.transform);
                if (pivot != null && pivot.Icon != null)
                {
                    transform.localPosition = Vector3.zero;
                    transform.rotation = Quaternion.identity;
                    transform.localScale = Vector3.one;
                    creator.PoseModelByPivot(model, camera, (float)size.X / size.Y, pivot.Icon);
                }
                else
                {
                    camera.orthographic = true;
                    var bounds = creator.GetBounds(model);
                    creator.PoseModelByBounds(model, camera, ref bounds);
                }
                camera.aspect = (float)size.X / size.Y;

                // Menu fixtures render far from native preview objects. The tight local far
                // plane still encloses the same native model after translating it with the camera.
                camera.transform.position += new Vector3(768, 0, 0);
                camera.farClipPlane = Mathf.Min(camera.farClipPlane, 20);
                TransformTools.SetLayersRecursively(model, LayersMaskController.WeaponPreview);
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    var originals = renderer.sharedMaterials;
                    materials.Add(renderer, originals);
                    var copies = Array.ConvertAll(originals, source =>
                    {
                        if (source == null) return null;
                        var copy = new Material(source);
                        ownedMaterials.Add(copy);
                        return copy;
                    });
                    renderer.sharedMaterials = copies;
                }

                new ShaderReplacer().Replace(model);
                foreach (var light in camera.GetComponentsInChildren<Light>(true)) light.enabled = true;
                model.SetActive(true);
                parent.SetActive(true);
                try
                {
                    IconSettings.Reset();
                    camera.Render();
#if AMMOGRAPH_DIAGNOSTICS
                    AfterRender?.Invoke();
#endif
                }
                finally { settings.Restore(); }

                shadow.SetTexDimension(staged.width, staged.height);
                var shadowPass = shadow.ShadowMaterial;
                var blitPass = shadow.BlitMaterial;
                if (shadowPass != null) ownedMaterials.Add(shadowPass);
                if (blitPass != null) ownedMaterials.Add(blitPass);
                var downsample = Temporary(targets, size.X, size.Y);
                if (shadowPass != null && blitPass != null && shadowPass.shader.isSupported && blitPass.shader.isSupported)
                {
                    var mask = Temporary(targets, staged.width, staged.height);
                    var blur = Temporary(targets, Mathf.Max(1, staged.width / 4), Mathf.Max(1, staged.height / 4));
                    Graphics.Blit(staged, mask, shadowPass);
                    for (int pass = 0; pass < 8; pass++)
                    {
                        Graphics.Blit(mask, blur);
                        Graphics.Blit(blur, mask);
                    }
                    blitPass.SetTexture(ShadowTexture, mask);
                    Graphics.Blit(staged, downsample, blitPass);
                    blitPass.SetTexture(ShadowTexture, null);
                }
                else Graphics.Blit(staged, downsample);

                texture = IconCreatorBase<Item, ItemIcon>.GetTexture(size.X, size.Y);
                RenderTexture.active = downsample;
                texture.ReadPixels(new Rect(0, 0, size.X, size.Y), 0, 0, false);
                texture.Apply();
                if (!HasVisiblePixels(texture)) throw new NotSupportedException("The native model produced an empty icon");
                var sprite = IconCreatorBase<Item, ItemIcon>.CreateSprite(texture);
                if (sprite == null) throw new NotSupportedException("EFT did not supply an icon sprite");
                var result = NativeItemArt.Generated(sprite, texture);
                texture = null;
                return result;
            }
            finally
            {
                try
                {
                    parent.SetActive(false);
                    if (camera != null) camera.targetTexture = null;
                    RenderTexture.active = active;
                    foreach (var target in targets) RenderTexture.ReleaseTemporary(target);
                    foreach (var entry in materials)
                    {
                        if (entry.Key == null) continue;
                        foreach (var material in entry.Key.sharedMaterials)
                            if (material != null && Array.IndexOf(entry.Value, material) < 0) ownedMaterials.Add(material);
                        entry.Key.sharedMaterials = entry.Value;
                    }
                }
                finally
                {
                    try
                    {
                        foreach (var material in ownedMaterials) Object.DestroyImmediate(material);
                        for (int i = 0; i < parts.Length; ++i)
                            if (parts[i] != null) parts[i].gameObject.layer = priorLayers[i];
                        if (model != null)
                        {
                            model.SetActive(false);
                            transform.SetParent(priorParent, false);
                            transform.localPosition = priorPosition;
                            transform.localRotation = priorRotation;
                            transform.localScale = priorScale;
                            model.SetActive(priorActive);
                        }
                    }
                    finally
                    {
                        try
                        {
                            // A failed rollback must give the native model owner a chance to recover
                            // its model before Unity destroys a parent still holding that model.
                            if (model != null && transform.IsChildOf(parent.transform)) Object.Destroy(parent);
                            else Object.DestroyImmediate(parent);
                            if (texture != null) Object.DestroyImmediate(texture);
                        }
                        finally { RenderTexture.active = active; }
                        if (RuntimeDiagnostics.Current?.TraceIcons == true)
                            RuntimeDiagnostics.Current.Event($"Icon capture cleanup render_settings_restored={settings.Equals(IconSettings.Store())}" +
                                $" active_target_restored={active == RenderTexture.active} released_targets={targets.Count} released_materials={ownedMaterials.Count}");
                    }
                }
            }
        }

        static bool HasVisiblePixels(Texture2D texture)
        {
            foreach (var pixel in texture.GetPixels32())
                if (pixel.a > 32) return true;
            return false;
        }

        static RenderTexture Temporary(List<RenderTexture> owned, int width, int height, bool cameraTarget = false)
        {
            var target = cameraTarget
                ? RenderTexture.GetTemporary(width, height, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 8)
                : RenderTexture.GetTemporary(width, height);
            owned.Add(target);
            return target;
        }
    }
}
