using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceCameraRender : IDisposable
    {
        const string PreviewKeyword = "WeaponPreview";
        readonly Camera camera;
        readonly RawImage image;
        readonly Light[] lights;
        readonly GameObject content;
        readonly int depth, samples;
        readonly RenderTextureFormat format;
        readonly RenderTextureReadWrite colorSpace;
        readonly bool keepImageWhenHidden, verifySharedLayer;
        RenderTexture target;
        bool drawing, disposed;

        internal double LastMilliseconds { get; private set; }
        internal int DepthChecks { get; private set; }
        internal double DepthMilliseconds { get; private set; }
        internal RenderTexture Target => target;

        internal ReferenceCameraRender(Camera camera, RawImage image, GameObject content, Light[] lights,
            int depth, int samples, RenderTextureFormat format, RenderTextureReadWrite colorSpace, bool keepImageWhenHidden = false,
            bool verifySharedLayer = false)
        {
            this.camera = camera;
            this.image = image;
            Publish(null);
            this.content = content;
            this.lights = lights;
            this.depth = depth;
            this.samples = samples;
            this.format = format;
            this.colorSpace = colorSpace;
            this.keepImageWhenHidden = keepImageWhenHidden;
            this.verifySharedLayer = verifySharedLayer;
            camera.enabled = false;
            camera.renderingPath = RenderingPath.DeferredShading;
            SetLights(false);
            Camera.onPreCull = GuardIdleForeign + Camera.onPreCull;
        }

        void GuardIdleForeign(Camera other)
        {
            if (drawing || other == camera || content == null || !content.activeSelf ||
                !verifySharedLayer && (other.cullingMask & camera.cullingMask) == 0) return;
            content.SetActive(false);
            if (!keepImageWhenHidden) Publish(null);
        }

        internal bool Draw() => Draw(camera.Render);

        internal bool Draw(CommandBuffer overlay, Action prepare)
        {
            if (disposed || drawing || !image.isActiveAndEnabled || !EnsureTarget()) return false;
            overlay.Clear();
            prepare();
            camera.AddCommandBuffer(CameraEvent.AfterEverything, overlay);
            try { return Render(camera.Render, target, true); }
            finally { camera.RemoveCommandBuffer(CameraEvent.AfterEverything, overlay); }
        }

        internal bool Draw(Action render)
        {
            if (disposed || drawing || !image.isActiveAndEnabled || !EnsureTarget())
            {
                LastMilliseconds = 0;
                return false;
            }
            return Render(render, target, true);
        }

        internal Ray RayForTexel(Vector2 viewport) => RayForViewport(viewport, HasImage);

        internal Ray RayForRenderTexel(Vector2 viewport) => RayForViewport(viewport, target != null && target.IsCreated());

        internal void Frame(float fieldOfView, Vector2 shift)
        {
            camera.fieldOfView = fieldOfView;
            camera.ResetProjectionMatrix();
            if (shift == Vector2.zero) return;
            // Shift the projection in screen space while retaining the camera's optical center.
            var projection = camera.projectionMatrix;
            projection.m02 -= 2 * shift.x;
            projection.m12 -= 2 * shift.y;
            camera.projectionMatrix = projection;
        }

        Ray RayForViewport(Vector2 viewport, bool quantize)
        {
            // Use the rendered pixel center for both visual and native geometry. The confirmed
            // ray is still the exact ray through that pixel and stays fixed after selection.
            if (quantize)
                viewport = new Vector2((Mathf.Floor(viewport.x * target.width) + .5f) / target.width,
                    (Mathf.Floor(viewport.y * target.height) + .5f) / target.height);
            return camera.ViewportPointToRay(viewport);
        }

        internal ReferenceDepth ProbeDepth(Vector3 point)
        {
            if (disposed || drawing || target == null || !target.IsCreated() || content == null || !content.activeSelf)
                return ReferenceDepth.Unavailable;
            long started = Stopwatch.GetTimestamp();
            try
            {
                return ReferenceDepthProbe.Compare(camera, target, point, output =>
                {
                    var oldTarget = camera.targetTexture;
                    try
                    {
                        camera.targetTexture = output;
                        return Render(camera.Render, output, false);
                    }
                    finally { if (camera.targetTexture == output) camera.targetTexture = oldTarget; }
                });
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException ||
                error is NotSupportedException || error is UnityException) { return ReferenceDepth.Unavailable; }
            finally
            {
                DepthChecks++;
                DepthMilliseconds += RuntimeDiagnostics.Elapsed(started);
            }
        }

        bool Render(Action render, RenderTexture output, bool publish)
        {
            if (content == null || !content.activeInHierarchy) return false;
            VerifyLayer();
            bool foreign = false;
            var elapsed = Stopwatch.StartNew();
            var before = RenderTexture.active;
            var state = new PreviewState();
            drawing = true;
            Camera.CameraCallback suspend = other =>
            {
                if (other == camera || foreign) return;
                foreign = true;
                state.Dispose();
                SetLights(false);
                if ((verifySharedLayer || (other.cullingMask & camera.cullingMask) != 0) && content != null)
                    content.SetActive(false);
                if (RenderTexture.active == output) RenderTexture.active = before;
            };
            // Suspend our state before existing CameraImage callbacks prepare a nested foreign camera.
            Camera.onPreCull = suspend + Camera.onPreCull;
            try
            {
                SetLights(true);
                render();
                if (!foreign) VerifyLayer();
                if (!foreign && publish) Publish(target);
                return !foreign;
            }
            catch
            {
                if (publish) Publish(null);
                throw;
            }
            finally
            {
                Camera.onPreCull -= suspend;
                state.Dispose();
                SetLights(false);
                if (foreign) Publish(null);
                if (RenderTexture.active == output) RenderTexture.active = before;
                drawing = false;
                if (publish) LastMilliseconds = elapsed.Elapsed.TotalMilliseconds;
            }
        }

        void VerifyLayer()
        {
            if (verifySharedLayer && (ReferenceRenderLayers.Occupied(content, camera.cullingMask) & camera.cullingMask) != 0)
                throw new NotSupportedException("The reference rendering layer is now occupied by foreign geometry");
        }

        void Publish(RenderTexture texture)
        {
            if (image == null) return;
            image.texture = texture;
            image.color = texture != null ? Color.white : Color.clear;
        }

        internal bool HasImage => target != null && target.IsCreated() && image != null && image.texture == target;
        internal void ClearImage() => Publish(null);

        internal bool HideLostImage()
        {
            if (image == null || ReferenceEquals(image.texture, null) || HasImage) return false;
            Publish(null);
            return true;
        }

        bool EnsureTarget()
        {
            var rect = image.rectTransform.rect;
            if (rect.width < 1 || rect.height < 1) return false;
            float scale = Mathf.Min(2, 2048 / Mathf.Max(rect.width, rect.height));
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(rect.height * scale));
            if (target != null && target.width == width && target.height == height && target.IsCreated()) return true;
            ReleaseTarget();
            target = new RenderTexture(width, height, depth, format, colorSpace)
                { name = "AmmoGraph reference target", antiAliasing = samples, anisoLevel = 4 };
            if (!target.Create())
            {
                ReleaseTarget();
                return false;
            }
            camera.aspect = (float)width / height;
            camera.targetTexture = target;
            return true;
        }

        void SetLights(bool enabled)
        {
            foreach (var light in lights)
                if (light != null) light.enabled = enabled;
        }

        void ReleaseTarget()
        {
            if (target == null) return;
            if (camera != null && camera.targetTexture == target) camera.targetTexture = null;
            if (image != null && image.texture == target) Publish(null);
            target.Release();
            Object.Destroy(target);
            target = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Camera.onPreCull -= GuardIdleForeign;
            SetLights(false);
            ReleaseTarget();
        }

        // Restore only the values this invocation still owns. Fog and unrelated keywords are never changed.
        sealed class PreviewState : IDisposable
        {
            readonly bool keyword = Shader.IsKeywordEnabled(PreviewKeyword);
            readonly AmbientMode mode = RenderSettings.ambientMode;
            readonly float intensity = RenderSettings.ambientIntensity;
            readonly Color sky = RenderSettings.ambientSkyColor;
            bool disposed;

            internal PreviewState()
            {
                if (!keyword) Shader.EnableKeyword(PreviewKeyword);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientIntensity = 1f;
                // In Unity, ambientLight is an alias for ambientSkyColor.
                RenderSettings.ambientSkyColor = Color.black;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (!keyword && Shader.IsKeywordEnabled(PreviewKeyword)) Shader.DisableKeyword(PreviewKeyword);
                if (RenderSettings.ambientSkyColor.Equals(Color.black)) RenderSettings.ambientSkyColor = sky;
                if (RenderSettings.ambientIntensity == 1f) RenderSettings.ambientIntensity = intensity;
                if (RenderSettings.ambientMode == AmbientMode.Flat) RenderSettings.ambientMode = mode;
            }
        }
    }
}
