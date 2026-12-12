using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AmmoGraph.Client
{
    // Extract the creases of the union of the native boxes. Each box retains its
    // own collider, and this calculation is used only to draw the outline.
    internal static class CompoundPlateOutline
    {
        const float Tolerance = .00008f;
        static readonly int[][] Faces =
        {
            new[] { 0, 4, 6, 2 }, new[] { 1, 3, 7, 5 },
            new[] { 0, 1, 5, 4 }, new[] { 2, 6, 7, 3 },
            new[] { 0, 2, 3, 1 }, new[] { 4, 5, 7, 6 }
        };

        internal static List<Vector3> Edges(IReadOnlyList<BoxCollider> boxes, Transform frame)
        {
            var solids = boxes.Select(box => new Solid(box, frame.worldToLocalMatrix)).ToArray();
            var boundary = new List<Edge>();
            for (int i = 0; i < solids.Length; i++)
            foreach (var face in solids[i].Sides)
            {
                var exposed = new List<List<Vector3>> { face.Polygon };
                for (int j = 0; j < solids.Length && exposed.Count > 0; j++)
                {
                    if (i == j || i < j && solids[j].Sides.Any(side => face.CoplanarFacing(side))) continue;
                    exposed = exposed.SelectMany(polygon => Subtract(polygon, solids[j])).ToList();
                }
                foreach (var polygon in exposed)
                    for (int vertex = 0; vertex < polygon.Count; vertex++)
                    {
                        var first = polygon[vertex];
                        var second = polygon[(vertex + 1) % polygon.Count];
                        if ((first - second).sqrMagnitude > Tolerance * Tolerance)
                            boundary.Add(new Edge(first, second, face.Normal));
                    }
            }
            return Creases(boundary);
        }

        static IEnumerable<List<Vector3>> Subtract(List<Vector3> polygon, Solid solid)
        {
            var remaining = polygon;
            foreach (var side in solid.Sides)
            {
                List<Vector3> inside, outside;
                Split(remaining, side, out inside, out outside);
                if (outside.Count >= 3) yield return outside;
                if (inside.Count < 3) yield break;
                remaining = inside;
            }
        }

        static void Split(List<Vector3> points, Face side, out List<Vector3> inside, out List<Vector3> outside)
        {
            inside = new List<Vector3>();
            outside = new List<Vector3>();
            var previous = points[points.Count - 1];
            float previousDistance = side.Distance(previous);
            foreach (var current in points)
            {
                float distance = side.Distance(current);
                bool outward = distance > Tolerance;
                if (outward != (previousDistance > Tolerance))
                {
                    float t = previousDistance / (previousDistance - distance);
                    var crossing = Vector3.Lerp(previous, current, t);
                    inside.Add(crossing);
                    outside.Add(crossing);
                }
                if (outward) outside.Add(current);
                else inside.Add(current);
                previous = current;
                previousDistance = distance;
            }
        }

        static List<Vector3> Creases(IReadOnlyList<Edge> boundary)
        {
            var points = new List<Vector3>();
            var written = new HashSet<(Vector3Int, Vector3Int)>();
            foreach (var edge in boundary)
            {
                var limits = new List<float> { 0, edge.Length };
                var aligned = new List<Span>();
                foreach (var other in boundary)
                {
                    if (!edge.Collinear(other)) continue;
                    float a = Vector3.Dot(other.Start - edge.Start, edge.Direction);
                    float b = Vector3.Dot(other.End - edge.Start, edge.Direction);
                    float start = Mathf.Max(0, Mathf.Min(a, b));
                    float end = Mathf.Min(edge.Length, Mathf.Max(a, b));
                    if (end - start <= Tolerance) continue;
                    limits.Add(start);
                    limits.Add(end);
                    aligned.Add(new Span(start, end, other.Normal));
                }
                limits.Sort();
                for (int index = 1; index < limits.Count; index++)
                {
                    float start = limits[index - 1], end = limits[index];
                    if (end - start <= Tolerance) continue;
                    float middle = (start + end) / 2;
                    if (!aligned.Any(span => span.Start <= middle && span.End >= middle &&
                        Vector3.Dot(edge.Normal, span.Normal) < .9999f)) continue;
                    var first = edge.Start + start * edge.Direction;
                    var second = edge.Start + end * edge.Direction;
                    var firstKey = Key(first);
                    var secondKey = Key(second);
                    if (firstKey == secondKey || written.Contains((secondKey, firstKey)) || !written.Add((firstKey, secondKey))) continue;
                    points.Add(first);
                    points.Add(second);
                }
            }
            return points;
        }

        static Vector3Int Key(Vector3 point) => new Vector3Int(Mathf.RoundToInt(point.x / Tolerance),
            Mathf.RoundToInt(point.y / Tolerance), Mathf.RoundToInt(point.z / Tolerance));

        sealed class Solid
        {
            internal readonly Face[] Sides;

            internal Solid(BoxCollider box, Matrix4x4 worldToFrame)
            {
                var matrix = worldToFrame * box.transform.localToWorldMatrix;
                var points = new Vector3[8];
                for (int corner = 0; corner < 8; corner++)
                    points[corner] = matrix.MultiplyPoint3x4(box.center + Vector3.Scale(box.size * .5f,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                var center = matrix.MultiplyPoint3x4(box.center);
                Sides = Faces.Select(face => new Face(face.Select(corner => points[corner]).ToList(), center)).ToArray();
            }
        }

        readonly struct Face
        {
            internal readonly List<Vector3> Polygon;
            internal readonly Vector3 Normal;
            readonly float offset;

            internal Face(List<Vector3> points, Vector3 center)
            {
                Polygon = points;
                var normal = Vector3.Cross(points[1] - points[0], points[2] - points[0]).normalized;
                Normal = Vector3.Dot(normal, center - points[0]) > 0 ? -normal : normal;
                offset = Vector3.Dot(Normal, points[0]);
            }

            internal float Distance(Vector3 point) => Vector3.Dot(Normal, point) - offset;
            internal bool CoplanarFacing(Face other) =>
                Vector3.Dot(Normal, other.Normal) > .99999f && Mathf.Abs(offset - other.offset) < Tolerance;
        }

        readonly struct Edge
        {
            internal readonly Vector3 Start, End, Normal, Direction;
            internal readonly float Length;

            internal Edge(Vector3 start, Vector3 end, Vector3 normal)
            {
                Start = start;
                End = end;
                Normal = normal;
                var delta = end - start;
                Length = delta.magnitude;
                Direction = delta / Length;
            }

            internal bool Collinear(Edge other) =>
                Vector3.Cross(Direction, other.Start - Start).sqrMagnitude <= Tolerance * Tolerance &&
                Vector3.Cross(Direction, other.End - Start).sqrMagnitude <= Tolerance * Tolerance;
        }

        readonly struct Span
        {
            internal readonly float Start, End;
            internal readonly Vector3 Normal;

            internal Span(float start, float end, Vector3 normal)
            {
                Start = start;
                End = end;
                Normal = normal;
            }
        }
    }
}
