using System;

namespace AmmoGraph.Client
{
    [Flags]
    internal enum BallisticCapability
    {
        DirectContact = 1,
        CrossColliderContinuation = 2,
        NativeTrajectory = 4,
        MultipleProjectiles = 8,
        Fragmentation = 16,
        PrefabGeometry = 32
    }

    internal static class BallisticRequirements
    {
        internal static BallisticCapability ForTrajectory(bool crossesColliders, int projectileCount, bool fragments, bool usesPrefab)
        {
            var required = BallisticCapability.NativeTrajectory;
            if (crossesColliders)
                required |= BallisticCapability.CrossColliderContinuation;
            if (projectileCount > 1)
                required |= BallisticCapability.MultipleProjectiles;
            if (fragments)
                required |= BallisticCapability.Fragmentation;
            if (usesPrefab)
                required |= BallisticCapability.PrefabGeometry;
            return required;
        }
    }

    internal sealed class UnsupportedBallisticsException : NotSupportedException
    {
        internal readonly BallisticCapability Required;

        internal UnsupportedBallisticsException(BallisticCapability required, string message) : base(message)
        {
            Required = required;
        }
    }
}
