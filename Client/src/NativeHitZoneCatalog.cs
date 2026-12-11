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
        internal int FragmentableShapes => shapes.Count(shape => shape.AuthoredFragmentation > float.Epsilon);

        internal NativeHitZoneCatalog()
        {
            using (var prefab = new NativeColliderPrefab("playersuperior"))
            {
                var nodes = new List<PoseTransform>();
                var index = new Dictionary<Transform, int>();
                var root = prefab.Prefab.transform;
                shapes = prefab.Bodies.Select(body => new NativeHitShape(body, root,
                    node => CaptureTransform(node, root, nodes, index))).ToArray();
                transforms = nodes.ToArray();
                string[] identities = shapes.Select(shape => shape.Identity).ToArray();
                if (identities.Distinct(StringComparer.Ordinal).Count() != identities.Length)
                    throw Unavailable("Duplicate authored native hit shape identity");
                var rig = root.GetComponentsInChildren<Transform>(true).Single(node => node.name == "Root_Joint");
                var poseRecords = rig.GetComponentsInChildren<Transform>(true)
                    .Select(node => RigPath(node, rig) + "/" + MatrixKey(node.localToWorldMatrix));
                var records = poseRecords.Concat(shapes.Select(shape => shape.Provenance)).OrderBy(value => value, StringComparer.Ordinal);
                GeometryDigest = PreciseTargetSelection.Digest(typeof(EFT.Profile).Assembly.ManifestModule.ModuleVersionId + "/" +
                    root.name + "\n" + string.Join("\n", records));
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

        internal void Build(FlightMagazine flight) => Build(flight.GeometryRoot, flight.AddBody, flight.RegisterShape);

        internal void Build(Transform geometry, Func<Collider, HitZone, BodyPartCollider> createBody,
            Action<BodyPartCollider, string> register = null)
        {
            geometry.position = FlightMagazine.Origin;
            var nodes = new Transform[transforms.Length];
            for (int index = 0; index < nodes.Length; index++)
            {
                var node = transforms[index];
                nodes[index] = node.Build(node.Parent < 0 ? geometry : nodes[node.Parent]);
            }
            foreach (var shape in shapes)
            {
                var body = shape.Build(createBody, nodes);
                register?.Invoke(body, shape.Identity);
            }
        }

        internal void RequirePreciseTarget(SimulationRequest request)
        {
            var selection = request.PreciseTarget;
            if (request.TargetKind != TargetSelectionKind.Precise || !request.TargetWellFormed ||
                selection.Pose != Pose || selection.GeometryDigest != GeometryDigest || !request.TargetMatchesEquipment ||
                !shapes.Any(shape => shape.Zone.Plate == 0 && shape.Identity == selection.FirstBodyShape &&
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
                !(hit.collider.GetComponent<BodyPartCollider>() is ArmorPlateCollider)).OrderBy(hit => hit.distance).ToArray();
            if (bodies.Length == 0 || identities[bodies[0].collider] != selection.FirstBodyShape ||
                (bodies.Length > 1 && bodies[1].distance - bodies[0].distance < CoincidentBodies) ||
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
        static UnsupportedBallisticsException Unavailable(string reason) =>
            new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, reason);

        internal AimLine Resolve(PhysicsScene physics, IEnumerable<BodyPartCollider> colliders, string selected, ImpactApproach approach)
        {
            var bodies = colliders.Where(body => !(body is ArmorPlateCollider) &&
                body.BodyPartColliderType.ToString() == selected).Select(body => body.Collider).ToArray();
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
                    .FirstOrDefault(hit => hit.collider.GetComponent<BodyPartCollider>() is BodyPartCollider body && !(body is ArmorPlateCollider));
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
        readonly float penetration, penetrationChance, fragmentation, ricochet, deviation, deviationChance;
        internal float AuthoredFragmentation => fragmentation;

        internal Vector3[] Sample(Matrix4x4[] matrices)
        {
            var matrix = matrices[transform];
            var points = new List<Vector3>();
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

        internal NativeHitShape(BodyPartCollider body, Transform root, Func<Transform, int> captureTransform)
        {
            var collider = NativeColliderPrefab.ShapeOf(body);
            if (collider == null)
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Missing shape for " + body.name);
            name = body.name;
            Zone = new HitZone(body.BodyPartType, body.BodyPartColliderType, (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0);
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
        }

        internal BodyPartCollider Build(Func<Collider, HitZone, BodyPartCollider> createBody, Transform[] transforms)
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
            var body = createBody(collider, Zone);
            body.FragmentationChance = fragmentation;
            body.RicochetChance = ricochet;
            body.TrajectoryDeviation = deviation;
            body.TrajectoryDeviationChance = deviationChance;
            if (Zone.Plate != 0)
            {
                body.PenetrationLevel = penetration;
                body.PenetrationChance = penetrationChance;
            }
            return body;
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
