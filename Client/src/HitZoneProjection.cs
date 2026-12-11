using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class HitZoneProjection : MaskableGraphic, IPointerMoveHandler, IPointerExitHandler, IPointerClickHandler
    {
        internal sealed class Region
        {
            internal string Id;
            internal Vector2[] Hull;
            internal float Depth, Area;
        }

        Region[] regions = Array.Empty<Region>();
        Rect extents;
        string selected, hovered;
        Action<string> select, hover;

        internal void Bind(NativeHitZoneCatalog catalog, ImpactApproach approach, bool head,
            string current, Action<string> onSelect, Action<string> onHover)
        {
            selected = current;
            select = onSelect;
            hover = onHover;
            var zones = catalog.Zones.ToDictionary(zone => zone.Id, StringComparer.Ordinal);
            var ids = catalog.BodyShapeZones();
            var samples = catalog.ShapeSamples();
            var outward = NativeHitZoneCatalog.ApproachVector(approach);
            var right = Vector3.Cross(outward, approach == ImpactApproach.Above ? Vector3.forward : Vector3.up).normalized;
            var up = Vector3.Cross(right, outward);
            regions = ids.Select((id, index) => new { id, index }).Where(part => VisibleZone(zones[part.id], head))
                .Select(part =>
                {
                    var shapes = samples[part.index];
                    var hull = Hull(shapes.Select(point => new Vector2(Vector3.Dot(point, right), Vector3.Dot(point, up))));
                    float area = 0;
                    for (int i = 0; i < hull.Length; i++) area += Cross(hull[i], hull[(i + 1) % hull.Length]);
                    return new Region { Id = part.id, Hull = hull, Area = Mathf.Abs(area), Depth = shapes.Max(point => Vector3.Dot(point, outward)) };
                }).Where(region => region.Hull.Length > 2 && region.Area > .00001f)
                .OrderBy(region => region.Id == "HeadCommon" ? float.NegativeInfinity : region.Depth).ToArray();
            if (regions.Length > 0)
            {
                var all = regions.SelectMany(region => region.Hull).ToArray();
                extents = Rect.MinMaxRect(all.Min(point => point.x), all.Min(point => point.y), all.Max(point => point.x), all.Max(point => point.y));
            }
            SetVerticesDirty();
        }

        internal static bool VisibleZone(HitZoneDescriptor zone, bool head)
        {
            if (head) return zone.BodyPart == "Head";
            if (zone.BodyPart == "Head") return zone.Id == "HeadCommon";
            return zone.BodyPart != "LeftArm" && zone.BodyPart != "RightArm" &&
                zone.BodyPart != "LeftLeg" && zone.BodyPart != "RightLeg";
        }

        static Vector2[] Hull(IEnumerable<Vector2> points)
        {
            var sorted = points.Distinct().OrderBy(point => point.x).ThenBy(point => point.y).ToArray();
            if (sorted.Length <= 2) return sorted;
            var hull = new List<Vector2>();
            foreach (var point in sorted) Append(hull, point, 0);
            int lower = hull.Count - 1;
            for (int i = sorted.Length - 2; i >= 0; i--) Append(hull, sorted[i], lower);
            hull.RemoveAt(hull.Count - 1);
            return hull.ToArray();
        }

        static void Append(List<Vector2> hull, Vector2 point, int limit)
        {
            while (hull.Count >= limit + 2 && Cross(hull[hull.Count - 1] - hull[hull.Count - 2], point - hull[hull.Count - 1]) <= 0)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }

        static float Cross(Vector2 left, Vector2 right) => left.x * right.y - left.y * right.x;
        float Fit => Mathf.Max(.0001f, Mathf.Min((rectTransform.rect.width - 22) / Mathf.Max(.001f, extents.width),
            (rectTransform.rect.height - 22) / Mathf.Max(.001f, extents.height)));
        Vector2 Screen(Vector2 point) => rectTransform.rect.center + (point - extents.center) * Fit;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var region in regions)
                Polygon(mesh, region, region.Id == selected ? GraphUi.Accent :
                    region.Id == hovered ? GraphUi.Muted : (Color)new Color32(106, 118, 110, 255));
            foreach (var region in regions.Where(region => region.Id == selected))
                Outline(mesh, region, Color.white);
        }

        void Polygon(VertexHelper mesh, Region region, Color32 fill)
        {
            int start = mesh.currentVertCount;
            foreach (var vertex in region.Hull) mesh.AddVert(Screen(vertex), fill, Vector2.zero);
            for (int i = 1; i < region.Hull.Length - 1; i++) mesh.AddTriangle(start, start + i, start + i + 1);
            Outline(mesh, region, GraphUi.Background);
        }

        void Outline(VertexHelper mesh, Region region, Color32 ink)
        {
            for (int i = 0; i < region.Hull.Length; i++)
            {
                Vector2 a = Screen(region.Hull[i]), b = Screen(region.Hull[(i + 1) % region.Hull.Length]);
                var n = Vector2.Perpendicular((b - a).normalized);
                int start = mesh.currentVertCount;
                mesh.AddVert(a - n, ink, Vector2.zero); mesh.AddVert(a + n, ink, Vector2.zero);
                mesh.AddVert(b + n, ink, Vector2.zero); mesh.AddVert(b - n, ink, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        string At(PointerEventData pointer)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, pointer.position, pointer.enterEventCamera, out var local))
                return null;
            return HitTest((local - rectTransform.rect.center) / Fit + extents.center);
        }

        string HitTest(Vector2 point)
        {
            for (int index = regions.Length - 1; index >= 0; index--)
            {
                var region = regions[index];
                bool inside = true;
                for (int i = 0; inside && i < region.Hull.Length; i++)
                {
                    var a = region.Hull[i];
                    inside = Cross(region.Hull[(i + 1) % region.Hull.Length] - a, point - a) >= 0;
                }
                if (inside) return region.Id;
            }
            return null;
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal Vector2 ProbePoint(string id)
        {
            var canvas = GetComponentInParent<Canvas>().rootCanvas;
            for (int y = 1; y < 100; y++)
            for (int x = 1; x < 100; x++)
            {
                var sample = new Vector2(extents.xMin + extents.width * x / 100, extents.yMin + extents.height * y / 100);
                if (HitTest(sample) != id) continue;
                return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                    rectTransform.TransformPoint(Screen(sample)));
            }
            throw new InvalidOperationException("No visible projected point for " + id);
        }
#endif

        void SetHover(string id)
        {
            if (id == hovered) return;
            hovered = id;
            hover(id);
            SetVerticesDirty();
        }

        public void OnPointerMove(PointerEventData pointer) => SetHover(At(pointer));
        public void OnPointerExit(PointerEventData pointer) => SetHover(null);
        public void OnPointerClick(PointerEventData pointer)
        {
            if (pointer.button == PointerEventData.InputButton.Left && At(pointer) is string id)
                select(id);
        }
    }
}
