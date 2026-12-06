using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class CharacterTabArtwork : IDisposable
    {
        sealed class Edge
        {
            internal Sprite Original, Applied;
            internal bool ForeignOverride;
        }

        readonly Dictionary<Image, Edge> assigned = new Dictionary<Image, Edge>();
        readonly Dictionary<Sprite, Sprite> terminal = new Dictionary<Sprite, Sprite>();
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

        internal void Sync(Tab[] tabs)
        {
            var last = tabs.LastOrDefault(tab => tab != null && tab.gameObject.activeSelf);
            var target = last == null ? Array.Empty<Image>() : last.GetComponentsInChildren<Image>(true);
            var managed = new HashSet<Image>(target.Where(image => assigned.ContainsKey(image) || IsEdge(image.sprite)));
            foreach (var pair in assigned.ToArray())
            {
                if (pair.Key == null)
                {
                    assigned.Remove(pair.Key);
                    continue;
                }
                var edge = pair.Value;
                if (edge.Applied != null && pair.Key.sprite != edge.Applied)
                {
                    edge.Applied = null;
                    edge.ForeignOverride = true;
                }
                if (!managed.Contains(pair.Key) && edge.Applied != null)
                {
                    pair.Key.sprite = edge.Original;
                    edge.Applied = null;
                }
            }
            foreach (var image in managed)
            {
                if (!assigned.TryGetValue(image, out var edge))
                    assigned[image] = edge = new Edge { Original = image.sprite };
                if (edge.ForeignOverride || edge.Applied != null || image.sprite != edge.Original) continue;
                edge.Applied = Terminal(edge.Original);
                if (edge.Applied != null) image.sprite = edge.Applied;
            }
        }

        static bool IsEdge(Sprite sprite) => sprite != null && (sprite.name == "tab_mask" ||
            sprite.name == "tab_idle_outline" || sprite.name == "tab_hover_outline" || sprite.name == "tab_selected_outline");

        Sprite Terminal(Sprite source)
        {
            if (source == null) return null;
            if (terminal.TryGetValue(source, out var sprite)) return sprite;
            var border = source.border;
            if (border.z <= 0 || source.packed && (source.packingRotation != SpritePackingRotation.None ||
                source.packingMode != SpritePackingMode.Rectangle))
                return terminal[source] = null;
            var rect = source.textureRect;
            if (rect.width - border.z <= border.x) return terminal[source] = null;
            rect.width -= border.z;
            border.z = 0;
            sprite = Sprite.Create(source.texture, rect, new Vector2(.5f, .5f), source.pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
            sprite.name = source.name + " (AmmoGraph straight edge)";
            terminal[source] = sprite;
            return sprite;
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
            foreach (var pair in assigned)
                if (pair.Key != null && pair.Value.Applied != null && pair.Key.sprite == pair.Value.Applied)
                    pair.Key.sprite = pair.Value.Original;
            foreach (var sprite in terminal.Values) if (sprite != null) UnityEngine.Object.Destroy(sprite);
            if (cartridge != null) UnityEngine.Object.Destroy(cartridge);
            if (texture != null) UnityEngine.Object.Destroy(texture);
        }
    }
}
