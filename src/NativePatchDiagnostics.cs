using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace AmmoGraph.Client
{
    internal static class NativePatchDiagnostics
    {
        internal static void Rejected(string capability, MethodBase original, Patches layout) =>
            Record("refused", capability, original, layout);

        internal static void EffectiveEquipment(MethodBase original, Patches layout) =>
            Record("effective-equipment", "geometry", original, layout);

        static void Record(string assessment, string capability, MethodBase original, Patches layout)
        {
            var diagnostics = RuntimeDiagnostics.Current;
            if (diagnostics == null) return;
            var patches = layout == null ? Array.Empty<string>() :
                Describe("prefix", layout.Prefixes).Concat(Describe("postfix", layout.Postfixes))
                    .Concat(Describe("transpiler", layout.Transpilers)).Concat(Describe("finalizer", layout.Finalizers))
                    .Take(8).ToArray();
            diagnostics.NativeCompatibility($"{assessment} capability={capability} method={original.DeclaringType.FullName}::{original}" +
                $" patch_count={layout?.Prefixes.Count + layout?.Postfixes.Count + layout?.Transpilers.Count + layout?.Finalizers.Count ?? 0}" +
                $" patches=[{string.Join(" | ", patches)}]");
        }

        static IEnumerable<string> Describe(string kind, IEnumerable<Patch> patches)
        {
            foreach (var patch in patches)
            {
                var method = patch.PatchMethod;
                yield return $"{kind} owner={patch.owner} patch={method.DeclaringType?.FullName}::{method} " +
                    $"assembly={method.Module.Assembly.FullName} mvid={method.Module.ModuleVersionId}";
            }
        }
    }
}
