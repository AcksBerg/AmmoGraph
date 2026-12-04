using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class NativeTrajectoryAdapter : IDisposable
    {
        readonly NativeBallisticsAdapter contact;
        NativeColliderPrefab prefab;

        internal const BallisticCapability FixtureCapabilities = BallisticCapability.NativeTrajectory |
            BallisticCapability.CrossColliderContinuation | BallisticCapability.MultipleProjectiles |
            BallisticCapability.Fragmentation | BallisticCapability.PrefabGeometry;

        internal NativeTrajectoryAdapter(NativeBallisticsAdapter contact)
        {
            this.contact = contact;
        }

        internal FlightMagazine Open(FlightFixture fixture, IReadOnlyList<EquipmentSpec> equipment, int seed,
            Action<AsyncOperation> trackUnload)
        {
            bool needsPrefab = fixture == FlightFixture.PrefabPlateAndChest || fixture == FlightFixture.PrefabExposedEyes;
            if (needsPrefab && prefab == null)
                prefab = new NativeColliderPrefab("playersuperior");
            return new FlightMagazine(contact, equipment, seed, trackUnload,
                flight => DiagnosticFlightGeometry.Build(flight, fixture, needsPrefab ? prefab : null),
                needsPrefab ? (Action<FlightMagazine>)(flight => DiagnosticFlightGeometry.SelectLine(flight, fixture)) : null,
                fixture == FlightFixture.PlateAndChest || fixture == FlightFixture.PrefabPlateAndChest,
                needsPrefab, fixture == FlightFixture.FragmentSurface);
        }

        public void Dispose() => prefab?.Dispose();
    }

    internal enum FlightFixture
    {
        PlateAndChest,
        Chest,
        FragmentSurface,
        StopSurface,
        PrefabPlateAndChest,
        PrefabExposedEyes
    }

    internal static class DiagnosticFlightGeometry
    {
        static readonly HitZone Chest = new HitZone(EBodyPart.Chest, EBodyPartColliderType.RibcageUp);
        static Vector3 Origin => FlightMagazine.Origin;

        internal static void Build(FlightMagazine flight, FlightFixture fixture, NativeColliderPrefab prefab)
        {
            bool usingPrefab = fixture == FlightFixture.PrefabPlateAndChest || fixture == FlightFixture.PrefabExposedEyes;
            if (usingPrefab)
                BuildPrefabGeometry(flight, prefab);
            else
                flight.AddBody(MakeBox(flight, "Chest", Origin + 1.4f * Vector3.forward, new Vector3(0.85f, 0.85f, 0.22f)), Chest);
            if (fixture == FlightFixture.PlateAndChest)
            {
                flight.AddBody(MakeBox(flight, "Front armor", Origin + 1.15f * Vector3.forward, new Vector3(0.55f, 0.55f, 0.04f)),
                    new HitZone(Chest.Part, Chest.Collider, EArmorPlateCollider.Plate_Korund_chest));
            }
            if (fixture == FlightFixture.FragmentSurface || fixture == FlightFixture.StopSurface)
            {
                var surface = MakeBox(flight, "Practice surface", Origin + Vector3.forward,
                    new Vector3(0.6f, 0.6f, 0.04f)).gameObject.AddComponent<BallisticCollider>();
                if (fixture == FlightFixture.FragmentSurface)
                {
                    surface.PenetrationChance = 1;
                    surface.FragmentationChance = 1;
                }
                flight.AddSurface(surface);
            }
        }

        static BoxCollider MakeBox(FlightMagazine flight, string name, Vector3 position, Vector3 size)
        {
            var node = new GameObject(name) { layer = LayerMask.NameToLayer("HitCollider") };
            node.transform.SetParent(flight.GeometryRoot, false);
            node.transform.position = position;
            var box = node.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        static void BuildPrefabGeometry(FlightMagazine flight, NativeColliderPrefab prefab)
        {
            flight.GeometryRoot.position = Origin;
            var transforms = new Dictionary<Transform, Transform>();
            foreach (var original in prefab.Bodies)
            {
                var plate = (original as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0;
                var shape = prefab.CloneCollider(original, flight.GeometryRoot, transforms);
                var body = flight.AddBody(shape, new HitZone(original.BodyPartType, original.BodyPartColliderType, plate));
                body.FragmentationChance = original.FragmentationChance;
                body.RicochetChance = original.RicochetChance;
                body.TrajectoryDeviation = original.TrajectoryDeviation;
                body.TrajectoryDeviationChance = original.TrajectoryDeviationChance;
                if (plate != 0)
                {
                    body.PenetrationChance = original.PenetrationChance;
                    body.PenetrationLevel = original.PenetrationLevel;
                }
            }
        }

        internal static void SelectLine(FlightMagazine flight, FlightFixture fixture)
        {
            bool throughPlate = fixture == FlightFixture.PrefabPlateAndChest;
            var expectedZone = throughPlate ? EBodyPartColliderType.RibcageUp : EBodyPartColliderType.Eyes;
            var body = flight.Colliders.FirstOrDefault(collider => !(collider is ArmorPlateCollider)
                && collider.BodyPartColliderType == expectedZone);
            var plate = flight.Plates.FirstOrDefault(candidate => candidate.ArmorPlateColliderType == EArmorPlateCollider.Plate_Korund_chest);
            if (body == null || (throughPlate && plate == null))
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Prefab is missing the selected body or plate collider");
            var shape = throughPlate ? plate.Collider : body.Collider;
            var center = shape.bounds.center;
            var directions = new List<Vector3>();
            if (throughPlate)
                directions.Add((body.Collider.bounds.center - center).normalized);
            foreach (int x in new[] { 0, -1, 1 })
            foreach (int y in new[] { 0, -1, 1 })
            foreach (int z in new[] { 0, -1, 1 })
                if (x != 0 || y != 0 || z != 0)
                    directions.Add(new Vector3(x, y, z).normalized);

            var hits = new RaycastHit[32];
            var observed = new HashSet<string>();
            foreach (var direction in directions.Where(value => value != Vector3.zero))
            {
                var axis = Mathf.Abs(direction.y) > 0.9f ? Vector3.forward : Vector3.up;
                var right = Vector3.Cross(direction, axis).normalized;
                var up = Vector3.Cross(direction, right);
                foreach (float offsetX in new[] { 0f, -0.02f, 0.02f, -0.05f, 0.05f })
                foreach (float offsetY in new[] { 0f, -0.02f, 0.02f, -0.05f, 0.05f })
                {
                    Vector3 testOrigin = center + offsetX * right + offsetY * up - 0.6f * direction;
                    int count = flight.PhysicsScene.Raycast(testOrigin, direction, hits, 1.2f,
                        BallisticsCalculatorConstants.HitMask, QueryTriggerInteraction.UseGlobal);
                    if (count == hits.Length)
                        continue;
                    var ordered = hits.Take(count).OrderBy(hit => hit.distance).Select(hit => hit.collider).ToArray();
                    if (ordered.Length != 0)
                        observed.Add(ordered[0].name);
                    if (ordered.FirstOrDefault() != shape || (throughPlate && ordered.Skip(1).FirstOrDefault() != body.Collider))
                        continue;
                    flight.Aim(testOrigin, direction);
                    return;
                }
            }
            throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                $"No controlled ray through {shape.name} ({shape.enabled}, layer {shape.gameObject.layer}, trigger {shape.isTrigger}, bounds {shape.bounds}) " +
                $"and {body.Collider.name} (bounds {body.Collider.bounds}). Native mask {BallisticsCalculatorConstants.HitMask.value}. First contacts [{string.Join(",", observed)}]");
        }

    }
}
