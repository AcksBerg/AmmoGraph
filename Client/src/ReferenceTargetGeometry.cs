using System;
using System.Collections.Generic;
using System.Linq;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceTargetGeometry : IDisposable
    {
        const int PickLayer = 2;
        const float MatrixTolerance = .001f;
        // A circumscribed octagon bounds the entire yaw orbit between its vertices.
        const float OrbitCorner = .4142135624f;
        static readonly Vector2[] OrbitOffsets =
        {
            new Vector2(1, OrbitCorner), new Vector2(OrbitCorner, 1), new Vector2(-OrbitCorner, 1), new Vector2(-1, OrbitCorner),
            new Vector2(-1, -OrbitCorner), new Vector2(-OrbitCorner, -1), new Vector2(OrbitCorner, -1), new Vector2(1, -OrbitCorner)
        };
        readonly MenuPlayerPoser poser;
        readonly PhysicsScene physics;
        readonly GameObject visualRoot;
        GameObject nativeRoot;
        readonly Dictionary<Transform, Matrix4x4> bones = new Dictionary<Transform, Matrix4x4>();
        Dictionary<Collider, Shape> shapes = new Dictionary<Collider, Shape>();
        readonly Dictionary<Collider, ReferenceSurface> surfaces = new Dictionary<Collider, ReferenceSurface>();
        readonly List<(Renderer Renderer, Bounds Bounds)> framingMeshes = new List<(Renderer, Bounds)>();
        readonly List<(Collider Collider, Vector3 Center, Vector3 WorldCenter, Rect Orbit)> framingAnchors =
            new List<(Collider, Vector3, Vector3, Rect)>();
        readonly List<Renderer> unknown = new List<Renderer>();
        readonly List<Mesh> baked = new List<Mesh>();
        readonly RaycastHit[] hits = new RaycastHit[128];
        Matrix4x4 framingProjection;
        Quaternion framingTilt;
        Vector3[] framingVertices;
        Vector3 framingPivot;
        Rect rotationBounds;
        bool hasRotationBounds;
        internal Vector3 AxisOffset { get; private set; }
        internal int BoneCount => bones.Count;
        internal int ShapeCount => shapes.Count;
        internal int SurfaceCount => surfaces.Count;
        internal int BakedMeshCount => baked.Count;
        internal NativeHitZoneCatalog Catalog { get; private set; }

        internal ReferenceTargetGeometry(MenuPlayerPoser poser, NativeHitZoneCatalog catalog)
        {
            this.poser = poser;
            Catalog = catalog;
            physics = poser.gameObject.scene.GetPhysicsScene();
            if (!physics.IsValid() || physics.Equals(Physics.defaultPhysicsScene) ||
                (BallisticsCalculatorConstants.HitMask & (1 << PickLayer)) != 0)
                throw new NotSupportedException("The reference pose requires a separate local query scene");
            nativeRoot = Node("Reference native primitives", poser.transform);
            visualRoot = Node("Reference visible mesh queries", poser.transform);
            try { Bind(); RefreshMeshes(); }
            catch { Dispose(); throw; }
        }

        GameObject Node(string name, Transform parent)
        {
            var value = new GameObject(name);
            SceneManager.MoveGameObjectToScene(value, poser.gameObject.scene);
            value.transform.SetParent(parent, false);
            return value;
        }

        void Bind()
        {
            using (var asset = new NativeColliderPrefab("playersuperior"))
            {
                var source = Rig(asset.Prefab.transform);
                var menu = Rig(poser.transform);
                var registered = new HashSet<Transform>(poser.GetComponent<EFT.PlayerBody>().SkeletonRootJoint.Bones.Values) { menu[""] };
                foreach (var pair in source)
                    if (menu.TryGetValue(pair.Key, out var bone) && registered.Contains(bone))
                        bones.Add(bone, pair.Value.localToWorldMatrix);
                AxisOffset = source[""].position;
                var mapped = new HashSet<Transform>(source.Where(pair => menu.TryGetValue(pair.Key, out var bone) && bones.ContainsKey(bone))
                    .Select(pair => pair.Value));
                var clones = new Dictionary<Transform, Transform>();
                foreach (var native in asset.Bodies)
                {
                    var original = NativeColliderPrefab.ShapeOf(native);
                    var anchor = original.transform;
                    while (anchor != null && !mapped.Contains(anchor)) anchor = anchor.parent;
                    if (anchor == null || anchor == source[""] && anchor != original.transform)
                        throw new NotSupportedException("A native collider has no verified anatomical anchor");
                    var clone = asset.CloneCollider(native, nativeRoot.transform, clones);
                    if (MatrixError(poser.transform.worldToLocalMatrix * clone.transform.localToWorldMatrix,
                        original.transform.localToWorldMatrix) > MatrixTolerance)
                        throw new NotSupportedException("An authored primitive matrix changed during binding");
                    shapes.Add(clone, new Shape(native, original.transform, asset.Prefab.transform));
                }
            }
            if (BoneCount != 76 || ShapeCount != 39 || shapes.Values.Select(shape => shape.Identity).Distinct().Count() != 39)
                throw new NotSupportedException("The installed reference rig differs from the verified binding");
            if (Catalog.EffectiveRevision != null || Catalog.HasCompoundGeometry) ReplaceCatalog(Catalog);
            foreach (var animator in poser.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var behaviour in poser.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) continue;
                string type = behaviour.GetType().FullName;
                if (behaviour == poser || type.StartsWith("RootMotion.", StringComparison.Ordinal) || type == "TwistRelax" || type == "HandPoser")
                    behaviour.enabled = false;
            }
            foreach (var bone in bones.OrderBy(pair => NativeHitZoneCatalog.RigPath(pair.Key, poser.transform).Length))
            {
                var local = bone.Key.parent.worldToLocalMatrix * poser.transform.localToWorldMatrix * bone.Value;
                bone.Key.localPosition = local.GetColumn(3);
                bone.Key.localRotation = local.rotation;
                bone.Key.localScale = local.lossyScale;
            }
            VerifyPose();
        }

        internal void ReplaceCatalog(NativeHitZoneCatalog catalog)
        {
            var replacement = Node("Reference native primitives", poser.transform);
            replacement.SetActive(false);
            var staged = new Dictionary<Collider, Shape>();
            try
            {
                catalog.BuildReference(replacement.transform, (collider, zone, identity) => staged.Add(collider, new Shape(zone, identity)));
                if (staged.Count < 39 || staged.Values.Select(shape => shape.Identity).Distinct().Count() != staged.Count)
                    throw new NotSupportedException("The effective reference collider inventory cannot be bound");
            }
            catch
            {
                Object.Destroy(replacement);
                throw;
            }
            nativeRoot.SetActive(false);
            Object.Destroy(nativeRoot);
            nativeRoot = replacement;
            shapes = staged;
            Catalog = catalog;
            framingAnchors.Clear();
            hasRotationBounds = false;
            nativeRoot.SetActive(true);
        }

        static Dictionary<string, Transform> Rig(Transform parent)
        {
            var root = parent.GetComponentsInChildren<Transform>(true).Single(node => node.name == "Root_Joint");
            return root.GetComponentsInChildren<Transform>(true).GroupBy(node => NativeHitZoneCatalog.RigPath(node, root))
                .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        }

        static float MatrixError(Matrix4x4 first, Matrix4x4 second)
        {
            float error = 0;
            for (int i = 0; i < 16; i++) error = Mathf.Max(error, Mathf.Abs(first[i] - second[i]));
            return error;
        }

        void VerifyPose()
        {
            var worldToActor = poser.transform.worldToLocalMatrix;
            if (bones.Any(pair => MatrixError(worldToActor * pair.Key.localToWorldMatrix, pair.Value) > MatrixTolerance))
                throw new NotSupportedException("The frozen reference pose drifted");
        }

        internal void RefreshMeshes()
        {
            ClearMeshes();
            var ignored = new HashSet<Renderer>();
            foreach (var group in poser.GetComponentsInChildren<LODGroup>().Where(group => group.enabled))
            {
                var levels = group.GetLODs();
                if (levels.Length == 0) continue;
                group.ForceLOD(0);
                ignored.UnionWith(levels.Skip(1).SelectMany(level => level.renderers).Except(levels[0].renderers));
            }
            foreach (var renderer in poser.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer.enabled || renderer.forceRenderingOff || ignored.Contains(renderer)) continue;
                Mesh mesh;
                bool hasSourceUvs = true;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    if (skin.sharedMesh == null) continue;
                    mesh = new Mesh();
                    baked.Add(mesh);
                    skin.BakeMesh(mesh);
                }
                else if (renderer is MeshRenderer) mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                else
                {
                    unknown.Add(renderer);
                    framingMeshes.Add((renderer, renderer.localBounds));
                    continue;
                }
                if (mesh == null) continue;
                framingMeshes.Add((renderer, mesh.bounds));
                if (!mesh.isReadable)
                {
                    mesh = ReferenceSurface.CanRecoverRigid(renderer, bones) ? ReferenceGpuMesh.CopyPositions(mesh) : null;
                    if (mesh == null) { unknown.Add(renderer); continue; }
                    baked.Add(mesh);
                    hasSourceUvs = false;
                }
                var node = Node(renderer.name, visualRoot.transform);
                node.layer = PickLayer;
                node.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
                node.transform.localScale = renderer.transform.lossyScale;
                var proxy = node.AddComponent<MeshCollider>();
                proxy.sharedMesh = mesh;
                surfaces.Add(proxy, new ReferenceSurface(renderer, mesh, bones, hasSourceUvs));
            }
        }

        IEnumerable<Vector3> FrameCorners()
        {
            foreach (var mesh in framingMeshes)
            {
                if (mesh.Renderer == null || !mesh.Renderer.enabled || mesh.Renderer.forceRenderingOff ||
                    !mesh.Renderer.gameObject.activeInHierarchy) continue;
                var matrix = mesh.Renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var direction = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    var local = mesh.Bounds.center + Vector3.Scale(mesh.Bounds.extents, direction);
                    yield return matrix.MultiplyPoint3x4(local);
                }
            }
        }

        static Rect ProjectBounds(Camera camera, IEnumerable<Vector3> vertices)
        {
            var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var vertex in vertices)
            {
                var point = camera.WorldToViewportPoint(vertex);
                if (point.z <= camera.nearClipPlane) return default;
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
            return minimum.x <= maximum.x ? Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y) : default;
        }

        internal bool TryFrameBounds(Camera camera, out Rect bounds)
        {
            bounds = ProjectBounds(camera, FrameCorners());
            return bounds.width > 0 && bounds.height > 0;
        }

        static IEnumerable<Vector3> Orbit(Vector3 vertex, Vector3 pivot)
        {
            float radius = new Vector2(vertex.x - pivot.x, vertex.z - pivot.z).magnitude;
            foreach (var offset in OrbitOffsets)
                yield return new Vector3(pivot.x + offset.x * radius, vertex.y, pivot.z + offset.y * radius);
        }

        internal bool TryRotationBounds(Camera camera, Quaternion tilt, Vector3 viewPivot, out Rect bounds)
        {
            // Construct the yaw envelope in the upright pose, even when equipment was rebuilt while tilted.
            // Project that same envelope through the current tilt to keep framing independent of yaw.
            var inverseTilt = Quaternion.Inverse(tilt);
            Func<Vector3, Vector3> upright = point => viewPivot + inverseTilt * (point - viewPivot);
            Func<Vector3, Vector3> tilted = point => viewPivot + tilt * (point - viewPivot);
            if (framingVertices == null)
            {
                framingPivot = upright(poser.transform.TransformPoint(AxisOffset));
                framingVertices = FrameCorners().SelectMany(vertex => Orbit(upright(vertex), framingPivot)).ToArray();
            }
            if (framingAnchors.Count == 0)
            {
                foreach (var pair in shapes)
                {
                    if (pair.Value.Plate != 0) continue;
                    var collider = pair.Key;
                    Vector3 center = collider is BoxCollider box ? box.center : collider is CapsuleCollider capsule ? capsule.center :
                        collider is SphereCollider sphere ? sphere.center : Vector3.zero;
                    framingAnchors.Add((collider, center, upright(collider.transform.TransformPoint(center)), default));
                }
            }
            if (!hasRotationBounds || framingProjection != camera.projectionMatrix || !framingTilt.Equals(tilt))
            {
                rotationBounds = ProjectBounds(camera, framingVertices.Select(tilted));
                for (int i = 0; i < framingAnchors.Count; i++)
                {
                    var anchor = framingAnchors[i];
                    anchor.Orbit = ProjectBounds(camera, Orbit(anchor.WorldCenter, framingPivot).Select(tilted));
                    framingAnchors[i] = anchor;
                }
                framingProjection = camera.projectionMatrix;
                framingTilt = tilt;
                hasRotationBounds = true;
            }
            bounds = rotationBounds;
            return bounds.width > 0 && bounds.height > 0;
        }

        internal Vector2 KeepBodyInView(Camera camera, Rect viewport, Rect limits, float scale, Vector2 requested)
        {
            var closest = requested;
            float nearestY = float.PositiveInfinity, nearestX = float.PositiveInfinity;
            foreach (var anchor in framingAnchors)
            {
                // Use the entire orbit vertically. Horizontal correction can still expose a limb in its current view.
                float minY = Mathf.Max(limits.yMin, viewport.yMin - (.5f + (anchor.Orbit.yMin - .5f) * scale));
                float maxY = Mathf.Min(limits.yMax, viewport.yMax - (.5f + (anchor.Orbit.yMax - .5f) * scale));
                if (minY > maxY) continue;
                float y = Mathf.Clamp(requested.y, minY, maxY);
                float vertical = Mathf.Abs(y - requested.y);
                if (vertical > nearestY) continue;
                float x = camera.WorldToViewportPoint(anchor.Collider.transform.TransformPoint(anchor.Center)).x;
                x = .5f + (x - .5f) * scale;
                float minX = Mathf.Clamp(viewport.xMin - x, limits.xMin, limits.xMax);
                float maxX = Mathf.Clamp(viewport.xMax - x, limits.xMin, limits.xMax);
                x = Mathf.Clamp(requested.x, minX, maxX);
                float horizontal = Mathf.Abs(x - requested.x);
                if (vertical == 0 && horizontal == 0) return requested;
                if (vertical == nearestY && horizontal >= nearestX) continue;
                closest = new Vector2(x, y);
                nearestY = vertical;
                nearestX = horizontal;
            }
            return closest;
        }

        internal PreciseTargetSelection Pick(Ray ray, InventoryEquipment equipment, string revision, out string zone, ReferencePickReport report = null, Func<Vector3, ReferenceDepth> depth = null)
        {
            zone = null;
            VerifyPose();
            ActivatePlates(equipment);
            var ordered = Query(ray, BallisticsCalculatorConstants.HitMask | (1 << PickLayer));
            if (ordered == null)
            {
                if (report != null) report.Reason = ReferencePickReason.QueryCapacity;
                return null;
            }
            var body = ordered.Where(hit => shapes.TryGetValue(hit.collider, out var shape) && shape.Plate == 0)
                .OrderBy(hit => hit.distance).ThenBy(hit => shapes[hit.collider].Identity, StringComparer.Ordinal).FirstOrDefault();
            if (report != null && body.collider != null)
            {
                report.Body = shapes[body.collider].Identity;
                report.BodyDistance = body.distance;
            }
            if (!TryVisible(ray, ordered, out var surface, report, depth)) return null;
            if (body.collider == null || body.distance + .12f < surface.distance || body.distance > surface.distance + .25f)
            {
                if (report != null) report.Reason = body.collider == null ? ReferencePickReason.NoBody : ReferencePickReason.Correspondence;
                return null;
            }
            var otherBody = ordered.FirstOrDefault(hit => hit.collider != body.collider &&
                shapes.TryGetValue(hit.collider, out var other) && other.Plate == 0 &&
                !NativeHitZoneCatalog.SameBody(other.Identity, shapes[body.collider].Identity) &&
                Mathf.Abs(hit.distance - body.distance) < .0005f);
            if (otherBody.collider != null)
            {
                if (report != null)
                {
                    report.Reason = ReferencePickReason.AmbiguousBody;
                    report.OtherBody = shapes[otherBody.collider].Identity;
                }
                return null;
            }
            var confirmed = shapes[body.collider];
            zone = confirmed.Zone;
            return new PreciseTargetSelection(PreciseTargetSelection.CurrentVersion, NativeHitZoneCatalog.Pose, Catalog.GeometryDigest,
                Point(poser.transform.InverseTransformPoint(ray.origin)), Point(poser.transform.InverseTransformDirection(ray.direction).normalized),
                confirmed.Identity, Point(body.collider.transform.InverseTransformPoint(body.point)),
                Point(poser.transform.InverseTransformPoint(surface.point)), revision);
        }

        internal bool CanShow(Camera camera, TargetPoint anchor, out Vector3 viewport, Func<Vector2, Ray> rayForPixel, Func<Vector3, ReferenceDepth> depth = null)
        {
            var point = poser.transform.TransformPoint(new Vector3(anchor.X, anchor.Y, anchor.Z));
            viewport = camera.WorldToViewportPoint(point);
            if (viewport.z <= 0 || viewport.x <= 0 || viewport.x >= 1 || viewport.y <= 0 || viewport.y >= 1) return false;
            var ray = rayForPixel(viewport);
            var ordered = Query(ray, 1 << PickLayer);
            return ordered != null && TryVisible(ray, ordered, out var hit, null, depth) && Vector3.Distance(hit.point, point) <= .006f;
        }

        internal Collider[] EquippedPlateShapes(InventoryEquipment equipment)
        {
            var plates = equipment.GetAllItems().OfType<ArmorPlate>()
                .Select(item => item.GetItemComponent<ArmorComponent>())
                .Where(piece => piece != null && piece.Repairable.Durability > Mathf.Epsilon).ToArray();
            return shapes.Where(pair => pair.Value.Plate != 0 && plates.Any(piece =>
                (piece.ArmorPlateCollidersMask & pair.Value.Plate) == pair.Value.Plate)).Select(pair => pair.Key).ToArray();
        }

        internal Collider[] EquippedIntegratedShapes(InventoryEquipment equipment)
        {
            NativeCoverageLayout.RequireCompatible();
            var armor = NativeProtectionPreview.ReadDetachedArmor(equipment);
            return shapes.Where(pair => pair.Value.Plate == 0 && armor.Any(piece =>
                NativeProtectionPreview.Covers(piece, pair.Value.Collider, 0))).Select(pair => pair.Key).ToArray();
        }

        internal bool PlateVisible(Camera camera, Collider plate)
        {
            if (!plate.enabled || !plate.gameObject.activeInHierarchy) return false;
            var center = plate.bounds.center;
            var ray = new Ray(camera.transform.position, center - camera.transform.position);
            var nativePart = shapes[plate].Part;
            var torso = shapes.Where(pair => pair.Value.Plate == 0 && pair.Value.Part == nativePart)
                .Select(pair => pair.Key.bounds.center).OrderBy(point => (center - point).sqrMagnitude).ToArray();
            if (torso.Length == 0 || Vector3.Dot(Vector3.ProjectOnPlane(center - torso[0], poser.transform.up), -ray.direction) <= 0)
                return false;
            if (!plate.Raycast(ray, out var contact, NativeHitZoneCatalog.PreciseRayLength)) return false;
            // The gear mesh is deliberately not a depth mask here. The first native
            // body intersection limits visibility to plates on the near side.
            foreach (var pair in shapes)
                if (pair.Value.Plate == 0 && pair.Key.Raycast(ray, out _, Mathf.Max(0, contact.distance - .012f)))
                    return false;
            return true;
        }

        internal bool IntegratedVisible(Camera camera, Collider shape)
        {
            var origin = camera.transform.position;
            var ray = new Ray(origin, shape.bounds.center - origin);
            if (!shape.Raycast(ray, out var contact, NativeHitZoneCatalog.PreciseRayLength)) return false;
            float occlusionDistance = contact.distance - .012f;
            return occlusionDistance <= 0 || !shapes.Any(pair => pair.Value.Plate == 0 && pair.Key != shape &&
                !NativeHitZoneCatalog.SameBody(pair.Value.Identity, shapes[shape].Identity) &&
                pair.Key.Raycast(ray, out _, occlusionDistance));
        }

        internal string OutlineIdentity(Collider shape) => NativeHitZoneCatalog.ParentIdentity(shapes[shape].Identity);
        internal void SynchronizeOutlineQueries() => physics.Simulate(1f / 60);

        internal void ActivatePlates(InventoryEquipment equipment)
        {
            var mask = FlightScope.SurvivingPlateMask(equipment.GetAllItems().Select(item => item.GetItemComponent<ArmorComponent>())
                .Where(piece => piece != null));
            foreach (var pair in shapes)
                pair.Key.gameObject.SetActive(pair.Value.Plate == 0 || (mask & pair.Value.Plate) == pair.Value.Plate);
        }

        RaycastHit[] Query(Ray ray, int mask)
        {
            physics.Simulate(1f / 60);
            int count = physics.Raycast(ray.origin, ray.direction, hits, NativeHitZoneCatalog.PreciseRayLength, mask, QueryTriggerInteraction.UseGlobal);
            return count == hits.Length ? null : hits.Take(count).OrderBy(hit => hit.distance).ToArray();
        }

        bool TryVisible(Ray ray, RaycastHit[] ordered, out RaycastHit visible, ReferencePickReport report = null, Func<Vector3, ReferenceDepth> depth = null)
        {
            visible = default;
            if (report != null) report.Reason = ReferencePickReason.NoVisibleMesh;
            bool needsDepth = false;
            int samples = 0;
            foreach (var hit in ordered)
            {
                if (!surfaces.TryGetValue(hit.collider, out var surface)) continue;
                var result = surface.Inspect(hit, out var reason);
                if (result == ReferenceSurfaceHit.Invisible) continue;
                if (report != null)
                {
                    report.Surface = surface;
                    report.Triangle = hit.triangleIndex;
                    report.VisualDistance = hit.distance;
                    report.Reason = reason;
                }
                if (result == ReferenceSurfaceHit.Unavailable) return false;
                if (needsDepth || result == ReferenceSurfaceHit.NeedsDepth)
                {
                    if (report != null) report.Reason = ReferencePickReason.Depth;
                    if (depth == null || ++samples > 3) return false;
                    var match = depth(hit.point);
                    if (report != null) report.Depth = match;
                    if (match == ReferenceDepth.Behind)
                    {
                        needsDepth = true;
                        continue;
                    }
                    if (match != ReferenceDepth.AtSurface) return false;
                }
                var occluder = unknown.FirstOrDefault(renderer => renderer != null && renderer.enabled &&
                    renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff &&
                    renderer.bounds.IntersectRay(ray, out float distance) && distance <= hit.distance);
                if (occluder != null)
                {
                    if (report != null)
                    {
                        report.UnknownRenderer = occluder;
                        report.Reason = ReferencePickReason.UnknownOccluder;
                    }
                    return false;
                }
                visible = hit;
                return true;
            }
            return false;
        }

        void ClearMeshes()
        {
            foreach (Transform child in visualRoot.transform) { child.gameObject.SetActive(false); Object.Destroy(child.gameObject); }
            foreach (var mesh in baked) Object.Destroy(mesh);
            baked.Clear(); surfaces.Clear(); unknown.Clear();
            framingMeshes.Clear();
            framingAnchors.Clear();
            framingVertices = null;
            hasRotationBounds = false;
        }

        public void Dispose()
        {
            ClearMeshes();
            visualRoot.SetActive(false);
            nativeRoot.SetActive(false);
            Object.Destroy(visualRoot);
            Object.Destroy(nativeRoot);
        }

        static TargetPoint Point(Vector3 value) => new TargetPoint(value.x, value.y, value.z);

        readonly struct Shape
        {
            internal readonly string Zone, Identity;
            internal readonly EArmorPlateCollider Plate;
            internal readonly EBodyPartColliderType Collider;
            internal readonly EBodyPart Part;
            internal Shape(BodyPartCollider body, Transform node, Transform root)
            {
                Collider = body.BodyPartColliderType;
                Zone = Collider.ToString();
                Part = body.BodyPartType;
                Plate = (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0;
                Identity = body.BodyPartType + "/" + Zone + "/" + Plate + "/" + NativeHitZoneCatalog.RigPath(node, root) + "/" + body.name;
            }

            internal Shape(HitZone zone, string identity)
            {
                Collider = zone.Collider;
                Zone = Collider.ToString();
                Part = zone.Part;
                Plate = zone.Plate;
                Identity = identity;
            }
        }
    }
}
