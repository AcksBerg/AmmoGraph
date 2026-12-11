using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    internal enum ReferenceDepth { Unavailable, Ahead, AtSurface, Behind }

    internal static class ReferenceDepthProbe
    {
        const float HalfBracket = .0015f;

        internal static ReferenceDepth Compare(Camera camera, RenderTexture target, Vector3 point, System.Func<RenderTexture, bool> render)
        {
            var viewport = camera.WorldToViewportPoint(point);
            if (viewport.z <= camera.nearClipPlane + HalfBracket || viewport.x <= 0 || viewport.x >= 1 ||
                viewport.y <= 0 || viewport.y >= 1) return ReferenceDepth.Unavailable;
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported) return ReferenceDepth.Unavailable;

            var previous = RenderTexture.active;
            RenderTexture scratch = null;
            Material material = null;
            Mesh quad = null;
            Texture2D pixel = null;
            CommandBuffer commands = null;
            bool attached = false;
            try
            {
                scratch = RenderTexture.GetTemporary(target.descriptor);
                material = new Material(shader);
                if (!material.HasProperty("_ZTest") || !material.HasProperty("_ZWrite") || !material.HasProperty("_Color"))
                    return ReferenceDepth.Unavailable;
                material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                material.SetInt("_ZWrite", 0);
                material.SetInt("_Cull", (int)CullMode.Off);
                material.SetInt("_SrcBlend", (int)BlendMode.One);
                material.SetInt("_DstBlend", (int)BlendMode.Zero);
                quad = new Mesh
                {
                    vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(1, 1), new Vector3(-1, 1) },
                    colors = new[] { Color.white, Color.white, Color.white, Color.white },
                    triangles = new[] { 0, 1, 2, 0, 2, 3 }
                };
                int x = Mathf.Clamp(Mathf.FloorToInt(viewport.x * target.width), 0, target.width - 1);
                int y = Mathf.Clamp(Mathf.FloorToInt(viewport.y * target.height), 0, target.height - 1);
                float u = (x + .5f) / target.width, v = (y + .5f) / target.height;
                commands = new CommandBuffer { name = "AmmoGraph owned reference depth check" };
                // The first sample is in front of the model. Subsequent samples overwrite it only
                // where the native depth test passes. They update color, never depth.
                var properties = new MaterialPropertyBlock();
                Plane(commands, properties, camera, quad, material, u, v, camera.nearClipPlane + .005f, Color.red, target.height);
                Plane(commands, properties, camera, quad, material, u, v, viewport.z - HalfBracket, Color.green, target.height);
                Plane(commands, properties, camera, quad, material, u, v, viewport.z + HalfBracket, Color.blue, target.height);
                camera.AddCommandBuffer(CameraEvent.AfterEverything, commands);
                attached = true;
                if (!render(scratch)) return ReferenceDepth.Unavailable;
                RenderTexture.active = scratch;
                pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                pixel.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
                var color = pixel.GetPixel(0, 0);
                if (color.r > .95f && color.g < .02f && color.b < .02f) return ReferenceDepth.Ahead;
                if (color.g > .95f && color.r < .02f && color.b < .02f) return ReferenceDepth.AtSurface;
                if (color.b > .95f && color.r < .02f && color.g < .02f) return ReferenceDepth.Behind;
                return ReferenceDepth.Unavailable;
            }
            finally
            {
                if (attached) camera.RemoveCommandBuffer(CameraEvent.AfterEverything, commands);
                commands?.Release();
                if (scratch != null && RenderTexture.active == scratch) RenderTexture.active = previous;
                if (scratch != null) RenderTexture.ReleaseTemporary(scratch);
                if (quad != null) Object.Destroy(quad);
                if (material != null) Object.Destroy(material);
                if (pixel != null) Object.Destroy(pixel);
            }
        }

        static void Plane(CommandBuffer buffer, MaterialPropertyBlock properties, Camera camera, Mesh quad, Material material,
            float u, float v, float depth, Color color, int height)
        {
            float radius = 4 * depth * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) / height;
            var center = camera.ViewportToWorldPoint(new Vector3(u, v, depth));
            properties.SetColor("_Color", color);
            buffer.DrawMesh(quad, Matrix4x4.TRS(center, camera.transform.rotation, new Vector3(radius, radius, 1)),
                material, 0, 0, properties);
        }
    }
}
