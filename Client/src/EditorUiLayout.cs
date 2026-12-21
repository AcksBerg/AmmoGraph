using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class EditorFlow
    {
        internal const float RowSpacing = 5;
        readonly GraphUi ui;
        readonly RectTransform content;
        readonly float rowSpacing;
        internal float Height { get; private set; }
        internal float ContentHeight => Mathf.Max(0, Height - rowSpacing);

        internal EditorFlow(GraphUi ui, RectTransform content, float rowSpacing = RowSpacing)
        {
            this.ui = ui;
            this.content = content;
            this.rowSpacing = rowSpacing;
        }

        internal RectTransform Row(float height, Color? color = null)
        {
            var row = GraphUi.Rect("Editor row", content);
            Place(row, 0, 1, Height, height);
            if (color.HasValue) GraphUi.Paint(row, color.Value);
            Height += height + rowSpacing;
            return row;
        }

        internal void Text(string text, float height = 37, float size = 17, Color? color = null)
        {
            var row = Row(height);
            var label = ui.Label(row, text, size, TextAlignmentOptions.MidlineLeft);
            label.color = color ?? GraphUi.Ink;
            label.enableWordWrapping = true;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 8, 2, -8, -2);
        }

        internal void Wrapped(string value, float width, Color color, float size = 15)
        {
            var row = Row(18);
            var label = ui.Label(row, value, size);
            label.color = color;
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 5, 0, -5, 0);
            float height = label.GetPreferredValues(value, Mathf.Max(30, width - 10), 10000).y + 3;
            if (height > 18) ResizeLast(row, height - 18);
        }

        internal void Wrapped(string value, Color color, float size = 15) =>
            Wrapped(value, content.rect.width, color, size);

        internal float TooltipHeading(string caption, float availableWidth)
        {
            var heading = ui.Label(Row(23), caption, 17);
            heading.color = GraphUi.Accent;
            heading.overflowMode = TextOverflowModes.Overflow;
            GraphUi.Anchor(heading.rectTransform, 0, 0, 1, 1, 6, 0, -6, 0);
            float nameWidth = Mathf.Ceil(heading.GetPreferredValues(caption, float.PositiveInfinity, float.PositiveInfinity).x);
            const float padding = 24;
            float width = Mathf.Min(availableWidth, Mathf.Max(375, nameWidth + padding));
            if (nameWidth > width - padding) heading.fontSize *= (width - padding) / nameWidth;
            return width;
        }

        internal void ReferenceMetrics(GraphCatalog catalog, ReferenceAmmo ammo, GraphPreferences preferences, ClientText text,
            float width, IEnumerable<string> keys = null, bool showUnits = false)
        {
            var baseline = catalog.Reference.FindVariant(preferences.ComparisonVariant);
            foreach (string key in keys ?? catalog.TooltipKeys(preferences))
            {
                var delta = catalog.Compare(baseline, ammo, key);
                Metric(catalog.MetricLabel(key, text), catalog.Display(ammo, key, preferences, text, showUnits),
                    width, baseline == null ? null : catalog.DeltaText(delta).TrimStart(), delta?.Quality ?? 0);
            }
        }

        internal void Metric(string name, string value, float width, string difference = null, int quality = 0)
        {
            const float division = .63f;
            float comparison = difference == null ? 0 : Mathf.Min(66, width * .23f);
            float labelWidth = (width - comparison) * division;
            float labelEdge = labelWidth / width;
            var row = Row(17);
            var left = ui.Label(row, name, 15, TextAlignmentOptions.MidlineLeft);
            var right = ui.Label(row, value, 15, TextAlignmentOptions.MidlineRight);
            left.enableWordWrapping = right.enableWordWrapping = true;
            GraphUi.Anchor(left.rectTransform, 0, 0, labelEdge, 1, 6, 0, -8, 0);
            GraphUi.Anchor(right.rectTransform, labelEdge, 0, 1, 1, 4, 0, -6 - comparison, 0);
            float needed = Mathf.Max(left.GetPreferredValues(name, Mathf.Max(20, labelWidth - 14), 10000).y,
                right.GetPreferredValues(value, Mathf.Max(20, width - labelWidth - comparison - 10), 10000).y);
            if (comparison > 0)
            {
                var delta = ui.Label(row, difference, 15, TextAlignmentOptions.MidlineRight);
                GraphUi.Anchor(delta.rectTransform, 1, 0, 1, 1, -comparison, 0, -6, 0);
                delta.color = GraphUi.ComparisonColor(quality);
            }
            if (needed + 2 > 17) ResizeLast(row, needed + 2 - 17);
        }

        internal void ResizeLast(RectTransform row, float height)
        {
            row.offsetMin += Vector2.down * height;
            Height += height;
        }

        internal void End() => content.sizeDelta = new Vector2(content.sizeDelta.x, Height + 8);

        internal static void Place(RectTransform rect, float left, float right, float top, float height) =>
            GraphUi.Anchor(rect, left, 1, right, 1, 0, -top - height, 0, -top);

        internal static RectTransform Rect(Component component) => (RectTransform)component.transform;

        internal static void Clear(Transform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }

    internal sealed class EditorThumbnail : MonoBehaviour
    {
        Image image;
        GraphItemArt art;
        EditorSymbol placeholder;
        bool culled;
        internal string Template { get; private set; }
        internal bool Equipment { get; private set; }
        internal bool Priority { get; private set; }
        internal EquipmentSpec Configuration { get; private set; }
        internal Func<string, Item> Create { get; private set; }
        internal Func<Item> CreateConfigured { get; private set; }
        internal Color Tint => image.color;
        internal bool HasSprite => image != null && image.sprite != null;

        internal void Bind(GraphItemArt source, Image target, string template, bool equipment = false,
            EquipmentSpec configuration = null, Func<string, Item> create = null, Func<Item> createConfigured = null, bool priority = false)
        {
            art?.Forget(this);
            art = source;
            image = target;
            Template = template;
            Equipment = equipment;
            Priority = priority;
            Configuration = configuration;
            Create = create;
            CreateConfigured = createConfigured;
            if (placeholder == null)
            {
                placeholder = EditorSymbol.Put((RectTransform)target.transform, EditorSymbol.Kind.Item);
                placeholder.onCullStateChanged.AddListener(VisibilityChanged);
            }
            Show(null);
            VisibilityChanged(placeholder.canvasRenderer.cull);
        }

        internal void Show(Sprite source)
        {
            if (image == null) return;
            image.sprite = source;
            image.enabled = source != null;
            if (placeholder != null)
                placeholder.color = source == null && Template != null ? GraphUi.Muted : Color.clear;
        }

        void VisibilityChanged(bool culled)
        {
            this.culled = culled;
            if (Template != null && isActiveAndEnabled) art.ScheduleVisibility(this);
        }

        // RectMask2D invokes its callback while enumerating registered graphics.
        internal void ApplyVisibility()
        {
            if (culled)
            {
                art.Disconnect(this);
                Show(null);
            }
            else art.Connect(this);
        }

        void OnEnable() { if (placeholder != null) VisibilityChanged(placeholder.canvasRenderer.cull); }
        void OnDisable()
        {
            art?.Forget(this);
            Show(null);
        }
    }

    internal sealed class EditorSymbol : MaskableGraphic
    {
        internal enum Kind { Item, Chevron, Lock, Eye, Inspect, Close, ChamferedPanel, ImpactAngle }
        Kind kind;

        internal static EditorSymbol Put(RectTransform parent, Kind kind)
        {
            var rect = GraphUi.Rect(kind.ToString(), parent);
            GraphUi.Anchor(rect, 0, 0, 1, 1);
            var symbol = rect.gameObject.AddComponent<EditorSymbol>();
            symbol.kind = kind;
            symbol.color = kind == Kind.Item ? GraphUi.Muted : GraphUi.Ink;
            symbol.raycastTarget = false;
            return symbol;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (kind == Kind.ChamferedPanel)
            {
                ChamferedPanel(mesh, rect);
                return;
            }
            if (kind == Kind.ImpactAngle)
            {
                ImpactAngle(mesh, rect);
                return;
            }
            var center = rect.center;
            float size = Mathf.Clamp(Mathf.Min(rect.width, rect.height) * .31f, 0, kind == Kind.Item ? 11 : 6);
            if (size < 1) return;
            if (kind == Kind.Inspect)
            {
                var lens = center + size * new Vector2(-.22f, .22f);
                const int sides = 20;
                for (int i = 0; i < sides; i++)
                {
                    float start = i * (2 * Mathf.PI / sides), end = (i + 1) * (2 * Mathf.PI / sides);
                    Segment(mesh, lens + .66f * size * new Vector2(Mathf.Cos(start), Mathf.Sin(start)),
                        lens + .66f * size * new Vector2(Mathf.Cos(end), Mathf.Sin(end)));
                }
                Segment(mesh, center + size * new Vector2(.24f, -.24f), center + size * new Vector2(.99f, -.99f), 1.9f);
            }
            else if (kind == Kind.Close)
            {
                Segment(mesh, center + size * new Vector2(-.66f, -.66f), center + size * new Vector2(.66f, .66f), 1.8f);
                Segment(mesh, center + size * new Vector2(-.66f, .66f), center + size * new Vector2(.66f, -.66f), 1.8f);
            }
            else if (kind == Kind.Chevron)
            {
                Segment(mesh, center + size * new Vector2(-1, .45f), center + size * new Vector2(0, -.55f));
                Segment(mesh, center + size * new Vector2(0, -.55f), center + size * new Vector2(1, .45f));
            }
            else if (kind == Kind.Eye)
            {
                Segment(mesh, center + size * new Vector2(-1, 0), center + size * new Vector2(0, .57f));
                Segment(mesh, center + size * new Vector2(0, .57f), center + size * new Vector2(1, 0));
                Segment(mesh, center + size * new Vector2(1, 0), center + size * new Vector2(0, -.57f));
                Segment(mesh, center + size * new Vector2(0, -.57f), center + size * new Vector2(-1, 0));
                Segment(mesh, center - Vector2.right, center + Vector2.right, 2);
            }
            else if (kind == Kind.Lock)
            {
                Segment(mesh, center + size * new Vector2(-.45f, .1f), center + size * new Vector2(-.45f, .77f));
                Segment(mesh, center + size * new Vector2(-.45f, .77f), center + size * new Vector2(.45f, .77f));
                Segment(mesh, center + size * new Vector2(.45f, .77f), center + size * new Vector2(.45f, .1f));
                Segment(mesh, center + size * new Vector2(-.66f, -.3f), center + size * new Vector2(.66f, -.3f), size);
            }
            else
            {
                var points = new[] { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
                for (int i = 0; i < points.Length; i++)
                    Segment(mesh, center + size * points[i], center + size * points[(i + 1) % points.Length]);
            }
        }

        void ImpactAngle(VertexHelper mesh, Rect rect)
        {
            float size = Mathf.Min(rect.width, rect.height) - 5;
            if (size <= 0) return;
            var origin = rect.center - new Vector2(size * .5f, size * .4f);
            Segment(mesh, origin, origin + Vector2.right * size, 1.8f);
            Segment(mesh, origin, origin + new Vector2(.78f, .78f) * size, 1.8f);
            const int steps = 8;
            float radius = .80f * size;
            float startAngle = 7 * Mathf.Deg2Rad, endAngle = 38 * Mathf.Deg2Rad;
            Vector2 previous = origin + radius * new Vector2(Mathf.Cos(startAngle), Mathf.Sin(startAngle));
            for (int step = 1; step <= steps; step++)
            {
                float angle = Mathf.Lerp(startAngle, endAngle, (float)step / steps);
                var point = origin + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Segment(mesh, previous, point, 1.5f);
                previous = point;
            }
            foreach (float angle in new[] { startAngle, endAngle })
            {
                var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var tangent = new Vector2(-radial.y, radial.x) * (angle == startAngle ? -1 : 1);
                var tip = origin + radius * radial + tangent * 2;
                var tail = tip - tangent * 3.8f;
                int index = mesh.currentVertCount;
                mesh.AddVert(tip, color, Vector2.zero);
                mesh.AddVert(tail + radial * 2, color, Vector2.zero);
                mesh.AddVert(tail - radial * 2, color, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
            }
        }

        void ChamferedPanel(VertexHelper mesh, Rect rect)
        {
            float corner = Mathf.Min(rect.width, rect.height) * .28f;
            mesh.AddVert(rect.min, color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax - corner), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin + corner, rect.yMax), color, Vector2.zero);
            mesh.AddVert(rect.max, color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin + corner), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax - corner, rect.yMin), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
            mesh.AddTriangle(0, 3, 4);
            mesh.AddTriangle(0, 4, 5);
        }

        void Segment(VertexHelper mesh, Vector2 start, Vector2 end, float width = 1.6f)
        {
            var delta = (end - start).normalized;
            var edge = new Vector2(-delta.y, delta.x) * (width * .5f);
            int index = mesh.currentVertCount;
            mesh.AddVert(start + edge, color, Vector2.zero);
            mesh.AddVert(end + edge, color, Vector2.zero);
            mesh.AddVert(end - edge, color, Vector2.zero);
            mesh.AddVert(start - edge, color, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
