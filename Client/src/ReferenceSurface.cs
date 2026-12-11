using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace AmmoGraph.Client
{
    internal enum ReferenceSurfaceHit { Visible, Invisible, Unavailable, NeedsDepth }

    internal sealed class ReferenceSurface
    {
        const string NativeDither = "Transparent/DepthZwriteDithered";
        const string NativeOpaque = "p0/Reflective/Bumped Specular SMap_Decal";
        const string NativePlain = "p0/Reflective/Bumped Specular SMap";
        static readonly HashSet<string> HeatOverrides = new HashSet<string>(StringComparer.Ordinal)
            { "_HeatSize", "_HeatTemp", "_HeatCenter", "_Temperature", "_Temperature2", "_HeatVisibleFactor", "_HeatThermalFactor", "_HeatVisible" };
        readonly Renderer renderer;
        readonly Mesh mesh;
        readonly int[] triangles;
        readonly bool[] verifiedVertices;
        readonly bool rigidBound, hasSourceUvs;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        internal ReferenceSurface(Renderer renderer, Mesh mesh, IReadOnlyDictionary<Transform, Matrix4x4> bones, bool hasSourceUvs = true)
        {
            this.renderer = renderer;
            this.mesh = mesh;
            if (mesh == null || !mesh.isReadable) return;
            this.hasSourceUvs = hasSourceUvs && mesh.HasVertexAttribute(VertexAttribute.TexCoord0);
            if (Enumerable.Range(0, mesh.subMeshCount).Any(index => mesh.GetTopology(index) != MeshTopology.Triangles)) return;
            triangles = mesh.triangles;
            if (renderer is SkinnedMeshRenderer skin)
            {
                try { verifiedVertices = VerifiedVertices(skin, bones); }
                catch (Exception error) when (error is InvalidOperationException || error is ArgumentException ||
                    error is NotSupportedException || error is UnityException) { }
            }
            else if (renderer is MeshRenderer)
            {
                for (var node = renderer.transform; node != null; node = node.parent)
                    if (bones.ContainsKey(node)) { rigidBound = true; break; }
            }
        }

        static bool[] VerifiedVertices(SkinnedMeshRenderer skin, IReadOnlyDictionary<Transform, Matrix4x4> bones)
        {
            var source = skin.sharedMesh;
            if (source == null) return null;
            var rig = skin.bones;
            var indices = rig.Select(bone => bone != null && bones.ContainsKey(bone)).ToArray();
            // The installed Unity exposes skin influence arrays independently of CPU vertex-buffer readability.
            var counts = source.GetBonesPerVertex();
            var weights = source.GetAllBoneWeights();
            if (!counts.IsCreated || !weights.IsCreated || counts.Length != source.vertexCount) return null;
            var result = new bool[counts.Length];
            int current = 0;
            for (int vertex = 0; vertex < counts.Length; vertex++)
            {
                int count = counts[vertex];
                if (count > weights.Length - current) return null;
                bool bound = count != 0, weighted = false;
                for (int i = 0; i < count; i++)
                {
                    var weight = weights[current++];
                    int bone = weight.boneIndex;
                    if (float.IsNaN(weight.weight) || float.IsInfinity(weight.weight) || weight.weight < 0) bound = false;
                    if (weight.weight > 0)
                    {
                        weighted = true;
                        if (bone < 0 || bone >= indices.Length || !indices[bone]) bound = false;
                    }
                }
                result[vertex] = bound && weighted;
            }
            return current == weights.Length ? result : null;
        }

        internal Renderer Renderer => renderer;
        internal ReferenceSurfaceHit Inspect(RaycastHit hit) => Inspect(hit, out _);

        internal ReferenceSurfaceHit Inspect(RaycastHit hit, out ReferencePickReason reason)
        {
            reason = ReferencePickReason.MeshTopology;
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.forceRenderingOff)
                return ReferenceSurfaceHit.Invisible;
            if (triangles == null || hit.triangleIndex < 0 || hit.triangleIndex >= triangles.Length / 3)
                return ReferenceSurfaceHit.Unavailable;
            var materials = renderer.sharedMaterials;
            int submesh = Submesh(hit.triangleIndex);
            reason = ReferencePickReason.MaterialSlots;
            if (materials.Length != mesh.subMeshCount || submesh < 0) return ReferenceSurfaceHit.Unavailable;
            reason = ReferencePickReason.MaterialOverrides;
            if (!VerifiedOverrides(materials[submesh], submesh)) return ReferenceSurfaceHit.Unavailable;
            var selected = materials[submesh];
            reason = ReferencePickReason.Material;
            if (!hasSourceUvs && (selected == null || !Opaque(selected) && !Dithered(selected)))
                return ReferenceSurfaceHit.Unavailable;
            var uv = hasSourceUvs && selected != null && !Opaque(selected) && !Dithered(selected)
                ? hit.textureCoord : default;
            var mode = Sample(selected, uv, out _, out reason);
            if (mode == ReferenceSurfaceHit.Invisible)
            {
                // A scene ray reports only the near triangle of this collider. Skip it only
                // when every submesh is uniformly invisible, so deeper triangles cannot be lost.
                reason = ReferencePickReason.Alpha;
                return Enumerable.Range(0, materials.Length).All(index => VerifiedOverrides(materials[index], index) &&
                    Sample(materials[index], uv, out bool uniform, out _) == ReferenceSurfaceHit.Invisible && uniform)
                    ? ReferenceSurfaceHit.Invisible : ReferenceSurfaceHit.Unavailable;
            }
            if (mode == ReferenceSurfaceHit.Unavailable) return mode;
            int i = hit.triangleIndex * 3;
            reason = ReferencePickReason.Binding;
            return rigidBound || verifiedVertices != null && Verified(triangles[i]) && Verified(triangles[i + 1]) &&
                Verified(triangles[i + 2]) ? mode : ReferenceSurfaceHit.Unavailable;
        }

        int Submesh(int triangle)
        {
            if (triangle < 0 || mesh == null) return -1;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int count = (int)mesh.GetIndexCount(submesh) / 3;
                if (triangle < count) return submesh;
                triangle -= count;
            }
            return -1;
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
            var source = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            return Describe(renderer, mesh, Submesh(triangle), triangle) +
                $" source_mesh={source?.name} source_readable={source?.isReadable} binding={bound}";
        }

        internal static string Describe(Renderer renderer, Mesh mesh, int submesh = -1, int triangle = -1)
        {
            if (renderer == null) return "renderer=unavailable";
            var materials = renderer.sharedMaterials;
            var material = submesh >= 0 && submesh < materials.Length ? materials[submesh] : renderer.sharedMaterial;
            var overrides = new MaterialPropertyBlock();
            if (submesh >= 0 && submesh < materials.Length) renderer.GetPropertyBlock(overrides, submesh);
            if (overrides.isEmpty) renderer.GetPropertyBlock(overrides);
            var shader = material?.shader;
            var properties = shader == null ? Array.Empty<string>() : Enumerable.Range(0, shader.GetPropertyCount())
                .Where(index => overrides.HasProperty(shader.GetPropertyNameId(index)))
                .Select(index => shader.GetPropertyName(index)).ToArray();
            var lod = renderer.GetComponentInParent<LODGroup>()?.GetLODs();
            int? indexOfLod = lod == null ? (int?)null : Array.FindIndex(lod, level => level.renderers.Contains(renderer));
            var texture = material?.mainTexture as Texture2D;
            return $"renderer={renderer.name} mesh={mesh?.name} mesh_readable={mesh?.isReadable} lod={indexOfLod} " +
                $"material={material?.name} shader={shader?.name} queue={material?.renderQueue} render_type={material?.GetTag("RenderType", false, "")} " +
                $"triangle={triangle} submesh={submesh}/{mesh?.subMeshCount} materials={materials.Length} " +
                $"texture={texture?.format} texture_readable={texture?.isReadable} texture_filter={texture?.filterMode} mips={texture?.mipmapCount} " +
                $"overrides={renderer.HasPropertyBlock()}[{string.Join(",", properties)}]";
        }

        internal static bool CanRecoverRigid(Renderer renderer, IReadOnlyDictionary<Transform, Matrix4x4> bones)
        {
            // The recovered query data carries positions and indices only. These material families
            // use either no alpha test or the actual rendered depth, so the query needs no source UVs.
            if (!(renderer is MeshRenderer) || renderer.HasPropertyBlock() ||
                renderer.sharedMaterials.Length == 0 || !renderer.sharedMaterials.All(material => material != null &&
                    (Opaque(material) || Dithered(material)))) return false;
            for (var node = renderer.transform; node != null; node = node.parent)
                if (bones.ContainsKey(node)) return true;
            return false;
        }

        static bool Opaque(Material material) => material.shader != null && material.shader.isSupported &&
            (material.shader.name == NativeOpaque || material.shader.name == NativePlain) &&
            material.GetTag("RenderType", false, "") == "Opaque" && material.renderQueue == 2000 &&
            !material.IsKeywordEnabled("_ALPHATEST_ON");

        static bool Dithered(Material material) => material.shader != null && material.shader.isSupported &&
            material.shader.name == NativeDither && material.GetTag("RenderType", false, "") == "TransparentCutout" &&
            material.renderQueue == 2000;

        static ReferenceSurfaceHit Sample(Material material, Vector2 uv, out bool uniform, out ReferencePickReason reason)
        {
            reason = ReferencePickReason.Material;
            uniform = false;
            if (material == null || material.shader == null || !material.shader.isSupported)
                return ReferenceSurfaceHit.Unavailable;
            string shader = material.shader.name;
            string type = material.GetTag("RenderType", false, "");
            if (Opaque(material))
                return ReferenceSurfaceHit.Visible;

            if (Dithered(material))
                return ReferenceSurfaceHit.NeedsDepth;

            bool cutout = (shader == "Legacy Shaders/Transparent/Cutout/Diffuse" || shader == "Unlit/Transparent Cutout") &&
                type == "TransparentCutout" && material.renderQueue == 2450 && material.HasProperty("_Cutoff");
            bool sprite = shader == "Sprites/Default" && type == "Transparent" && material.renderQueue == 3000 &&
                !material.IsKeywordEnabled("ETC1_EXTERNAL_ALPHA") && !material.IsKeywordEnabled("PIXELSNAP_ON");
            if (!cutout && !sprite) return ReferenceSurfaceHit.Unavailable;
            reason = ReferencePickReason.Alpha;
            if (!(material.mainTexture is Texture2D texture) || !texture.isReadable ||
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
