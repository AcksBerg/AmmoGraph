using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class CharacterTabArtwork : IDisposable
    {
        Texture2D texture;
        Sprite cartridge;

        internal void InstallIcon(Tab tab)
        {
            if (cartridge == null) cartridge = Cartridge();
            foreach (var image in tab.GetComponentsInChildren<Image>(true).Where(image => image.name == "Icon"))
            {
                image.sprite = cartridge;
                image.preserveAspect = true;
                image.color = image.transform.parent.name == "Selected"
                    ? new Color32(40, 45, 46, 255) : new Color32(207, 206, 189, 255);
            }
        }

        Sprite Cartridge()
        {
            const int size = 96;
            var line = new List<Vector2> { new Vector2(9, 10), new Vector2(9, 7) };
            Curve(line, new Vector2(9, 5), new Vector2(12, 2), new Vector2(12, 2));
            Curve(line, new Vector2(12, 2), new Vector2(15, 5), new Vector2(15, 7));
            line.Add(new Vector2(15, 10));
            var paths = new[] { line.ToArray(),
                new[] { new Vector2(8, 10), new Vector2(16, 10), new Vector2(16, 20), new Vector2(8, 20), new Vector2(8, 10) },
                new[] { new Vector2(7, 22), new Vector2(17, 22) },
                new[] { new Vector2(8, 18), new Vector2(16, 18) } };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2((x + .5f) * 24 / size, 24 - (y + .5f) * 24 / size);
                float distance = float.PositiveInfinity;
                foreach (var path in paths)
                    for (int i = 1; i < path.Length; i++)
                    {
                        var a = path[i - 1];
                        var delta = path[i] - a;
                        if (delta.sqrMagnitude == 0) continue;
                        var closest = a + delta * Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude);
                        distance = Mathf.Min(distance, (point - closest).sqrMagnitude);
                    }
                pixels[y * size + x] = new Color32(255, 255, 255,
                    (byte)Mathf.RoundToInt(255 * Mathf.InverseLerp(.925f, .675f, Mathf.Sqrt(distance))));
            }
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
            sprite.name = "AmmoGraph cartridge";
            return sprite;
        }

        static void Curve(List<Vector2> line, Vector2 a, Vector2 b, Vector2 end)
        {
            Vector2 start = line[line.Count - 1];
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f, u = 1 - t;
                line.Add(u * u * u * start + 3 * u * u * t * a + 3 * u * t * t * b + t * t * t * end);
            }
        }

        public void Dispose()
        {
            if (cartridge != null) UnityEngine.Object.Destroy(cartridge);
            if (texture != null) UnityEngine.Object.Destroy(texture);
        }
    }
}
