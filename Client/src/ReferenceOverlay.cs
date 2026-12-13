using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    // Commands are attached only to the private camera's final color pass. No Renderer,
    // Collider or GameObject is created for the overlay.
    internal sealed class ReferenceOverlay : IDisposable
    {
        internal static readonly Color PlateColor = new Color32(101, 225, 233, 255);
        internal readonly CommandBuffer Commands = new CommandBuffer { name = "AmmoGraph reference overlays" };
        readonly Dictionary<Collider, Mesh> outlines = new Dictionary<Collider, Mesh>();
        readonly MaterialPropertyBlock color = new MaterialPropertyBlock();
        Material material;
        Mesh marker;

        internal int MeshCount => outlines.Count + (marker != null ? 1 : 0);
        internal int MaterialCount => material != null ? 1 : 0;

        void Draw(Mesh mesh, Matrix4x4 matrix, Color ink)
        {
            if (material == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null || !shader.isSupported)
                    throw new NotSupportedException("The private reference overlay shader is unavailable");
                material = new Material(shader);
                material.SetInt("_ZTest", (int)CompareFunction.Always);
                material.SetInt("_ZWrite", 0);
                material.SetInt("_Cull", (int)CullMode.Off);
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }
            color.SetColor("_Color", ink);
            Commands.DrawMesh(mesh, matrix, material, 0, 0, color);
        }

        internal void DrawMarker(Transform actor, PreciseTargetSelection target, Transform view, float zoom)
        {
            if (marker == null) marker = MarkerMesh();
            var point = target.MarkerAnchor;
            var direction = target.RayDirection;
            var outward = -new Vector3(direction.X, direction.Y, direction.Z).normalized;
            var center = new Vector3(point.X, point.Y, point.Z) + outward * .001f;
            var matrix = actor.localToWorldMatrix * Matrix4x4.TRS(center, Quaternion.FromToRotation(Vector3.forward, outward), Vector3.one);
            if (zoom > 1)
            {
                // Scale the image around the anchor's sightline while preserving marker depth and perspective.
                var anchor = view.InverseTransformPoint(matrix.GetColumn(3));
                float inverseZoom = 1 / zoom;
                var correction = Matrix4x4.identity;
                correction.m00 = correction.m11 = inverseZoom;
                correction.m02 = (1 - inverseZoom) * anchor.x / anchor.z;
                correction.m12 = (1 - inverseZoom) * anchor.y / anchor.z;
                matrix = view.localToWorldMatrix * Matrix4x4.Translate(anchor) * correction * Matrix4x4.Translate(-anchor) *
                    view.worldToLocalMatrix * matrix;
            }
            Draw(marker, matrix, new Color32(228, 71, 64, 255));
        }

        internal void DrawOutline(Collider[] shapes, Transform actor, Color ink)
        {
            var shape = shapes[0];
            if (!outlines.TryGetValue(shape, out var mesh))
            {
                if (shapes.Length == 1) mesh = OutlineMesh(shape);
                else
                {
                    if (shapes.Any(part => !(part is BoxCollider)))
                        throw new NotSupportedException("Compound protection outlines require verified box colliders");
                    var edges = CompoundPlateOutline.Edges(shapes.Cast<BoxCollider>().ToArray(), actor);
                    if (edges.Count == 0) throw new NotSupportedException("The compound protection zone has no verifiable outer edges");
                    mesh = CreateMesh("AmmoGraph compound protection outline", edges, Enumerable.Range(0, edges.Count).ToList(), MeshTopology.Lines);
                }
                outlines.Add(shape, mesh);
            }
            Draw(mesh, (shapes.Length == 1 ? shape.transform : actor).localToWorldMatrix, ink);
        }

        internal void ClearOutlines()
        {
            foreach (var mesh in outlines.Values) Object.Destroy(mesh);
            outlines.Clear();
        }

        public void Dispose()
        {
            Commands.Release();
            ClearOutlines();
            if (marker != null) Object.Destroy(marker);
            if (material != null) Object.Destroy(material);
        }

        static Mesh OutlineMesh(Collider collider)
        {
            var points = new List<Vector3>();
            var indices = new List<int>();
            if (collider is BoxCollider box)
            {
                for (int corner = 0; corner < 8; corner++)
                    points.Add(box.center + Vector3.Scale(box.size * .5f,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                for (int corner = 0; corner < 8; corner++)
                    for (int axis = 1; axis <= 4; axis <<= 1)
                        if ((corner & axis) == 0) { indices.Add(corner); indices.Add(corner | axis); }
            }
            else if (collider is SphereCollider sphere)
            {
                Circle(sphere.center, Vector3.up, Vector3.right, sphere.radius, points, indices);
                Circle(sphere.center, Vector3.up, Vector3.forward, sphere.radius, points, indices);
                Circle(sphere.center, Vector3.right, Vector3.forward, sphere.radius, points, indices);
            }
            else if (collider is CapsuleCollider capsule)
            {
                var axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                var side = capsule.direction == 0 ? Vector3.up : Vector3.right;
                var other = Vector3.Cross(axis, side);
                float straight = Mathf.Max(0, capsule.height * .5f - capsule.radius);
                Circle(capsule.center + axis * straight, side, other, capsule.radius, points, indices);
                Circle(capsule.center - axis * straight, side, other, capsule.radius, points, indices);
                CapsuleSide(capsule.center, axis, side, straight, capsule.radius, points, indices);
                CapsuleSide(capsule.center, axis, other, straight, capsule.radius, points, indices);
            }
            else throw new NotSupportedException("Unsupported reference outline primitive " + collider.GetType().Name);
            return CreateMesh("AmmoGraph protection outline", points, indices, MeshTopology.Lines);
        }

        static void Circle(Vector3 center, Vector3 x, Vector3 y, float radius, List<Vector3> points, List<int> indices)
        {
            int start = points.Count;
            const int segments = 32;
            for (int i = 0; i < segments; i++)
            {
                float angle = 2 * Mathf.PI * i / segments;
                points.Add(center + radius * (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)));
                indices.Add(start + i);
                indices.Add(start + (i + 1) % segments);
            }
        }

        static void CapsuleSide(Vector3 center, Vector3 axis, Vector3 side, float straight, float radius,
            List<Vector3> points, List<int> indices)
        {
            int start = points.Count;
            const int half = 16;
            for (int end = 0; end < 2; end++)
                for (int i = 0; i <= half; i++)
                {
                    float angle = Mathf.PI * (i / (float)half + end);
                    points.Add(center + axis * (radius * Mathf.Sin(angle) + (end == 0 ? straight : -straight)) +
                        side * (radius * Mathf.Cos(angle)));
                }
            for (int i = 0; i < 2 * (half + 1); i++)
            {
                indices.Add(start + i);
                indices.Add(start + (i + 1) % (2 * (half + 1)));
            }
        }

        static Mesh MarkerMesh()
        {
            var points = new List<Vector3>();
            var triangles = new List<int>();
            const int radial = 40, section = 8;
            const float ring = .041f, thickness = .004f, stem = .067f;
            for (int i = 0; i < radial; i++)
            {
                float angle = 2 * Mathf.PI * i / radial;
                var outward = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                for (int j = 0; j < section; j++)
                {
                    float sweep = 2 * Mathf.PI * j / section;
                    points.Add(outward * (ring + thickness * Mathf.Cos(sweep)) + Vector3.forward * (thickness * Mathf.Sin(sweep)));
                    Quad(triangles, i * section + j, (i + 1) % radial * section + j,
                        (i + 1) % radial * section + (j + 1) % section, i * section + (j + 1) % section);
                }
            }
            int start = points.Count;
            const int sides = 16, capSteps = 5;
            for (int row = 0; row <= capSteps + 1; row++)
            {
                float arc = Mathf.Max(0, row - 1) * Mathf.PI * .5f / capSteps;
                float radius = .006f * Mathf.Cos(arc);
                float z = row == 0 ? 0 : stem + .006f * Mathf.Sin(arc);
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2 * Mathf.PI * i / sides;
                    points.Add(new Vector3(radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), z));
                    if (row > 0) Quad(triangles, start + (row - 1) * sides + i, start + row * sides + i,
                        start + row * sides + (i + 1) % sides, start + (row - 1) * sides + (i + 1) % sides);
                }
            }
            return CreateMesh("AmmoGraph spatial hit marker", points, triangles, MeshTopology.Triangles);
        }

        static void Quad(List<int> indices, int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }

        static Mesh CreateMesh(string name, List<Vector3> points, List<int> indices, MeshTopology topology)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            var white = new Color32[points.Count];
            for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            mesh.colors32 = white;
            mesh.SetIndices(indices.ToArray(), topology, 0);
            return mesh;
        }
    }
}
