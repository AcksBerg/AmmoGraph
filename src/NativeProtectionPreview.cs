using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal sealed class ProtectionContact
    {
        internal readonly string Collider, Plate;
        internal readonly string[] MatchingSlots;

        internal ProtectionContact(string collider, string plate, IEnumerable<string> slots)
        { Collider = collider; Plate = plate; MatchingSlots = slots.ToArray(); }
    }

    internal sealed class NativeProtectionPreview
    {
        internal readonly IReadOnlyList<ProtectionContact> Contacts;

        NativeProtectionPreview(IEnumerable<ProtectionContact> contacts) { Contacts = SimulationRequest.Freeze(contacts); }

        internal static IReadOnlyDictionary<string,float> NeutralHealth()
        {
            return Singleton<GlobalConfiguration>.Instance.Health.ProfileHealthSettings.BodyPartsSettings
                .ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.ValueInfo.Maximum);
        }

        internal static NativeProtectionPreview Inspect(NativeBallisticsAdapter adapter, SimulationRequest draft)
        {
            NativeMenuContext.RequireMainThread();
            _ = new NativeMenuContext();
            var ambient = UnityEngine.Random.state;
            Scene scene = default;
            GameObject root = null;
            bool tracked = false;
            try
            {
                var catalog = adapter.GetCatalog();
                if (!draft.TargetWellFormed)
                    throw new NotSupportedException("Invalid target selection");
                bool precise = draft.TargetKind == TargetSelectionKind.Precise;
                if (precise) catalog.RequirePreciseTarget(draft);
                scene = SceneManager.CreateScene("AmmoGraph editor coverage " + NativeBallisticsAdapter.FreshId(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                RuntimeDiagnostics.PreviewOpened();
                tracked = true;
                root = new GameObject("AmmoGraph editor coverage geometry");
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, scene);
                using (var target = new NativeRun(adapter, null, draft.Equipment, draft.Seed, true))
                {
                    target.MoveToScene(scene);
                    var bodies = new List<BodyPartCollider>();
                    var plates = new List<ArmorPlateCollider>();
                    var identities = new Dictionary<Collider, string>();
                    catalog.Build(root.transform, (shape, zone) =>
                    {
                        var body = zone.Plate == 0 ? shape.gameObject.AddComponent<BodyPartCollider>()
                            : shape.gameObject.AddComponent<ArmorPlateCollider>();
                        body.BodyPartType = zone.Part;
                        body.BodyPartColliderType = zone.Collider;
                        body.Collider = shape;
                        body.SetUpPlayer(target.Target);
                        if (body is ArmorPlateCollider plate)
                        {
                            plate.ArmorPlateColliderType = zone.Plate;
                            plates.Add(plate);
                        }
                        bodies.Add(body);
                        return body;
                    }, (body, identity) => identities.Add(body.Collider, identity));
                    var bones = target.Target.gameObject.AddComponent<PlayerBones>();
                    bones.ArmorPlateColliders = plates.ToArray();
                    bones.SetArmorPlateCollidersState(FlightScope.SurvivingPlateMask(target.Armor));
                    root.SetActive(true);
                    var physics = scene.GetPhysicsScene();
                    if (!physics.IsValid() || physics.Equals(Physics.defaultPhysicsScene) || !target.OwnsArmor)
                        throw new InvalidOperationException("Coverage preview requires an isolated scene and owned armor");
                    physics.Simulate(1f / 60);
                    var aim = precise ? catalog.ResolvePrecise(physics, identities, draft) :
                        catalog.Resolve(physics, bodies, draft.HitZone, draft.Approach);
                    var hits = new RaycastHit[48];
                    int count = physics.Raycast(aim.Origin, aim.Direction, hits, precise ? NativeHitZoneCatalog.PreciseRayLength : 1.3f,
                        EFT.Ballistics.BallisticsCalculatorConstants.HitMask, QueryTriggerInteraction.UseGlobal);
                    if (count == hits.Length)
                        throw new NotSupportedException("Coverage ray reached the native hit-buffer bound");
                    var contacts = new List<ProtectionContact>();
                    bool reachedBody = false;
                    foreach (var hit in hits.Take(count).OrderBy(value => value.distance))
                    {
                        var body = hit.collider.GetComponent<BodyPartCollider>();
                        if (body == null || !bodies.Contains(body)) continue;
                        var plate = (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0;
                        var matches = target.Armor.Where(piece => piece.Repairable.Durability > Mathf.Epsilon &&
                            piece.ShotMatches(body.BodyPartColliderType, plate)).Select(piece => ArmorState.SlotPath(piece.Item));
                        contacts.Add(new ProtectionContact(body.BodyPartColliderType.ToString(), plate == 0 ? null : plate.ToString(), matches));
                        if (plate == 0)
                        {
                            reachedBody = true;
                            break;
                        }
                    }
                    if (!reachedBody)
                        throw new NotSupportedException("Native coverage ray has no selected body contact");
                    return new NativeProtectionPreview(contacts);
                }
            }
            finally
            {
                if (root != null) Object.Destroy(root);
                try
                {
                    var unload = scene.IsValid() && scene.isLoaded ? OwnedPhysicsSceneRelease.Release(scene) : null;
                    if (tracked) RuntimeDiagnostics.PreviewClosed(unload);
                }
                finally { UnityEngine.Random.state = ambient; }
            }
        }
    }
}
