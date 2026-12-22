using UnityEngine;

namespace AmmoGraph.Client
{
    internal static class ReferenceRenderLayers
    {
        internal static int Occupied(GameObject owned = null, int considered = -1)
        {
            int layers = 0;
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (renderer == null || !renderer.enabled) continue;
                int bit = 1 << renderer.gameObject.layer;
                if ((considered & bit) != 0 && Foreign(renderer, owned)) layers |= bit;
                if ((layers & considered) == considered) return layers;
            }

            // Terrain and world-space CanvasRenderer geometry can also enter a camera's culling mask.
            foreach (var terrain in Terrain.activeTerrains)
            {
                if (terrain == null || !terrain.isActiveAndEnabled) continue;
                int bit = 1 << terrain.gameObject.layer;
                if ((considered & bit) != 0 && Foreign(terrain, owned)) layers |= bit;
                if ((layers & considered) == considered) return layers;
            }
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != null && canvas.isActiveAndEnabled && canvas.renderMode == RenderMode.WorldSpace)
                    foreach (var renderer in canvas.GetComponentsInChildren<CanvasRenderer>(false))
                    {
                        int bit = 1 << renderer.gameObject.layer;
                        if ((considered & bit) != 0 && Foreign(renderer, owned)) layers |= bit;
                        if ((layers & considered) == considered) return layers;
                    }
            return layers;
        }

        static bool Foreign(Component component, GameObject owned) => owned == null || !component.transform.IsChildOf(owned.transform);
    }
}
