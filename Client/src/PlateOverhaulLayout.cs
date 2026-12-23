using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    // Read the loaded release's data. Its builders retain references in static
    // collections, so they cannot initialize an AmmoGraph-owned target.
    internal sealed class PlateOverhaulLayout
    {
        const string PluginGuid = "com.fontaine.spt-plates-overhaul";
        const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        readonly Dictionary<EArmorPlateCollider, Rule> plates;
        readonly Dictionary<EBodyPartColliderType, Rule> bodies;
        internal readonly ValueTuple<EArmorPlateCollider, EArmorPlateCollider>[] Clones;
        internal readonly string Revision;

        PlateOverhaulLayout(Assembly assembly)
        {
            var store = assembly.GetType("PlatesOverhaul.Shapes.PlateShapeStore", true);
            plates = ReadRules<EArmorPlateCollider>(store, "Shapes", true);
            bodies = ReadRules<EBodyPartColliderType>(store, "BodyPartShapes", false);
            var custom = assembly.GetType("PlatesOverhaul.Shapes.CustomPlates", true);
            if (!(custom.GetField("Clones", Static)?.GetValue(null) is ValueTuple<EArmorPlateCollider, EArmorPlateCollider>[] clones) ||
                clones.Any(pair => !SingleFlag(pair.Item1) || !SingleFlag(pair.Item2) || pair.Item1 == pair.Item2) ||
                clones.Select(pair => pair.Item1).Distinct().Count() != clones.Length)
                throw Unsupported("Invalid or unavailable custom plate anchor mappings");
            Clones = clones.ToArray();
            Revision = PreciseTargetSelection.Digest(string.Join("\n", plates.OrderBy(pair => pair.Key)
                .Select(pair => "plate/" + (short)pair.Key + "/" + pair.Value.Key)
                .Concat(bodies.OrderBy(pair => pair.Key).Select(pair => "body/" + pair.Key + "/" + pair.Value.Key))
                .Concat(Clones.Select(pair => (short)pair.Item1 + "/" + (short)pair.Item2))));
        }

        static bool SingleFlag(EArmorPlateCollider value)
        {
            int flag = (ushort)value;
            return flag != 0 && (flag & (flag - 1)) == 0 && Enum.IsDefined(typeof(EArmorPlateCollider), value);
        }

        internal static PlateOverhaulLayout Read()
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin)) return null;
            var assembly = plugin.Instance.GetType().Assembly;
            var setup = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetupHitColliders), Type.EmptyTypes);
            var patches = setup == null ? null : Harmony.GetPatchInfo(setup);
            if (setup?.Module.ModuleVersionId != EftBindings.VerifiedModule || patches == null ||
                !patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers)
                    .Concat(patches.ILManipulators).Any(patch => patch.PatchMethod.DeclaringType.Assembly == assembly))
                throw Unsupported("The effective plate geometry setup is unavailable");
            try { return new PlateOverhaulLayout(assembly); }
            catch (UnsupportedBallisticsException) { throw; }
            catch (Exception error) { throw Unsupported("Could not read the effective shape schema · " + error.Message); }
        }

        internal static ShapeEditorChanges WatchShapeEditor()
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin)) return null;
            var config = plugin.Instance.Config;
            return config.TryGetEntry(ShapeEditorChanges.Section, "Enable Shape Editor", out ConfigEntry<bool> enabled)
                ? new ShapeEditorChanges(config, enabled) : null;
        }

        internal sealed class ShapeEditorChanges : IDisposable
        {
            internal const string Section = "Dev - Plate Shape Editor";
            const float RefreshInterval = .1f;
            readonly ConfigFile config;
            readonly ConfigEntry<bool> enabled;
            int pending;
            float nextRead;

            internal ShapeEditorChanges(ConfigFile config, ConfigEntry<bool> enabled)
            {
                this.config = config;
                this.enabled = enabled;
                config.SettingChanged += Changed;
            }

            void Changed(object sender, SettingChangedEventArgs args)
            {
                var entry = args.ChangedSetting.Definition;
                if (!enabled.Value || entry.Section != Section) return;
                string key = entry.Key;
                if (key == enabled.Definition.Key || key == "Add Box" || key == "Delete Box" || key == "Reload From File" ||
                    key == "Remove Vanilla Children" || key.StartsWith("Position ", StringComparison.Ordinal) ||
                    key.StartsWith("Rotation ", StringComparison.Ordinal) || key.StartsWith("Size ", StringComparison.Ordinal))
                    Interlocked.Exchange(ref pending, 1);
            }

            // Read the live store from the preview tick after the editor's synchronous handlers have returned.
            internal bool TakeChange(float now)
            {
                if (now < nextRead || Volatile.Read(ref pending) == 0) return false;
                Interlocked.Exchange(ref pending, 0);
                nextRead = now + RefreshInterval;
                return true;
            }

            public void Dispose() => config.SettingChanged -= Changed;
        }

        internal static void RequireFlightDiagnosticsIdle()
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin)) return;
            var config = plugin.Instance.GetType().Assembly.GetType("PlatesOverhaul.PluginConfig");
            var entry = config?.GetProperty("EnableDiagnostics", Static)?.GetValue(null) as ConfigEntry<bool>;
            if (entry == null) plugin.Instance.Config.TryGetEntry("Debug", "Enable Diagnostic Logging", out entry);
            if (entry == null)
                throw Unsupported("Could not determine whether native shot diagnostic logging is enabled");
            if (entry.Value)
                throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, ClientText.PlatesOverhaulDiagnosticsMessage);
        }

        internal void ValidateAnchors(IEnumerable<HitZone> zones)
        {
            var actual = zones.ToArray();
            foreach (var key in plates.Keys)
                if (!actual.Any(zone => zone.Plate == key))
                    throw Unsupported("No native anchor for effective plate " + key);
            foreach (var key in bodies.Keys)
                if (!actual.Any(zone => zone.Plate == 0 && zone.Collider == key))
                    throw Unsupported("No native anchor for effective body area " + key);
        }

        internal Rule For(HitZone zone) => zone.Plate == 0 ?
            (bodies.TryGetValue(zone.Collider, out var body) ? body : null) :
            (plates.TryGetValue(zone.Plate, out var plate) ? plate : null);

        static Dictionary<T, Rule> ReadRules<T>(Type store, string property, bool plate)
        {
            if (!(store.GetProperty(property, Static)?.GetValue(null) is IDictionary source) || source.Count > Enum.GetValues(typeof(T)).Length)
                throw Unsupported("The effective " + property + " dictionary is unavailable");
            var result = new Dictionary<T, Rule>();
            foreach (DictionaryEntry entry in source)
            {
                if (!(entry.Key is T key) || !Enum.IsDefined(typeof(T), key) || entry.Value == null)
                    throw Unsupported("Invalid " + property + " entry");
                var type = entry.Value.GetType();
                if (type.Assembly != store.Assembly ||
                    type.FullName != "PlatesOverhaul.Shapes." + (plate ? "PlateShape" : "BodyPartShape") ||
                    !(type.GetField("boxes")?.GetValue(entry.Value) is IList boxes))
                    throw Unsupported("Invalid effective " + property + " shape");
                bool replace = false;
                if (plate)
                {
                    if (!(type.GetField("removeVanillaChildren")?.GetValue(entry.Value) is bool value))
                        throw Unsupported("Missing effective plate replacement flag");
                    replace = value;
                }
                result.Add(key, new Rule(replace,
                    boxes.Cast<object>().Select(box => new Box(box, store.Assembly, plate)).ToArray()));
            }
            return result;
        }

        internal static UnsupportedBallisticsException Unsupported(string reason) =>
            new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Plates Overhaul · " + reason);

        internal sealed class Rule
        {
            internal readonly bool RemoveVanillaChildren;
            internal readonly Box[] Boxes;
            internal string Key => RemoveVanillaChildren + "/" + string.Join("/", Boxes.Select(box => box.Key));

            internal Rule(bool removeVanillaChildren, Box[] boxes)
            {
                RemoveVanillaChildren = removeVanillaChildren;
                Boxes = boxes;
            }
        }

        internal readonly struct Box
        {
            internal readonly Vector3 Position, Angles, Size;
            internal string Key => NativeHitZoneCatalog.MatrixKey(Matrix4x4.TRS(Position, Quaternion.Euler(Angles), Size));

            internal Box(object value, Assembly assembly, bool plate)
            {
                var type = value?.GetType();
                if (type?.Assembly != assembly || type.FullName != "PlatesOverhaul.Shapes.BoxShape")
                    throw Unsupported("Unexpected effective box type");
                Position = ReadVector(type, value, "position");
                Angles = plate ? ReadVector(type, value, "rotation") : Vector3.zero;
                Size = ReadVector(type, value, "size");
                if (Mathf.Min(Size.x, Size.y, Size.z) <= 0)
                    throw Unsupported("Effective box dimensions must be positive");
            }

            static Vector3 ReadVector(Type type, object value, string field)
            {
                if (!(type.GetField(field)?.GetValue(value) is float[] vector) || vector.Length != 3 ||
                    vector.Any(component => float.IsNaN(component) || float.IsInfinity(component)))
                    throw Unsupported("Effective box vector is invalid");
                return new Vector3(vector[0], vector[1], vector[2]);
            }
        }
    }
}
