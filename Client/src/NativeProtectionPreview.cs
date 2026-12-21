using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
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
        internal readonly float ImpactAngle;

        NativeProtectionPreview(IEnumerable<ProtectionContact> contacts, float impactAngle)
        {
            Contacts = SimulationRequest.Freeze(contacts);
            ImpactAngle = impactAngle;
        }

        internal static IReadOnlyDictionary<string,float> NeutralHealth()
        {
            return Singleton<GlobalConfiguration>.Instance.Health.ProfileHealthSettings.BodyPartsSettings
                .ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.ValueInfo.Maximum);
        }

        internal static NativeProtectionPreview Inspect(NativeBallisticsAdapter adapter, SimulationRequest draft)
        {
            NativeMenuContext.RequireMainThread();
            _ = new NativeMenuContext(allowHideoutPresentation: true);
            NativeCoverageLayout.RequireCompatible();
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
                var armor = DetachedArmor(adapter, draft.Equipment);
                scene = SceneManager.CreateScene("AmmoGraph editor coverage " + NativeBallisticsAdapter.FreshId(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                RuntimeDiagnostics.PreviewOpened();
                tracked = true;
                root = new GameObject("AmmoGraph editor coverage geometry");
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, scene);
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
                    if (body is ArmorPlateCollider plate)
                    {
                        plate.ArmorPlateColliderType = zone.Plate;
                        plates.Add(plate);
                    }
                    bodies.Add(body);
                    return body;
                }, (body, identity) => identities.Add(body.Collider, identity),
                    (collider, body, identity) =>
                    {
                        if (!ReferenceEquals(NativeHitZoneCatalog.ResolveBody(collider), body))
                            throw new InvalidOperationException("The coverage collider has no owned native parent");
                        identities.Add(collider, identity);
                    });
                // Keep the receiver inactive so PlayerBones.Awake never registers its static body-part map.
                var activation = new GameObject("AmmoGraph editor plate activation");
                activation.SetActive(false);
                activation.transform.SetParent(root.transform, false);
                var bones = activation.AddComponent<PlayerBones>();
                bones.ArmorPlateColliders = plates.ToArray();
                bones.BodyPartCollidersHashSet.UnionWith(identities.Keys);
                bones.SetArmorPlateCollidersState(FlightScope.SurvivingPlateMask(armor));
                root.SetActive(true);
                var physics = scene.GetPhysicsScene();
                if (!physics.IsValid() || physics.Equals(Physics.defaultPhysicsScene))
                    throw new InvalidOperationException("Coverage preview requires an isolated physics scene");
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
                float impactAngle = 0;
                foreach (var hit in hits.Take(count).OrderBy(value => value.distance))
                {
                    var body = NativeHitZoneCatalog.ResolveBody(hit.collider);
                    if (body == null || !bodies.Contains(body)) continue;
                    if (contacts.Count == 0)
                        impactAngle = Vector3.Angle(-aim.Direction, hit.normal);
                    var plate = (body as ArmorPlateCollider)?.ArmorPlateColliderType ?? 0;
                    var matches = armor.Where(piece => Covers(piece, body.BodyPartColliderType, plate))
                        .Select(piece => ArmorState.SlotPath(piece.Item));
                    contacts.Add(new ProtectionContact(body.BodyPartColliderType.ToString(), plate == 0 ? null : plate.ToString(), matches));
                    if (plate == 0)
                    {
                        reachedBody = true;
                        break;
                    }
                }
                if (!reachedBody)
                    throw new NotSupportedException("Native coverage ray has no selected body contact");
                return new NativeProtectionPreview(contacts, impactAngle);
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
        static List<ArmorComponent> DetachedArmor(NativeBallisticsAdapter adapter, IReadOnlyList<EquipmentSpec> configuration)
        {
            var equipment = (InventoryEquipment)adapter.Create(NativeBallisticsAdapter.EquipmentTemplateId);
            new VirtualEquipmentBuilder(adapter, true).Build(equipment, null, configuration);
            return ReadDetachedArmor(equipment);
        }

        internal static bool Covers(ArmorComponent piece, EBodyPartColliderType collider, EArmorPlateCollider plate) =>
            piece.Repairable.Durability > Mathf.Epsilon && piece.ShotMatches(collider, plate);

        internal static List<ArmorComponent> ReadDetachedArmor(InventoryEquipment equipment)
        {
            var inventory = new Inventory(equipment, null, null, null, null, null, null,
                new Dictionary<EBoundItem, MongoID>(), null, new List<MongoID>(), null, false);
            var armor = new List<ArmorComponent>();
            inventory.GetPutOnArmorsNonAlloc(armor);
            var ownedItems = equipment.GetAllItems().ToArray();
            if (equipment.Owner != null || equipment.CurrentAddress != null || ownedItems.Any(item => item.Owner != null) ||
                armor.Any(piece => !ownedItems.Any(item => ReferenceEquals(piece.Item, item)) ||
                    !ReferenceEquals(piece.Item.GetItemComponent<ArmorComponent>(), piece)))
                throw new InvalidOperationException("Coverage armor does not belong to the detached equipment tree");
            if (armor.Any(piece => piece.GetType() != typeof(ArmorComponent) && piece.GetType() != typeof(CompositeArmorComponent)))
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Unverified native armor component type");
            if (armor.Any(piece => piece.Repairable == null ||
                !(piece.Repairable.Durability >= 0 && piece.Repairable.Durability <= piece.Repairable.MaxDurability &&
                    piece.Repairable.MaxDurability <= piece.Repairable.TemplateDurability)))
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Invalid native protection condition");
            return armor;
        }

    }
}
