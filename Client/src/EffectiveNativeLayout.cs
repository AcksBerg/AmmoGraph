using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace AmmoGraph.Client
{
    // Native calculations use the installed methods, including foreign patches.
    // Validate the detached dependencies that the native methods consume.
    internal static class EffectiveNativeLayout
    {
        static readonly FieldInfo ArmorCache = AccessTools.DeclaredField(typeof(Player), "_preAllocatedArmorComponents");

        internal static void RequireCompatible()
        {
            VerifiedDamageLayout.Read();
            PlateOverhaulLayout.RequireFlightDiagnosticsIdle();
        }

        internal static VerifiedDamageLayout RequireHealth(DiagnosticTarget target)
        {
            var damage = VerifiedDamageLayout.Read();
            damage.VerifyTarget(target);
            return damage;
        }

        internal static void InitializeArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected)
        {
            RequireHealth(target);
            var cache = GetArmorCache(target);
            if (cache.Count != 0)
                throw new InvalidOperationException("Detached target armor cache is already in use");
            target.LocalInventory.Inventory.GetPutOnArmorsNonAlloc(cache);
            VerifyOwnedArmor(target, expected, cache);
        }

        internal static VerifiedDamageLayout VerifyArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected)
        {
            var damage = RequireHealth(target);
            PlateOverhaulLayout.RequireFlightDiagnosticsIdle();
            var cache = GetArmorCache(target);
            // Stock RecalculateEquipmentParams can clear its scratch list. Cache-dependent
            // patches instead retain it. Both receive the effective owned armor at admission.
            if (cache.Count == 0 && expected.Count != 0)
                target.LocalInventory.Inventory.GetPutOnArmorsNonAlloc(cache);
            VerifyOwnedArmor(target, expected, cache);
            return damage;
        }

        static List<ArmorComponent> GetArmorCache(DiagnosticTarget target)
        {
            if (ArmorCache?.FieldType != typeof(List<ArmorComponent>) ||
                ArmorCache.Module.ModuleVersionId != EftBindings.VerifiedModule ||
                !(ArmorCache.GetValue(target) is List<ArmorComponent> cache))
                throw new InvalidOperationException("Detached target armor cache is unavailable");
            return cache;
        }

        static void VerifyOwnedArmor(DiagnosticTarget target, IReadOnlyList<ArmorComponent> expected, List<ArmorComponent> cache)
        {
            if (!cache.SequenceEqual(expected) || cache.Any(piece => !ReferenceEquals(piece.Item.Owner, target.LocalInventory)))
                throw new InvalidOperationException("The native armor cache does not match the owned inventory and component order");
        }

        internal static UnsupportedBallisticsException Unsupported(MethodInfo method, string reason)
        {
            var layout = Harmony.GetPatchInfo(method);
            NativePatchDiagnostics.Rejected("flight", method, layout);
            string owners = layout == null ? "" : string.Join(", ", layout.Owners.OrderBy(value => value).Take(8));
            return new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                reason + " · " + method.DeclaringType.Name + "." + method.Name +
                (owners.Length == 0 ? "" : " [" + owners + "]"));
        }

        // The separate Plates Overhaul shape importer reproduces a specific private
        // geometry contract. Its identity check is unrelated to native flight calculations.
        internal static bool VerifiedAssembly(Assembly assembly, string name, Guid module, string digest, ref Assembly cached)
        {
            if (ReferenceEquals(assembly, cached)) return true;
            if (assembly.GetName().Name != name || assembly.ManifestModule.ModuleVersionId != module ||
                string.IsNullOrEmpty(assembly.Location)) return false;
            try
            {
                using (var stream = File.OpenRead(assembly.Location))
                using (var sha = SHA256.Create())
                {
                    if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") != digest) return false;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            cached = assembly;
            return true;
        }
    }
}
