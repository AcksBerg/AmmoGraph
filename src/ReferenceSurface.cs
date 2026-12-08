using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal enum ReferenceSurfaceHit { Visible, Invisible, Unavailable }

    internal sealed class ReferenceSurface
    {
        const string NativeOpaque = "p0/Reflective/Bumped Specular SMap_Decal";
        static readonly HashSet<string> HeatOverrides = new HashSet<string>(StringComparer.Ordinal)
            { "_HeatSize", "_HeatTemp", "_HeatCenter", "_Temperature", "_Temperature2", "_HeatVisibleFactor", "_HeatThermalFactor", "_HeatVisible" };
        readonly Renderer renderer;
        readonly Mesh mesh;
        readonly int[] triangles;
        readonly bool[] verifiedVertices;
        readonly bool rigidBound;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        internal ReferenceSurface(Renderer renderer, Mesh mesh, IReadOnlyDictionary<Transform, Matrix4x4> bones)
        {
            this.renderer = renderer;
            this.mesh = mesh;
            if (mesh == null || !mesh.isReadable) return;
            if (Enumerable.Range(0, mesh.subMeshCount).Any(index => mesh.GetTopology(index) != MeshTopology.Triangles)) return;
            triangles = mesh.triangles;
            if (renderer is SkinnedMeshRenderer skin)
                verifiedVertices = VerifiedVertices(skin, bones);
            else if (renderer is MeshRenderer)
            {
                for (var node = renderer.transform; node != null; node = node.parent)
                    if (bones.ContainsKey(node)) { rigidBound = true; break; }
            }
        }

        static bool[] VerifiedVertices(SkinnedMeshRenderer skin, IReadOnlyDictionary<Transform, Matrix4x4> bones)
        {
            var source = skin.sharedMesh;
            if (source == null || !source.isReadable) return null;
            var rig = skin.bones;
            var indices = rig.Select(bone => bone != null && bones.ContainsKey(bone)).ToArray();
            var counts = source.GetBonesPerVertex();
            var weights = source.GetAllBoneWeights();
            if (counts.Length != source.vertexCount) return null;
            var result = new bool[counts.Length];
            int current = 0;
            for (int vertex = 0; vertex < counts.Length; vertex++)
            {
                int count = counts[vertex];
                if (count > weights.Length - current) return null;
                bool bound = count != 0;
                for (int i = 0; i < count; i++)
                {
                    var weight = weights[current++];
                    int bone = weight.boneIndex;
                    if (weight.weight > 0 && (bone < 0 || bone >= indices.Length || !indices[bone])) bound = false;
                }
                result[vertex] = bound;
            }
            return result;
        }

        internal ReferenceSurfaceHit Inspect(RaycastHit hit)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.forceRenderingOff)
                return ReferenceSurfaceHit.Invisible;
            if (triangles == null || hit.triangleIndex < 0 || hit.triangleIndex >= triangles.Length / 3)
                return ReferenceSurfaceHit.Unavailable;
            var materials = renderer.sharedMaterials;
            if (materials.Length != mesh.subMeshCount) return ReferenceSurfaceHit.Unavailable;
            int triangle = hit.triangleIndex;
            for (int submesh = 0; submesh < materials.Length; submesh++)
            {
                int count = (int)mesh.GetIndexCount(submesh) / 3;
                if (triangle >= count) { triangle -= count; continue; }
                if (!VerifiedOverrides(materials[submesh], submesh)) return ReferenceSurfaceHit.Unavailable;
                var mode = Sample(materials[submesh], hit.textureCoord, out _);
                if (mode == ReferenceSurfaceHit.Invisible)
                {
                    // A scene ray reports only the near triangle of this collider. Skip it only
                    // when every submesh is uniformly invisible, so deeper triangles cannot be lost.
                    return Enumerable.Range(0, materials.Length).All(index => VerifiedOverrides(materials[index], index) &&
                        Sample(materials[index], hit.textureCoord, out bool uniform) == ReferenceSurfaceHit.Invisible && uniform)
                        ? ReferenceSurfaceHit.Invisible : ReferenceSurfaceHit.Unavailable;
                }
                int i = hit.triangleIndex * 3;
                bool bound = rigidBound || verifiedVertices != null && Verified(triangles[i]) && Verified(triangles[i + 1]) && Verified(triangles[i + 2]);
                return mode == ReferenceSurfaceHit.Visible && bound ? mode : ReferenceSurfaceHit.Unavailable;
            }
            return ReferenceSurfaceHit.Unavailable;
        }

        bool Verified(int vertex) => vertex >= 0 && vertex < verifiedVertices.Length && verifiedVertices[vertex];

        bool VerifiedOverrides(Material material, int index)
        {
            if (!renderer.HasPropertyBlock()) return true;
            renderer.GetPropertyBlock(block, index);
            if (block.isEmpty) renderer.GetPropertyBlock(block);
            if (block.isEmpty) return true;
            var shader = material?.shader;
            if (shader == null || shader.name != NativeOpaque) return false;
            // Stock character skinning adds HotObject's declared thermal properties to the visible opaque pass.
            for (int i = 0; i < shader.GetPropertyCount(); i++)
                if (block.HasProperty(shader.GetPropertyNameId(i)) && !HeatOverrides.Contains(shader.GetPropertyName(i))) return false;
            return true;
        }

        internal string Diagnostics(int triangle)
        {
            int i = triangle * 3;
            string bound = verifiedVertices == null || i < 0 || triangles == null || i + 2 >= triangles.Length
                ? rigidBound.ToString() : $"{Verified(triangles[i])}/{Verified(triangles[i + 1])}/{Verified(triangles[i + 2])}";
            var overrides = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(overrides);
            var shader = renderer.sharedMaterial?.shader;
            var properties = shader == null ? Array.Empty<string>() : Enumerable.Range(0, shader.GetPropertyCount())
                .Where(index => overrides.HasProperty(shader.GetPropertyNameId(index)))
                .Select(index => shader.GetPropertyName(index)).ToArray();
            return $"override block {renderer.HasPropertyBlock()} [{string.Join(",", properties)}], material slots {renderer.sharedMaterials.Length}, submeshes {mesh?.subMeshCount}, bound vertices {bound}";
        }

        static ReferenceSurfaceHit Sample(Material material, Vector2 uv, out bool uniform)
        {
            uniform = false;
            if (material == null || material.shader == null || !material.shader.isSupported)
                return ReferenceSurfaceHit.Unavailable;
            string shader = material.shader.name;
            string type = material.GetTag("RenderType", false, "");
            if (shader == NativeOpaque && type == "Opaque" && material.renderQueue == 2000 && !material.IsKeywordEnabled("_ALPHATEST_ON"))
                return ReferenceSurfaceHit.Visible;

            bool cutout = (shader == "Legacy Shaders/Transparent/Cutout/Diffuse" || shader == "Unlit/Transparent Cutout") &&
                type == "TransparentCutout" && material.renderQueue == 2450 && material.HasProperty("_Cutoff");
            bool sprite = shader == "Sprites/Default" && type == "Transparent" && material.renderQueue == 3000 &&
                !material.IsKeywordEnabled("ETC1_EXTERNAL_ALPHA") && !material.IsKeywordEnabled("PIXELSNAP_ON");
            if ((!cutout && !sprite) || !(material.mainTexture is Texture2D texture) || !texture.isReadable ||
                texture.format != TextureFormat.RGBA32 || texture.mipmapCount != 1)
                return ReferenceSurfaceHit.Unavailable;

            uniform = texture.width == 1 && texture.height == 1;
            if (!uniform && (texture.filterMode != FilterMode.Point || texture.wrapModeU != TextureWrapMode.Clamp ||
                texture.wrapModeV != TextureWrapMode.Clamp)) return ReferenceSurfaceHit.Unavailable;
            uv = Vector2.Scale(uv, material.mainTextureScale) + material.mainTextureOffset;
            int x = Mathf.Clamp(Mathf.FloorToInt(uv.x * texture.width), 0, texture.width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(uv.y * texture.height), 0, texture.height - 1);
            float alpha = texture.GetPixel(x, y).a;
            if (sprite) return alpha == 0 ? ReferenceSurfaceHit.Invisible : ReferenceSurfaceHit.Unavailable;
            if (material.HasProperty("_Color")) alpha *= material.color.a;
            float cutoff = material.GetFloat("_Cutoff");
            if (Mathf.Abs(alpha - cutoff) < 1f / 255f) return ReferenceSurfaceHit.Unavailable;
            return alpha < cutoff ? ReferenceSurfaceHit.Invisible : ReferenceSurfaceHit.Visible;
        }
    }
}
