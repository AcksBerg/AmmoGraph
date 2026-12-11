using UnityEngine;

namespace AmmoGraph.Client
{
    internal enum ReferencePickReason
    {
        Input, Readiness, Revision, Pose, QueryCapacity, NoVisibleMesh, UnknownOccluder,
        MeshTopology, MaterialSlots, MaterialOverrides, Material, Alpha, Depth, Binding, NoBody, AmbiguousBody, Correspondence
    }

    // Allocated only for a deliberate selection with lifecycle diagnostics enabled.
    internal sealed class ReferencePickReport
    {
        internal ReferencePickReason Reason;
        internal ReferenceSurface Surface;
        internal Renderer UnknownRenderer;
        internal int Triangle = -1;
        internal ReferenceDepth? Depth;
        internal float? VisualDistance, BodyDistance;
        internal string Body, OtherBody;
    }
}
