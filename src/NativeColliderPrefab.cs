using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EFT.InventoryLogic;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class NativeColliderPrefab : IDisposable
    {
        static readonly string[] KnownBundles = { "menuplayer", "playersimple", "playersuperior", "player" };
        const string BundleDirectory = "assets/content/commonprefabs/";
        readonly AssetBundle owned;
        internal readonly GameObject Prefab;
        internal readonly BodyPartCollider[] Bodies;

        internal NativeColliderPrefab(string variant)
        {
            if (!KnownBundles.Contains(variant, StringComparer.Ordinal))
                throw new ArgumentOutOfRangeException(nameof(variant));
            string assetName = BundleDirectory + (variant == "player" ? "playernewik" : variant) + ".prefab";
            string path = Path.Combine(Application.streamingAssetsPath, "Windows", BundleDirectory + variant + ".bundle");
            var bundle = AssetBundle.GetAllLoadedAssetBundles()
                .FirstOrDefault(existing => existing.GetAllAssetNames().Contains(assetName, StringComparer.OrdinalIgnoreCase));
            if (bundle == null)
            {
                owned = bundle = AssetBundle.LoadFromFile(path.Replace('/', Path.DirectorySeparatorChar));
            }
            try
            {
                var names = bundle != null ? bundle.GetAllAssetNames() : Array.Empty<string>();
                string exact = names.FirstOrDefault(name => string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase));
                Prefab = exact != null ? bundle.LoadAsset<GameObject>(exact) : null;
                if (Prefab == null)
                    throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                        "Native " + variant + " prefab load failed. File present " + File.Exists(path) +
                        ", bundle opened " + (bundle != null) + ", assets [" + string.Join(",", names.Take(5)) + "]");

                Bodies = Prefab.GetComponentsInChildren<BodyPartCollider>(true);
                if (Bodies.Length == 0)
                    throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                        "The native " + variant + " prefab has no bound body colliders");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static IEnumerable<string> InspectAll()
        {
            foreach (string variant in KnownBundles)
            {
                string description;
                try
                {
                    using (var prefab = new NativeColliderPrefab(variant))
                    {
                        var mappings = prefab.Bodies
                            .Select(body => body.BodyPartType + "/" + body.BodyPartColliderType + "/" +
                                ((body as ArmorPlateCollider)?.ArmorPlateColliderType.ToString() ?? "-"))
                            .Distinct().OrderBy(value => value, StringComparer.Ordinal);
                        string shapes = string.Join(",", prefab.Bodies.GroupBy(body => ShapeOf(body)?.GetType().Name ?? "missing")
                            .Select(group => group.Key + "=" + group.Count()));
                        int enabled = prefab.Bodies.Count(body => ShapeOf(body)?.enabled == true);
                        description = $"{variant} {prefab.Bodies.Length} colliders [{shapes}] authored enabled {enabled} mapped [{string.Join(",", mappings)}]";
                    }
                }
                catch (UnsupportedBallisticsException reason)
                {
                    description = variant + " unsupported " + reason.Message;
                }
                yield return "Phase 1.1 prefab " + description;
            }
        }

        internal static Collider ShapeOf(BodyPartCollider body) => body.Collider != null ? body.Collider : body.GetComponent<Collider>();

        internal static string InspectEquipment(Item item)
        {
            string relative = item.Template.Prefab?.path;
            const string prefix = "assets/content/items/equipment/";
            if (string.IsNullOrEmpty(relative) || !relative.StartsWith(prefix, StringComparison.Ordinal) ||
                relative.IndexOf("..", StringComparison.Ordinal) >= 0 || !relative.EndsWith(".bundle", StringComparison.Ordinal))
                return "Phase 1.1 equipment asset unsupported for " + item.StringTemplateId;
            string assetName = Path.ChangeExtension(relative, ".prefab");
            string path = Path.Combine(Application.streamingAssetsPath, "Windows", relative);
            var bundle = AssetBundle.GetAllLoadedAssetBundles()
                .FirstOrDefault(candidate => candidate.GetAllAssetNames().Contains(assetName, StringComparer.OrdinalIgnoreCase));
            bool ownsBundle = bundle == null;
            if (ownsBundle)
                bundle = AssetBundle.LoadFromFile(path.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                var names = bundle != null ? bundle.GetAllAssetNames() : Array.Empty<string>();
                var exact = names.FirstOrDefault(name => string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase));
                var prefab = exact != null ? bundle.LoadAsset<GameObject>(exact) : null;
                var armor = item.GetItemComponent<ArmorComponent>();
                string masks = armor == null ? "no armor component" : armor.ArmorPlateCollidersMask.ToString();
                return $"Phase 1.1 equipment asset {item.StringTemplateId} {relative} mask {masks} " +
                    (prefab == null ? $"prefab unavailable [{string.Join(",", names.Take(5))}]" :
                        $"colliders {prefab.GetComponentsInChildren<Collider>(true).Length} bound body {prefab.GetComponentsInChildren<BodyPartCollider>(true).Length}");
            }
            finally
            {
                if (ownsBundle && bundle != null)
                    bundle.Unload(true);
            }
        }

        internal Collider CloneCollider(BodyPartCollider body, Transform geometryRoot, Dictionary<Transform, Transform> transforms)
        {
            var original = ShapeOf(body);
            if (original == null)
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Missing shape for " + body.name);

            // Player.SetupBodyPartCollider moves bound raid hitboxes to HitCollider. These copies
            // explicitly participate in the scoped static pose, independently of live-player visibility.
            var node = new GameObject(body.name) { layer = LayerMask.NameToLayer("HitCollider") };
            node.transform.SetParent(CloneTransform(original.transform, geometryRoot, transforms), false);
            Collider copy;
            if (original is BoxCollider box)
            {
                var typed = node.AddComponent<BoxCollider>();
                typed.center = box.center;
                typed.size = box.size;
                copy = typed;
            }
            else if (original is CapsuleCollider capsule)
            {
                var typed = node.AddComponent<CapsuleCollider>();
                typed.center = capsule.center;
                typed.radius = capsule.radius;
                typed.height = capsule.height;
                typed.direction = capsule.direction;
                copy = typed;
            }
            else if (original is SphereCollider sphere)
            {
                var typed = node.AddComponent<SphereCollider>();
                typed.center = sphere.center;
                typed.radius = sphere.radius;
                copy = typed;
            }
            else
            {
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry,
                    "Unverified prefab shape type " + original.GetType().Name);
            }

            copy.isTrigger = original.isTrigger;
            copy.contactOffset = original.contactOffset;
            copy.enabled = true;
            return copy;
        }

        Transform CloneTransform(Transform original, Transform geometryRoot, Dictionary<Transform, Transform> transforms)
        {
            if (transforms.TryGetValue(original, out var clone))
                return clone;
            Transform parent = original == Prefab.transform ? geometryRoot : CloneTransform(original.parent, geometryRoot, transforms);
            clone = new GameObject(original.name).transform;
            clone.SetParent(parent, false);
            clone.localPosition = original.localPosition;
            clone.localRotation = original.localRotation;
            clone.localScale = original.localScale;
            transforms.Add(original, clone);
            return clone;
        }

        public void Dispose()
        {
            if (owned != null)
                owned.Unload(true);
        }
    }
}
