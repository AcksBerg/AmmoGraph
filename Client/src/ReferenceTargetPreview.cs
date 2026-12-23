using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Screens;
using EFT.Utilities;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceTargetPreview : IDisposable
    {
        static Task draining;
        readonly NativeEditorData editor;
        readonly Action<string> log;
        readonly Scene scene;
        readonly GameObject host;
        readonly RawImage image;
        readonly Camera camera;
        readonly ReferenceCameraRender rendering;
        readonly Light[] ownedLights;
        readonly float[] lightIntensities;
        readonly float defaultFieldOfView;
        readonly float reservedFooter;
        readonly RuntimeDiagnostics diagnostics;
        AsyncOperation unload;
        readonly PlayerModelLoader loader = new PlayerModelLoader();
        readonly XCoordRotation rotation;
        readonly float? initialYaw, initialPitch;
        readonly float rotationSpeed;
        readonly Vector3 viewPivot;
        readonly VirtualEquipmentBuilder builder;
        readonly ReferenceModelLoad model;
        readonly InventoryEquipment equipment;
        readonly bool hideModelBetweenQueries;
        ReferenceTargetGeometry geometry;
        PlateOverhaulLayout.ShapeEditorChanges plateEditor;
        ReferenceOverlay overlay;
        Collider[] plateShapes = Array.Empty<Collider>();
        Collider[][] outlinePlates = Array.Empty<Collider[]>();
        Collider[][] outlineIntegrated = Array.Empty<Collider[]>();
        IReadOnlyList<EquipmentSpec> outlineEquipment;
        bool showPlateOutline, showIntegratedOutline;
        MenuPlayerPoser poser;
        SimulationRequest desired, applied;
        SimulationRequest publishedRequest;
        NativeHitZoneCatalog publishedCatalog;
        Vector3 publishedPosition;
        Quaternion publishedRotation;
        Matrix4x4 publishedProjection, publishedCameraToWorld;
        Task work;
        bool assigningWork;
        Vector3 pivot;
        Vector2 drawnSize;
        Vector2 pan;
        float zoom = 1, brightness = 1, defaultYaw, pitch;
        string appliedRevision, publishedRevision;
        bool dirty, disposed, quitting, markerCheckPending;
        float markerStableAt;
        internal bool Ready => !dirty && CanAdjustView;
        internal bool CanAdjustView => !disposed && geometry != null && applied == desired && work?.IsCompleted == true &&
            appliedRevision == publishedRevision && rendering.HasImage;
        internal bool CanPick(SimulationRequest request) => CanAdjustView && publishedRequest == request &&
            ReferenceEquals(publishedCatalog, geometry.Catalog) && drawnSize == image.rectTransform.rect.size &&
            camera.projectionMatrix.Equals(publishedProjection) && camera.cameraToWorldMatrix.Equals(publishedCameraToWorld);
        internal float Yaw => rotation.CurrentYaw;
        internal float Pitch => pitch;
        Quaternion Tilt => Quaternion.AngleAxis(pitch, camera.transform.right);
        internal string Issue { get; private set; }
        internal RawImage Image => image;
        internal static bool CanOpen => draining == null || draining.IsCompleted;
        internal int DrawCount { get; private set; }
        internal double PeakDrawMilliseconds { get; private set; }
        internal double GeometryMilliseconds { get; private set; }
        internal double TotalDrawMilliseconds { get; private set; }
        internal int DrawAttempts { get; private set; }
        internal bool IsClosing => disposed;
        internal bool OwnsScene => scene.IsValid() && scene.isLoaded;
        internal bool Unloading => unload != null && !unload.isDone;
        internal int Cameras => camera != null ? 1 : 0;
        internal int Lights => ownedLights.Count(light => light != null);
        internal int RenderTextures => rendering.Target != null ? 1 : 0;
        internal int DepthChecks => rendering.DepthChecks;
        internal double DepthMilliseconds => rendering.DepthMilliseconds;
        internal int PendingLoads => work?.IsCompleted == false ? 1 : 0;
        internal int DependencyLeases => model.DependencyLeases;
        internal int SlotCheckouts => model.SlotCheckouts;
        internal int SlotReturns => model.SlotReturns;
        internal int GeometryProxies => geometry == null ? 0 : geometry.ShapeCount + geometry.SurfaceCount;
        internal int OwnedMeshes => (geometry?.BakedMeshCount ?? 0) + (overlay?.MeshCount ?? 0);
        internal int OverlayMaterials => overlay?.MaterialCount ?? 0;
        internal int OverlayBuffers => overlay == null ? 0 : 1;
        internal string GeometryDigest => geometry?.Catalog.GeometryDigest;

        internal ReferenceTargetPreview(NativeEditorData editor, SimulationRequest draft, RawImage image, Action<string> log)
            : this(editor, draft, image, log, null) { }

        internal ReferenceTargetPreview(NativeEditorData editor, SimulationRequest draft, RawImage image, Action<string> log,
            float? yaw, float reservedFooter = 0)
            : this(editor, draft, image, log, yaw, reservedFooter, null) { }

        internal ReferenceTargetPreview(NativeEditorData editor, SimulationRequest draft, RawImage image, Action<string> log,
            float? yaw, float reservedFooter, float? pitch)
        {
            initialYaw = yaw;
            initialPitch = pitch;
            this.reservedFooter = reservedFooter;
            diagnostics = RuntimeDiagnostics.Current?.TrackResources == true ? RuntimeDiagnostics.Current : null;
            this.editor = editor;
            this.log = log;
            this.image = image;
            if (!CanOpen) throw new InvalidOperationException("The previous reference model is still closing");
            bool hideout = new NativeMenuContext(allowHideoutPresentation: true).IsHideout;
            if (EftScreenManager.Instance == null || !EftScreenManager.Instance.TryGetScreen(EEftScreenType.Inventory, out var current) ||
                !(current is InventoryScreen screen)) throw new NotSupportedException("The Character screen is unavailable");
            var profile = Read<Profile>(screen, "_profile");
            var panel = Read<OverallScreen>(screen, "_overallScreen")?.PlayerModelWithStatsWindow;
            var view = Read<PlayerModelView>(panel, "_playerModelView");
            var imageSettings = panel?.GetComponentsInChildren<CameraImage>(true)
                .FirstOrDefault(candidate => candidate.targetCamera != null && candidate.targetCamera.GetComponent<CameraLightSwitcher>() != null);
            var sourceCamera = imageSettings?.targetCamera;
            var nativeLights = sourceCamera != null ? sourceCamera.GetComponent<CameraLightSwitcher>()?.Lights : null;
            if (profile == null || view == null || nativeLights == null || nativeLights.Count == 0)
                throw new NotSupportedException("The native Character model presentation is unavailable");
            var nativeRotation = Read<XCoordRotation>(panel, "_rotator");
            var sourcePosition = view.ModelPlayerPoser != null ? view.ModelPlayerPoser.transform.position :
                view.transform.TransformPoint(Read<Vector3>(view, "_position"));
            var layer = ChooseLayer(out bool sharedCameraLayer);
            hideModelBetweenQueries = hideout || sharedCameraLayer;
            var customization = new BodyCustomization(profile.Customization);
            var side = profile.Info.Side;
            builder = new VirtualEquipmentBuilder(editor.Create, false);
            equipment = BuildEquipment(draft);
            model = new ReferenceModelLoad(loader, new PlayerVisualRepresentation(new JsonType.PlayerInfo { Side = side }, customization, equipment), diagnostics != null);

            scene = SceneManager.CreateScene("AmmoGraph reference target", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            host = Root("AmmoGraph reference target model");
            host.SetActive(false);
            host.transform.position = new Vector3(512, 512, 512);
            camera = Root("AmmoGraph reference target camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.cullingMask = 1 << layer;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 40;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.10f, .11f, .12f, 1);
            defaultFieldOfView = camera.fieldOfView = sourceCamera.fieldOfView;
            camera.allowHDR = sourceCamera.allowHDR;
            viewPivot = host.transform.position + Vector3.up * .93f;
            float distance = 1.15f / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
            camera.transform.SetPositionAndRotation(viewPivot - sourceCamera.transform.forward * distance, sourceCamera.transform.rotation);
            ownedLights = nativeLights.Where(source => source != null).Select(source => CopyLight(source, sourcePosition, layer)).ToArray();
            lightIntensities = ownedLights.Select(light => light.intensity).ToArray();
            rendering = new ReferenceCameraRender(camera, image, host, ownedLights, imageSettings.TextureDepth, imageSettings.Antialiasing,
                imageSettings.TextureFormat, imageSettings.RenderTextureReadWrite, keepImageWhenHidden: hideModelBetweenQueries,
                verifySharedLayer: sharedCameraLayer);
            rotation = host.AddComponent<XCoordRotation>();
            rotationSpeed = Read<float>(nativeRotation, "_rotationSpeed");
            AccessTools.Field(typeof(XCoordRotation), "_rotationSpeed").SetValue(rotation, rotationSpeed);
            Application.quitting += Quit;
            desired = draft;
            AssignWork(() => Load(layer, draft));
            diagnostics?.ReferenceOpened(this);
        }

        static T Read<T>(object instance, string name) => instance == null ? default :
            (T)AccessTools.Field(instance.GetType(), name).GetValue(instance);

        int ChooseLayer(out bool sharedCameraLayer)
        {
            var cameras = Camera.allCameras;
            int cameraLayers = cameras.Aggregate(0, (mask, active) => mask | active.cullingMask);
            int renderLayers = ReferenceRenderLayers.Occupied();
            int layer = Enumerable.Range(8, 24).FirstOrDefault(candidate => ((cameraLayers | renderLayers) & (1 << candidate)) == 0);
            sharedCameraLayer = layer == 0;
            if (!sharedCameraLayer) return layer;

            // A broad camera mask does not establish that the layer contains foreign geometry.
            // Keep the model inactive between private draws when another camera can see its layer.
            layer = Enumerable.Range(8, 24).FirstOrDefault(candidate => (renderLayers & (1 << candidate)) == 0);
            string cameraSummary = string.Join(", ", cameras.Take(16).Select(active => $"{active.name}=0x{active.cullingMask:X8}"));
            log?.Invoke($"Reference camera layers: camera_mask=0x{cameraLayers:X8} renderer_mask=0x{renderLayers:X8} selected={layer} cameras={cameraSummary}");
            if (layer == 0) throw new NotSupportedException("No unused rendering layer is available for the native reference character");
            return layer;
        }

        GameObject Root(string name)
        {
            var node = new GameObject(name);
            SceneManager.MoveGameObjectToScene(node, scene);
            return node;
        }

        Light CopyLight(Light source, Vector3 origin, int layer)
        {
            var light = Root("AmmoGraph reference target light").AddComponent<Light>();
            light.enabled = false;
            light.cullingMask = 1 << layer;
            light.type = source.type;
            light.range = source.range;
            light.spotAngle = source.spotAngle;
            light.innerSpotAngle = source.innerSpotAngle;
            light.color = source.color;
            light.intensity = source.intensity * 1.08f;
            light.renderMode = source.renderMode;
            light.shadows = source.shadows;
            light.shadowStrength = source.shadowStrength;
            light.transform.SetPositionAndRotation(host.transform.position + source.transform.position - origin, source.transform.rotation);
            return light;
        }

        InventoryEquipment BuildEquipment(SimulationRequest draft)
        {
            var detached = (InventoryEquipment)editor.Create(NativeBallisticsAdapter.EquipmentTemplateId);
            foreach (var spec in draft.Equipment)
                if (!Enum.TryParse(spec.Slot, out EquipmentSlot slot) || !VisibleSlot(slot))
                    throw new NotSupportedException("Unsupported reference equipment slot " + spec.Slot);
            builder.Build(detached, null, draft.Equipment);
            return detached;
        }

        static bool VisibleSlot(EquipmentSlot slot) => slot == EquipmentSlot.Headwear || slot == EquipmentSlot.Eyewear ||
            slot == EquipmentSlot.FaceCover || slot == EquipmentSlot.ArmorVest || slot == EquipmentSlot.TacticalVest;

        async Task Load(int layer, SimulationRequest draft)
        {
            try
            {
                await model.Load(host.transform, layer);
                if (disposed) return;
                poser = loader.ModelPlayerPoser;
                if (poser == null || poser.gameObject.scene != scene)
                    throw new NotSupportedException("Native loader did not publish an owned character");
                model.RequireEquipment(draft.Equipment);
                pivot = poser.transform.position;
                rotation.Init(poser.transform);
                defaultYaw = rotation.CurrentYaw;
                if (initialYaw is float yaw) rotation.SetRotation(yaw);
                model.Show(host);
                var elapsed = Stopwatch.StartNew();
                geometry = new ReferenceTargetGeometry(poser, editor.Adapter().GetCatalog());
                plateEditor = PlateOverhaulLayout.WatchShapeEditor();
                GeometryMilliseconds = elapsed.Elapsed.TotalMilliseconds;
                pitch = initialPitch ?? 0;
                ApplyTilt();
                MarkApplied(draft);
            }
            catch (OperationCanceledException) when (disposed) { }
            catch (Exception error) { Fail(error); }
            finally { HideIdleModel(); }
        }

        // Hideout and shared-camera previews keep the owned model inactive across frames.
        // The last successful private draw remains available for presentation and picking.
        void HideIdleModel()
        {
            if (hideModelBetweenQueries && host != null && host.activeSelf) host.SetActive(false);
        }

        bool ShowForQuery()
        {
            if (!hideModelBetweenQueries || host.activeSelf) return false;
            model.Show(host);
            return true;
        }

        void AssignWork(Func<Task> start)
        {
            assigningWork = true;
            try { work = start(); }
            finally { assigningWork = false; }
        }

        // Preserve the native yaw pivot and tilt the owned character about the viewing center.
        void ApplyTilt()
        {
            poser.transform.position = pivot - poser.transform.TransformVector(geometry.AxisOffset);
            if (pitch != 0) poser.transform.RotateAround(viewPivot, camera.transform.right, pitch);
        }

        internal void SetProtectionOutlines(bool plates, bool integrated)
        {
            if (showPlateOutline == plates && showIntegratedOutline == integrated) return;
            showPlateOutline = plates;
            showIntegratedOutline = integrated;
            ClearOutlines();
            dirty = true;
        }

        internal void SetBrightness(float multiplier)
        {
            if (disposed || brightness == multiplier) return;
            brightness = multiplier;
            for (int i = 0; i < ownedLights.Length; i++) ownedLights[i].intensity = lightIntensities[i] * multiplier;
            dirty = true;
        }

        void ClearOutlines()
        {
            outlineEquipment = null;
            plateShapes = Array.Empty<Collider>();
            outlinePlates = Array.Empty<Collider[]>();
            outlineIntegrated = Array.Empty<Collider[]>();
            overlay?.ClearOutlines();
        }

        internal void Tick(SimulationRequest request)
        {
            if (disposed || Issue != null || !image.isActiveAndEnabled) return;
            desired = request;
            if (rendering.HideLostImage()) dirty = true;
            if (work?.IsCompleted != true || geometry == null) return;
            if (applied != desired)
            {
                string revision = PreciseTargetSelection.VisualRevision(desired.Equipment);
                if (revision != appliedRevision)
                {
                    rendering.ClearImage();
                    AssignWork(() => ChangeEquipment(desired));
                    return;
                }
                MarkApplied(desired);
            }
            var size = image.rectTransform.rect.size;
            bool needsDraw = dirty || drawnSize != size || markerCheckPending && Time.unscaledTime >= markerStableAt;
            bool editorChanged = plateEditor?.TakeChange(Time.unscaledTime) == true;
            if (!needsDraw && !editorChanged)
            {
                if (DrawCount > 0 && !rendering.HasImage && !host.activeSelf)
                    Fail(new NotSupportedException("A foreign camera overlaps the reference preview"));
                return;
            }
            try
            {
                if (!VerifyCurrentGeometry() && !needsDraw) return;
                drawnSize = size;
                dirty = false;
                if (!host.activeSelf) model.Show(host);
                if (overlay == null) overlay = new ReferenceOverlay();
                bool completed = rendering.Draw(overlay.Commands, PrepareOverlays);
                DrawAttempts++;
                TotalDrawMilliseconds += rendering.LastMilliseconds;
                PeakDrawMilliseconds = Math.Max(PeakDrawMilliseconds, rendering.LastMilliseconds);
                if (completed)
                {
                    publishedRevision = appliedRevision;
                    publishedRequest = applied;
                    publishedCatalog = geometry.Catalog;
                    publishedPosition = poser.transform.position;
                    publishedRotation = poser.transform.rotation;
                    publishedProjection = camera.projectionMatrix;
                    publishedCameraToWorld = camera.cameraToWorldMatrix;
                    DrawCount++;
                }
                else
                {
                    if (size.x >= 1 && size.y >= 1)
                        Fail(new NotSupportedException("The owned reference render could not publish"));
                }
            }
            catch (Exception error) { Fail(error); }
            finally { HideIdleModel(); }
        }

        async Task ChangeEquipment(SimulationRequest draft)
        {
            try
            {
                var previous = applied.Equipment.ToDictionary(spec => spec.Slot, StringComparer.Ordinal);
                var next = draft.Equipment.ToDictionary(spec => spec.Slot, StringComparer.Ordinal);
                var staged = BuildEquipment(draft);
                var changed = previous.Keys.Union(next.Keys).Where(key =>
                {
                    previous.TryGetValue(key, out var before);
                    next.TryGetValue(key, out var after);
                    return before?.VisualKey != after?.VisualKey;
                }).Select(key => (EquipmentSlot)Enum.Parse(typeof(EquipmentSlot), key)).ToArray();

                // Retire outgoing parts before native slot checks for the validated replacement configuration.
                foreach (var slot in changed)
                {
                    if (disposed) return;
                    var destination = equipment.GetSlot(slot);
                    if (destination.ContainedItem == null) continue;
                    var view = loader.PlayerBody.SlotViews.GetByKey(slot);
                    if (!destination.RemoveItem(false).Succeeded) throw new InvalidOperationException("Native detached slot removal failed");
                    _ = view.ContainedItem;
                    if (view.LoadingJob != null) await view.LoadingJob;
                }
                foreach (var slot in changed)
                {
                    if (disposed) return;
                    var from = staged.GetSlot(slot);
                    var item = from.ContainedItem;
                    if (item == null) continue;
                    var destination = equipment.GetSlot(slot);
                    var view = loader.PlayerBody.SlotViews.GetByKey(slot);
                    if (!from.RemoveItem(false).Succeeded || !destination.Add(item, false).Succeeded)
                        throw new InvalidOperationException("Native detached slot replacement failed");
                    _ = view.ContainedItem;
                    if (view.LoadingJob != null) await view.LoadingJob;
                    if (disposed) return;
                    if (view.Model == null) throw new InvalidOperationException("Native slot did not publish a replacement model");
                }
                if (disposed) return;
                model.RequireEquipment(draft.Equipment);
                ShowForQuery();
                geometry.RefreshMeshes();
                MarkApplied(draft);
            }
            catch (Exception error) { Fail(error); }
            finally { HideIdleModel(); }
        }

        void MarkApplied(SimulationRequest draft)
        {
            applied = draft;
            appliedRevision = PreciseTargetSelection.VisualRevision(draft.Equipment);
            dirty = true;
        }

        internal void Rotate(float delta) => Rotate(delta, 0);

        internal void Rotate(float horizontal, float vertical)
        {
            if (!CanAdjustView) return;
            rotation.Rotate(horizontal);
            pitch = Mathf.Repeat(pitch + vertical * rotationSpeed, 360f);
            ApplyTilt();
            CameraChanged();
        }

        internal void Zoom(PointerEventData pointer)
        {
            if (!CanAdjustView || !Viewport(pointer.position, pointer.enterEventCamera, out var anchor)) return;
            float next = Mathf.Clamp(zoom * Mathf.Pow(1.22f, pointer.scrollDelta.y), 1, 5);
            if (next == zoom) return;
            var center = anchor - Vector2.one * .5f;
            pan = (pan - center) * (next / zoom) + center;
            zoom = next;
            CameraChanged();
        }

        internal void Pan(PointerEventData pointer)
        {
            if (!CanAdjustView || !Viewport(pointer.position, pointer.pressEventCamera, out var current) ||
                !Viewport(pointer.position - pointer.delta, pointer.pressEventCamera, out var previous)) return;
            pan += current - previous;
            CameraChanged();
        }

        internal void ResetCamera()
        {
            if (!CanAdjustView) return;
            zoom = 1;
            pan = Vector2.zero;
            pitch = 0;
            rotation.SetRotation(defaultYaw);
            ApplyTilt();
            CameraChanged();
        }

        void CameraChanged()
        {
            markerStableAt = Time.unscaledTime + .15f;
            dirty = true;
        }

        bool Viewport(Vector2 position, Camera eventCamera, out Vector2 viewport)
        {
            viewport = default;
            var rect = image.rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                image.rectTransform, position, eventCamera, out var local)) return false;
            viewport = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
            return true;
        }

        internal PreciseTargetSelection Pick(PointerEventData pointer, out string zone)
        {
            zone = null;
            if (!CanPick(desired) || image.texture == null)
            {
                ReportInputRejection();
                return null;
            }
            if (pointer.pointerCurrentRaycast.gameObject != image.gameObject ||
                !Viewport(pointer.position, pointer.pressEventCamera, out var uv) || uv.x < 0 || uv.x >= 1 || uv.y < 0 || uv.y >= 1)
            {
                ReportInputRejection(ReferencePickReason.Input);
                return null;
            }
            var reporter = RuntimeDiagnostics.Current;
            var report = reporter?.TraceReferencePicks == true ? new ReferencePickReport() : null;
            bool shown = false;
            try
            {
                shown = ShowForQuery();
                if (!ReferenceEquals(editor.Adapter().GetCatalog(), geometry.Catalog))
                {
                    dirty = true;
                    return null;
                }
                // Input can arrive after a drag updated the owned model and before the next
                // render. Query the pose of the image the player actually clicked on.
                var transform = poser.transform;
                var position = transform.position;
                var orientation = transform.rotation;
                bool restorePose = !position.Equals(publishedPosition) || !orientation.Equals(publishedRotation);
                try
                {
                    if (restorePose) transform.SetPositionAndRotation(publishedPosition, publishedRotation);
                    var picked = geometry.Pick(rendering.RayForTexel(uv), BuildEquipment(desired), appliedRevision, out zone, report, rendering.ProbeDepth);
                    if (picked == null && report != null) reporter.ReferencePickRejected(report, DescribeEquipment(report), uv, Yaw);
                    return picked;
                }
                finally
                {
                    if (restorePose) transform.SetPositionAndRotation(position, orientation);
                }
            }
            catch (Exception error)
            {
                if (report != null)
                {
                    report.Reason = ReferencePickReason.Pose;
                    reporter.ReferencePickRejected(report, DescribeEquipment(report), uv, Yaw);
                }
                Fail(error);
                return null;
            }
            finally { if (shown) HideIdleModel(); }
        }

        internal void ReportInputRejection(ReferencePickReason? reason = null)
        {
            var reporter = RuntimeDiagnostics.Current;
            if (reporter?.TraceReferencePicks != true) return;
            var report = new ReferencePickReport { Reason = reason ?? (appliedRevision != publishedRevision ||
                applied != null && applied != desired ? ReferencePickReason.Revision : ReferencePickReason.Readiness) };
            reporter.ReferencePickRejected(report, DescribeEquipment(report), yaw: Yaw);
        }

        string DescribeEquipment(ReferencePickReport report)
        {
            var renderer = report.UnknownRenderer ?? report.Surface?.Renderer;
            var body = loader.PlayerBody;
            var items = equipment.GetAllItems().Where(item => item.CurrentAddress?.Container is Slot);
            if (renderer != null && body != null)
            {
                foreach (var spec in desired.Equipment)
                {
                    var modelSlot = body.SlotViews.GetByKey((EquipmentSlot)Enum.Parse(typeof(EquipmentSlot), spec.Slot));
                    if (modelSlot?.Model == null || !renderer.transform.IsChildOf(modelSlot.Model.transform)) continue;
                    items = items.Where(item => ArmorState.SlotPath(item).Split('/')[0] == spec.Slot);
                    break;
                }
            }
            return string.Join(",", items.Take(24).Select(item => ArmorState.SlotPath(item) + "=" + item.StringTemplateId));
        }

        void PrepareOverlays()
        {
            FrameCharacter();
            if (showPlateOutline || showIntegratedOutline)
            {
                var specs = applied.Equipment;
                if (outlineEquipment == null || outlineEquipment.Count != specs.Count ||
                    !outlineEquipment.Zip(specs, (before, after) => EquipmentSpec.SameCoverage(before, after, Mathf.Epsilon)).All(same => same))
                {
                    var detached = BuildEquipment(applied);
                    if (showPlateOutline)
                    {
                        geometry.ActivatePlates(detached);
                        plateShapes = geometry.EquippedPlateShapes(detached);
                        outlinePlates = plateShapes.GroupBy(geometry.OutlineIdentity)
                            .Select(group => group.ToArray()).ToArray();
                    }
                    if (showIntegratedOutline) outlineIntegrated = IntegratedOutlines(detached);
                    overlay.ClearOutlines();
                    outlineEquipment = specs;
                }
                if (plateShapes.Length != 0 || outlineIntegrated.Length != 0) geometry.SynchronizeOutlineQueries();
                foreach (var zone in outlineIntegrated)
                    if (zone.Any(shape => geometry.IntegratedVisible(camera, shape)))
                        overlay.DrawOutline(zone, poser.transform, NativeSimulationPlot.LatestColor);
                foreach (var plate in outlinePlates)
                    if (plate.Any(shape => geometry.PlateVisible(camera, shape)))
                        overlay.DrawOutline(plate, poser.transform, ReferenceOverlay.PlateColor);
            }
            var target = desired.PreciseTarget;
            markerCheckPending = false;
            if (target != null && desired.TargetMatchesEquipment && target.GeometryDigest == geometry.Catalog.GeometryDigest &&
                geometry.CanShow(camera, target.MarkerAnchor, out _, rendering.RayForRenderTexel, MarkerDepth))
                overlay.DrawMarker(poser.transform, target, camera.transform, zoom);
        }

        void FrameCharacter()
        {
            rendering.Frame(defaultFieldOfView, Vector2.zero);
            if (!geometry.TryRotationBounds(camera, Tilt, viewPivot, out var modelBounds))
            {
                pan = Vector2.zero;
                return;
            }

            float bottom = Mathf.Clamp((reservedFooter + 4) / drawnSize.y, .015f, .8f);
            var viewport = Rect.MinMaxRect(.015f, bottom, .985f, .985f);
            float fit = Mathf.Min(1, Mathf.Min(viewport.width / modelBounds.width, viewport.height / modelBounds.height));
            float scale = fit * zoom;
            var center = Vector2.one * .5f;
            var first = viewport.min - (center + (modelBounds.min - center) * scale);
            var second = viewport.max - (center + (modelBounds.max - center) * scale);
            // Fit the whole model on an axis whenever it fits. On an oversized axis,
            // allow panning between the model edges to inspect the clipped regions.
            var min = Vector2.Min(first, second);
            var max = Vector2.Max(first, second);
            pan = new Vector2(Mathf.Clamp(pan.x, min.x, max.x), Mathf.Clamp(pan.y, min.y, max.y));
            if (zoom > 1)
            {
                // The overall bounds can contain empty corners, for example beside the head.
                var inset = Vector2.one * .035f;
                var safeArea = Rect.MinMaxRect(viewport.xMin + inset.x, viewport.yMin + inset.y, viewport.xMax - inset.x, viewport.yMax - inset.y);
                pan = geometry.KeepBodyInView(camera, safeArea, new Rect(min, max - min), scale, pan);
            }
            float fieldOfView = 2 * Mathf.Atan(Mathf.Tan(defaultFieldOfView * Mathf.Deg2Rad * .5f) / scale) * Mathf.Rad2Deg;
            rendering.Frame(fieldOfView, pan);
        }

        Collider[][] IntegratedOutlines(InventoryEquipment equipment)
        {
            try
            {
                return geometry.EquippedIntegratedShapes(equipment).GroupBy(geometry.OutlineIdentity)
                    .Select(group => group.ToArray()).ToArray();
            }
            catch (NotSupportedException error)
            {
                log?.Invoke("Reference integrated protection outlines unavailable · " + error.Message);
                return Array.Empty<Collider[]>();
            }
        }

        bool VerifyCurrentGeometry()
        {
            var catalog = editor.Adapter().GetCatalog();
            if (ReferenceEquals(catalog, geometry.Catalog)) return false;
            geometry.ReplaceCatalog(catalog);
            ClearOutlines();
            return true;
        }

        ReferenceDepth MarkerDepth(Vector3 point)
        {
            if (Time.unscaledTime >= markerStableAt) return rendering.ProbeDepth(point);
            markerCheckPending = true;
            return ReferenceDepth.Unavailable;
        }

        void Fail(Exception error)
        {
            Issue = error.Message;
            log?.Invoke("Reference target unavailable · " + error.Message);
            Dispose();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            plateEditor?.Dispose();
            plateEditor = null;
            host.SetActive(false);
            rendering.Dispose();
            overlay?.Dispose();
            overlay = null;
            diagnostics?.ReferenceClosing(this);
            try { model.RequestCancellation(); }
            catch (Exception error) { log?.Invoke("Reference target cancellation failed · " + error.Message); }
            finally { draining = Drain(assigningWork); }
        }

        async Task Drain(bool deferUntilAssigned)
        {
            // Only a reentrant close during assignment needs to defer reading the work field.
            if (deferUntilAssigned) await Task.Yield();
            try
            {
                if (!quitting)
                {
                    try
                    {
                        if (model.RetireBeforeModelCreation())
                            unload = OwnedPhysicsSceneRelease.Release(scene);
                    }
                    catch (Exception error)
                    {
                        // An early retirement failure must still drain the model and retry normal scene release.
                        log?.Invoke("Reference target early retirement failed · " + error.Message);
                    }
                }
                if (work != null) await work;
                geometry?.Dispose();
                geometry = null;
                try { await model.Close(); }
                catch (Exception error)
                {
                    Issue = error.Message;
                    log?.Invoke("Reference target cleanup failed · " + error.Message);
                }
                if (!quitting && unload == null && scene.IsValid() && scene.isLoaded)
                    unload = OwnedPhysicsSceneRelease.Release(scene);
                if (unload != null && !unload.isDone)
                {
                    var done = new TaskCompletionSource<bool>();
                    unload.completed += _ => done.TrySetResult(true);
                    await done.Task;
                }
            }
            catch (Exception error) { log?.Invoke("Reference target cleanup failed · " + error.Message); }
            finally
            {
                Application.quitting -= Quit;
                diagnostics?.ReferenceDrained(this);
            }
        }

        void Quit()
        {
            quitting = true;
            rendering.Dispose();
            overlay?.Dispose();
            overlay = null;
            model.Quit();
        }
    }
}
