using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace AmmoGraph.Client
{
    // Used only where a skipped or redirected native resource operation could bypass
    // private ownership. Ordinary ballistic calculations do not use this admission rule.
    internal static class NativePatchBoundary
    {
        internal static bool AllowsObservers(MethodBase native, string own = null, bool allowDurabilityCalculation = false)
        {
            var patches = Harmony.GetPatchInfo(native);
            if (patches == null) return true;
            return patches.Transpilers.Concat(patches.ILManipulators).All(patch => patch.owner == own) &&
                patches.Prefixes.All(patch => patch.owner == own || Observer(patch.PatchMethod, native, allowDurabilityCalculation)) &&
                patches.Finalizers.All(patch => patch.owner == own || Observer(patch.PatchMethod, native, false)) &&
                patches.Postfixes.All(patch => patch.owner == own || allowDurabilityCalculation || Observer(patch.PatchMethod, native, false));
        }

        static bool Observer(MethodInfo method, MethodBase native, bool durabilityInput) =>
            method.IsStatic && method.ReturnType == typeof(void) && method.GetParameters().All(parameter =>
                parameter.Name == "__state" || !parameter.ParameterType.IsByRef && parameter.Name != "__args" ||
                // The durability event redirect does not depend on the numerical damage input.
                // Preserve calculation patches adjusting that value, without allowing the armor
                // component list or the event-producing operation itself to be replaced.
                durabilityInput && parameter.ParameterType == typeof(float).MakeByRefType() &&
                (parameter.Name == "__0" || parameter.Name == native.GetParameters()[0].Name));
    }
}
