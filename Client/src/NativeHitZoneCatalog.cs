using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class NativeHitZoneCatalog
    {
        internal const string Pose = "playersuperior/authored-static/v1";
        internal const float PreciseRayLength = 25f;
        const float BodyPointTolerance = .003f, CoincidentBodies = .0005f;
        const float NativeAheadOfMarker = .12f, NativeBehindMarker = .25f;
        readonly NativeHitShape[] shapes;
        readonly PoseTransform[] transforms;
        internal readonly IReadOnlyList<HitZoneDescriptor> Zones;
        internal string GeometryDigest { get; }
        internal string EffectiveRevision { get; }
        internal bool HasCompoundGeometry => shapes.Any(shape => shape.HasSubshapes);
        internal int FragmentableShapes => shapes.Count(shape => shape.AuthoredFragmentation > float.Epsilon);

        internal NativeHitZoneCatalog(PlateOverhaulLayout layout = null)
        {
            EffectiveRevision = layout?.Revision;
            using (var prefab = new NativeColliderPrefab("playersuperior"))
            {
                var nodes = new List<PoseTransform>();
                var index = new Dictionary<Transform, int>();
                var root = prefab.Prefab.transform;
                Func<Transform, int> capture = node => CaptureTransform(node, root, nodes, index);
                var authored = prefab.Bodies.Select(body => new NativeHitShape(body, root, capture, layout)).ToList();
                if (layout != null)
                {
                    if (authored.Select(shape => shape.Identity).Distinct().Count() != authored.Count)
                        throw PlateOverhaulLayout.Unsupported("The source prefab differs from the verified native rig");
                    var plateBodies = prefab.Prefab.GetComponentInChildren<PlayerBones>(true)?.ArmorPlateColliders ??
                        prefab.Bodies.OfType<ArmorPlateCollider>().ToArray();
                    foreach (var clone in layout.Clones)
                    {
                        var source = plateBodies.FirstOrDefault(plate => plate != null && plate.ArmorPlateColliderType == clone.Item2);
                        if (source == null || !prefab.Bodies.Contains(source) || plateBodies.Any(plate =>
                            plate != null && plate.ArmorPlateColliderType == clone.Item1))
                            throw PlateOverhaulLayout.Unsupported("Cannot bind the native clone anchor for " + clone.Item1);
                        authored.Add(new NativeHitShape(source, root, capture, layout, clone.Item1));
                    }
                    layout.ValidateAnchors(authored.Select(shape => shape.Zone));
                }
                shapes = authored.ToArray();
                transforms = nodes.ToArray();
                string[] identities = shapes.Select(shape => shape.Identity).ToArray();
                if (identities.Distinct(StringComparer.Ordinal).Count() != identities.Length)
                    throw Unavailable("Duplicate authored native hit shape identity");
                var rig = root.GetComponentsInChildren<Transform>(true).Single(node => node.name == "Root_Joint");
                var poseRecords = rig.GetComponentsInChildren<Transform>(true)
                    .Select(node => RigPath(node, rig) + "/" + MatrixKey(node.localToWorldMatrix));
                var records = poseRecords.Concat(shapes.Select(shape => shape.Provenance)).OrderBy(value => value, StringComparer.Ordinal);
                GeometryDigest = PreciseTargetSelection.Digest(typeof(EFT.Profile).Assembly.ManifestModule.ModuleVersionId + "/" +
                    root.name + (layout == null ? "" : "/" + layout.Revision) + "\n" + string.Join("\n", records));
            }

            var zones = shapes.Where(shape => shape.Zone.Plate == 0)
                .GroupBy(shape => shape.Zone.Collider.ToString(), StringComparer.Ordinal)
                .Select(group =>
                {
                    var first = group.First().Zone;
                    if (group.Any(shape => shape.Zone.Part != first.Part))
                        throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                            "The reference pose has ambiguous health parts for " + group.Key);
                    var plates = shapes.Where(shape => shape.Zone.Plate != 0 && shape.Zone.Part == first.Part)
                        .Select(shape => shape.Zone.Plate.ToString()).Distinct();
                    return new HitZoneDescriptor(group.Key, first.Part.ToString(), group.Key, plates);
                });
            Zones = SimulationRequest.Freeze(zones);
        }

        static int CaptureTransform(Transform node, Transform root, List<PoseTransform> nodes, Dictionary<Transform, int> index)
        {
            if (node == null)
                throw new InvalidOperationException("Collider outside the reference prefab");
            if (index.TryGetValue(node, out int existing))
                return existing;
            int parent = node == root ? -1 : CaptureTransform(node.parent, root, nodes, index);
            int id = nodes.Count;
            nodes.Add(new PoseTransform(node, parent));
            index.Add(node, id);
            return id;
        }

        internal static string RigPath(Transform node, Transform root)
        {
            if (node == root) return "";
            if (node == null) throw Unavailable("Shape is outside the authoritative rig");
            return RigPath(node.parent, root) + "/" + node.name.Length.ToString(CultureInfo.InvariantCulture) + ":" + node.name;
        }

        internal static string MatrixKey(Matrix4x4 matrix) => string.Join(",", Enumerable.Range(0, 16)
            .Select(index => NumberKey(matrix[index])));

        internal static string NumberKey(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        internal void Build(FlightMagazine flight) => Build(flight.GeometryRoot, flight.AddBody, flight.RegisterShape, flight.RegisterSubshape);

        internal void Build(Transform geometry, Func<Collider, HitZone, BodyPartCollider> createBody,
            Action<BodyPartCollider, string> register = null,
            Action<Collider, BodyPartCollider, string> registerSubshape = null)
        {
            geometry.position = FlightMagazine.Origin;
            var nodes = BuildTransforms(geometry);
            foreach (var shape in shapes)
            {
                var main = shape.CreatePrimitive(nodes);
                var body = createBody(main, shape.Zone);
                shape.Configure(body);
                register?.Invoke(body, shape.Identity);
                foreach (var item in shape.CreateSubshapes(main))
                    registerSubshape?.Invoke(item.Collider, body, item.Identity);
            }
        }

        internal void BuildReference(Transform geometry, Action<Collider, HitZone, string> register)
        {
            var nodes = BuildTransforms(geometry);
            foreach (var shape in shapes)
            {
                var main = shape.CreatePrimitive(nodes);
                if (main.enabled) register(main, shape.Zone, shape.Identity);
                foreach (var item in shape.CreateSubshapes(main)) register(item.Collider, shape.Zone, item.Identity);
            }
        }

        Transform[] BuildTransforms(Transform geometry)
        {
            var nodes = new Transform[transforms.Length];
            for (int index = 0; index < nodes.Length; index++)
            {
                var node = transforms[index];
                nodes[index] = node.Build(node.Parent < 0 ? geometry : nodes[node.Parent]);
            }
            return nodes;
        }

        internal void RequirePreciseTarget(SimulationRequest request)
        {
            var selection = request.PreciseTarget;
            if (request.TargetKind != TargetSelectionKind.Precise || !request.TargetWellFormed ||
                selection.Pose != Pose || selection.GeometryDigest != GeometryDigest || !request.TargetMatchesEquipment ||
                !shapes.Any(shape => shape.Zone.Plate == 0 && shape.ContainsIdentity(selection.FirstBodyShape) &&
                    shape.Zone.Collider.ToString() == request.HitZone))
                throw Unavailable("The confirmed point is incompatible with the loaded pose, shape or equipment. Select a new point.");
        }

        internal AimLine ResolvePrecise(PhysicsScene physics, IReadOnlyDictionary<Collider, string> identities, SimulationRequest request)
        {
            RequirePreciseTarget(request);
            var selection = request.PreciseTarget;
            var aim = new AimLine(FlightMagazine.Origin + ToVector(selection.RayOrigin), ToVector(selection.RayDirection));
            var hits = new RaycastHit[48];
            int count = physics.Raycast(aim.Origin, aim.Direction, hits, PreciseRayLength,
                EFT.Ballistics.BallisticsCalculatorConstants.HitMask, QueryTriggerInteraction.UseGlobal);
            if (count == hits.Length)
                throw Unavailable("The precise ray reached the native hit-buffer bound");
            var bodies = hits.Take(count).Where(hit => identities.ContainsKey(hit.collider) &&
                !(ResolveBody(hit.collider) is ArmorPlateCollider)).OrderBy(hit => hit.distance)
                .ThenBy(hit => identities[hit.collider], StringComparer.Ordinal).ToArray();
            if (bodies.Length == 0 || identities[bodies[0].collider] != selection.FirstBodyShape ||
                bodies.Skip(1).Any(hit => hit.distance - bodies[0].distance < CoincidentBodies &&
                    !SameBody(identities[hit.collider], identities[bodies[0].collider])) ||
                Vector3.Distance(bodies[0].collider.transform.InverseTransformPoint(bodies[0].point),
                    ToVector(selection.BodyLocalPoint)) > BodyPointTolerance)
                throw Unavailable("The precise ray no longer confirms its original native body intersection");
            var anchor = ToVector(selection.MarkerAnchor) - ToVector(selection.RayOrigin);
            float alongRay = Vector3.Dot(anchor, aim.Direction);
            if (alongRay <= 0 || alongRay > PreciseRayLength ||
                (anchor - aim.Direction * alongRay).sqrMagnitude > BodyPointTolerance * BodyPointTolerance ||
                bodies[0].distance + NativeAheadOfMarker < alongRay || bodies[0].distance > alongRay + NativeBehindMarker)
                throw Unavailable("The visual marker is inconsistent with the confirmed native ray");
            return aim;
        }

        static Vector3 ToVector(TargetPoint point) => new Vector3(point.X, point.Y, point.Z);
        internal static bool SameBody(string left, string right) => ParentIdentity(left) == ParentIdentity(right);
        internal static string ParentIdentity(string identity)
        {
            int component = identity.LastIndexOf("/effective:", StringComparison.Ordinal);
            return component < 0 ? identity : identity.Substring(0, component);
        }
        internal static BodyPartCollider ResolveBody(Collider shape) => shape.GetComponent<BodyPartCollider>() ??
            shape.transform.parent?.GetComponent<BodyPartCollider>();
        static UnsupportedBallisticsException Unavailable(string reason) =>
            new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, reason);

        internal AimLine Resolve(PhysicsScene physics, IEnumerable<BodyPartCollider> colliders, string selected, ImpactApproach approach)
        {
            var bodies = colliders.Where(body => !(body is ArmorPlateCollider) &&
                body.BodyPartColliderType.ToString() == selected)
                .SelectMany(body => body.GetComponents<Collider>()).Where(shape => shape.enabled).ToArray();
            var outward = ApproachVector(approach);
            var reference = approach == ImpactApproach.Above ? Vector3.forward : Vector3.up;
            var sideways = Vector3.Cross(outward, reference).normalized;
            var up = Vector3.Cross(sideways, outward);
            var hits = new RaycastHit[48];
            // Prefer a central line, then small in-plane offsets. Keep the requested approach
            // and let the local physics scene determine what actually precedes the body.
            foreach (var shape in bodies)
            foreach (float x in new[] { 0f, -0.02f, 0.02f, -0.05f, 0.05f, -0.08f, 0.08f })
            foreach (float y in new[] { 0f, -0.02f, 0.02f, -0.05f, 0.05f, -0.08f, 0.08f })
            {
                var origin = shape.bounds.center + sideways * x + up * y + outward * 0.65f;
                int count = physics.Raycast(origin, -outward, hits, 1.3f,
                    EFT.Ballistics.BallisticsCalculatorConstants.HitMask, QueryTriggerInteraction.UseGlobal);
                if (count == hits.Length)
                    continue;
                var firstBody = hits.Take(count).OrderBy(hit => hit.distance)
                    .FirstOrDefault(hit => ResolveBody(hit.collider) is BodyPartCollider body && !(body is ArmorPlateCollider));
                if (firstBody.collider != shape)
                    continue;
                return new AimLine(origin, -outward);
            }
            throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                "No unobstructed native body ray for " + selected + " from " + approach + " in " + Pose);
        }

        internal Vector3[][] ShapeSamples()
        {
            var matrices = new Matrix4x4[transforms.Length];
            for (int i = 0; i < matrices.Length; i++)
                matrices[i] = transforms[i].Parent < 0 ? transforms[i].Matrix : matrices[transforms[i].Parent] * transforms[i].Matrix;
            return shapes.Where(shape => shape.Zone.Plate == 0).Select(shape => shape.Sample(matrices)).ToArray();
        }

        internal string[] BodyShapeZones() => shapes.Where(shape => shape.Zone.Plate == 0)
            .Select(shape => shape.Zone.Collider.ToString()).ToArray();

        internal static Vector3 ApproachVector(ImpactApproach approach)
        {
            switch (approach)
            {
                case ImpactApproach.Front: return Vector3.forward;
                case ImpactApproach.Rear: return Vector3.back;
                case ImpactApproach.Left: return Vector3.left;
                case ImpactApproach.Right: return Vector3.right;
                case ImpactApproach.Above: return Vector3.up;
                default: throw new ArgumentOutOfRangeException(nameof(approach));
            }
        }
    }

    internal sealed class NativeHitShape
    {
        enum Primitive { Box, Sphere, Capsule }
        internal readonly HitZone Zone;
        internal string Identity { get; }
        internal string Provenance { get; }
        readonly string name;
        readonly Primitive primitive;
        readonly Vector3 center, size;
        readonly float radius, height, contactOffset;
        readonly int capsuleAxis;
        readonly bool trigger;
        readonly int transform;
        readonly PlateOverhaulLayout.Rule rule;
        readonly AuthoredBox[] vanillaChildren;
        readonly float penetration, penetrationChance, fragmentation, ricochet, deviation, deviationChance;
        internal float AuthoredFragmentation => fragmentation;
        internal bool HasSubshapes => vanillaChildren?.Length > 0 || rule?.Boxes.Length > 0;

        internal Vector3[] Sample(Matrix4x4[] matrices)
        {
            var matrix = matrices[transform];
            var points = new List<Vector3>();
            if (rule?.Boxes.Length > 0 && Zone.Plate == 0)
            {
                foreach (var box in rule.Boxes)
                    for (int i = 0; i < 8; i++)
                        points.Add(matrix.MultiplyPoint3x4(box.Position + Vector3.Scale(box.Size, new Vector3(
                            (i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f, (i & 4) == 0 ? -.5f : .5f))));
                return points.ToArray();
            }
            if (primitive == Primitive.Box)
            {
                for (int i = 0; i < 8; i++)
                    points.Add(matrix.MultiplyPoint3x4(center + Vector3.Scale(size, new Vector3(
                        (i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f, (i & 4) == 0 ? -.5f : .5f))));
                return points.ToArray();
            }
            var axis = capsuleAxis == 0 ? Vector3.right : capsuleAxis == 1 ? Vector3.up : Vector3.forward;
            float length = primitive == Primitive.Capsule ? Mathf.Max(0, height / 2 - radius) : 0;
            for (int ring = 0; ring <= 8; ring++)
            for (int longitude = 0; longitude < 16; longitude++)
            {
                float altitude = Mathf.PI * ring / 8;
                float azimuth = Mathf.PI * 2 * longitude / 16;
                var normal = new Vector3(Mathf.Sin(altitude) * Mathf.Cos(azimuth), Mathf.Cos(altitude),
                    Mathf.Sin(altitude) * Mathf.Sin(azimuth));
                points.Add(matrix.MultiplyPoint3x4(center + normal * radius + axis * (Vector3.Dot(normal, axis) < 0 ? -length : length)));
            }
            return points.ToArray();
        }

        internal NativeHitShape(BodyPartCollider body, Transform root, Func<Transform, int> captureTransform,
            PlateOverhaulLayout layout = null, EArmorPlateCollider? customPlate = null)
        {
            var collider = NativeColliderPrefab.ShapeOf(body);
            if (collider == null)
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Missing shape for " + body.name);
            name = customPlate?.ToString() ?? body.name;
            Zone = new HitZone(body.BodyPartType, body.BodyPartColliderType, customPlate ?? (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0);
            rule = layout?.For(Zone);
            if (Zone.Plate != 0 && rule?.RemoveVanillaChildren != true)
            {
                if (body.transform != collider.transform)
                    throw PlateOverhaulLayout.Unsupported("The source ballistic component and main plate collider have different anchors");
                // In the pool's authored asset these direct boxes can have enabled=false.
                // The normal native player checkout enables them along with the main plate.
                var authored = body.transform.Cast<Transform>().Where(child => child.gameObject.activeSelf)
                    .SelectMany(child => child.GetComponents<Collider>()).ToArray();
                if (authored.Any(child => !(child is BoxCollider) || child.GetComponent<BaseBallistic>() != null))
                    throw PlateOverhaulLayout.Unsupported("A retained native plate child differs from the verified box layout");
                vanillaChildren = authored.Cast<BoxCollider>().Select(child => new AuthoredBox(child)).ToArray();
            }
            if (collider is BoxCollider box)
            {
                primitive = Primitive.Box;
                center = box.center;
                size = box.size;
            }
            else if (collider is SphereCollider sphere)
            {
                primitive = Primitive.Sphere;
                center = sphere.center;
                radius = sphere.radius;
            }
            else if (collider is CapsuleCollider capsule)
            {
                primitive = Primitive.Capsule;
                center = capsule.center;
                radius = capsule.radius;
                height = capsule.height;
                capsuleAxis = capsule.direction;
            }
            else
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                    "Unsupported serialized collider on " + name);

            transform = captureTransform(collider.transform);
            contactOffset = collider.contactOffset;
            trigger = collider.isTrigger;
            penetration = body.PenetrationLevel;
            penetrationChance = body.PenetrationChance;
            fragmentation = body.FragmentationChance;
            ricochet = body.RicochetChance;
            deviation = body.TrajectoryDeviation;
            deviationChance = body.TrajectoryDeviationChance;
            Identity = Zone.Part + "/" + Zone.Collider + "/" + Zone.Plate + "/" +
                NativeHitZoneCatalog.RigPath(collider.transform, root) + "/" + name;
            var parameters = new[] { center.x, center.y, center.z, size.x, size.y, size.z, radius, height, capsuleAxis,
                contactOffset, penetration, penetrationChance, fragmentation, ricochet, deviation, deviationChance };
            Provenance = Identity + "/" + primitive + "/" + string.Join(",", parameters.Select(NativeHitZoneCatalog.NumberKey)) +
                "/" + NativeHitZoneCatalog.MatrixKey(collider.transform.localToWorldMatrix) +
                "/" + trigger + "/" + collider.enabled + "/" + collider.gameObject.activeSelf;
            if (vanillaChildren?.Length > 0)
                Provenance += "/" + string.Join("/", vanillaChildren.Select(child => NativeHitZoneCatalog.MatrixKey(
                    Matrix4x4.TRS(child.Position, child.Rotation, child.Scale)) + "/" + VectorKey(child.Center) +
                    "/" + VectorKey(child.Size) + "/" + child.Trigger));
        }

        static string VectorKey(Vector3 value) => string.Join(",", new[] { value.x, value.y, value.z }.Select(NativeHitZoneCatalog.NumberKey));

        internal bool ContainsIdentity(string identity)
        {
            int replaced = rule?.Boxes.Length ?? 0;
            if (identity == Identity) return replaced == 0;
            string prefix = Identity + "/effective:";
            return identity.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(identity.Substring(prefix.Length), out int index) && index >= 0 &&
                index < replaced + (vanillaChildren?.Length ?? 0);
        }

        internal Collider CreatePrimitive(Transform[] transforms)
        {
            var node = new GameObject(name) { layer = LayerMask.NameToLayer("HitCollider") };
            node.transform.SetParent(transforms[transform], false);
            Collider collider;
            if (primitive == Primitive.Box)
            {
                var shape = node.AddComponent<BoxCollider>();
                shape.center = center;
                shape.size = size;
                collider = shape;
            }
            else if (primitive == Primitive.Sphere)
            {
                var shape = node.AddComponent<SphereCollider>();
                shape.center = center;
                shape.radius = radius;
                collider = shape;
            }
            else
            {
                var shape = node.AddComponent<CapsuleCollider>();
                shape.center = center;
                shape.radius = radius;
                shape.height = height;
                shape.direction = capsuleAxis;
                collider = shape;
            }

            collider.contactOffset = contactOffset;
            collider.isTrigger = trigger;
            collider.enabled = !(rule?.Boxes.Length > 0);
            return collider;
        }

        internal void Configure(BodyPartCollider body)
        {
            body.FragmentationChance = fragmentation;
            body.RicochetChance = ricochet;
            body.TrajectoryDeviation = deviation;
            body.TrajectoryDeviationChance = deviationChance;
            if (Zone.Plate != 0)
            {
                body.PenetrationLevel = penetration;
                body.PenetrationChance = penetrationChance;
            }
        }

        internal IEnumerable<(Collider Collider, string Identity)> CreateSubshapes(Collider main)
        {
            int index = 0;
            if (vanillaChildren != null)
                foreach (var child in vanillaChildren)
                {
                    var node = Child(main.transform, child.Position, child.Rotation, child.Scale);
                    var collider = node.AddComponent<BoxCollider>();
                    collider.center = child.Center;
                    collider.size = child.Size;
                    collider.isTrigger = child.Trigger;
                    yield return (collider, Identity + "/effective:" + index++);
                }
            if (rule == null) yield break;
            foreach (var box in rule.Boxes)
            {
                var node = Zone.Plate == 0 ? main.gameObject :
                    Child(main.transform, box.Position, Quaternion.Euler(box.Angles), Vector3.one);
                var collider = node.AddComponent<BoxCollider>();
                collider.center = Zone.Plate == 0 ? box.Position : Vector3.zero;
                collider.size = box.Size;
                collider.isTrigger = main.isTrigger;
                yield return (collider, Identity + "/effective:" + index++);
            }
        }

        static GameObject Child(Transform parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var node = new GameObject("Effective hit shape") { layer = parent.gameObject.layer };
            node.transform.SetParent(parent, false);
            node.transform.localPosition = position;
            node.transform.localRotation = rotation;
            node.transform.localScale = scale;
            return node;
        }

        readonly struct AuthoredBox
        {
            internal readonly Vector3 Position, Scale, Center, Size;
            internal readonly Quaternion Rotation;
            internal readonly bool Trigger;

            internal AuthoredBox(BoxCollider collider)
            {
                Position = collider.transform.localPosition;
                Rotation = collider.transform.localRotation;
                Scale = collider.transform.localScale;
                Center = collider.center;
                Size = collider.size;
                Trigger = collider.isTrigger;
            }
        }
    }

    internal readonly struct PoseTransform
    {
        internal readonly int Parent;
        readonly string name;
        readonly Vector3 position, scale;
        readonly Quaternion rotation;
        internal Matrix4x4 Matrix => Matrix4x4.TRS(position, rotation, scale);

        internal PoseTransform(Transform source, int parent)
        {
            Parent = parent;
            name = source.name;
            position = source.localPosition;
            scale = source.localScale;
            rotation = source.localRotation;
        }

        internal Transform Build(Transform parent)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = rotation;
            child.localScale = scale;
            return child;
        }
    }

    internal readonly struct AimLine
    {
        internal readonly Vector3 Origin, Direction;

        internal AimLine(Vector3 origin, Vector3 direction)
        {
            Origin = origin;
            Direction = direction;
        }
    }
}
