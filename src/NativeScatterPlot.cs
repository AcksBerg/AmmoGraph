using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class NativeScatterPlot : MaskableGraphic, IPointerMoveHandler, IPointerExitHandler,
        IPointerClickHandler, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IMoveHandler, ISubmitHandler, IDeselectHandler
    {
        const float HitRadius = 11;
        const int PointLimitPerMesh = 4800;
        static readonly Color32[] Palette =
        {
            new Color32(96,200,214,255), new Color32(227,183,101,255), new Color32(163,150,229,255),
            new Color32(128,190,144,255), new Color32(221,143,159,255), new Color32(132,167,228,255),
            new Color32(200,189,136,255), new Color32(202,156,118,255)
        };
        static readonly string[] Symbols = { "●", "■", "◆", "▲", "▼", "✚", "⬟", "⬢", "◀" };
        readonly List<TextMeshProUGUI> labels = new List<TextMeshProUGUI>();
        readonly List<Rect> occupied = new List<Rect>();
        readonly List<KeyValuePair<Rect, int[]>> badges = new List<KeyValuePair<Rect, int[]>>();
        readonly Dictionary<Vector2Int, List<int>> cells = new Dictionary<Vector2Int, List<int>>();
        int[][] groups = Array.Empty<int[]>();
        static readonly Color32 Highlight = Color.white;
        readonly List<PlotPoint> rendered = new List<PlotPoint>();
        GraphUi ui;
        GraphCatalog catalog;
        GraphViewport viewport;
        GraphAxis xBase, yBase, xView, yView;
        GraphPlotPoint[] data = Array.Empty<GraphPlotPoint>();
        NativePointLayer overflow;
        bool dirty, showLabels, dragging;
        int labelCount;
        int focusIndex;
        string selected, compared, axisX, axisY;
        Vector2 dragPoint;
        Rect bounds;
        Action viewportChanged;
        Action<IReadOnlyList<ReferenceAmmo>> pick;
        Action<IReadOnlyList<ReferenceAmmo>, Vector2?> hover;
        Vector2? pointer;
        string focus;
        internal Rect PlotBounds => bounds;

        internal int PlotCount => data.Length;
        internal double LastRebuildMilliseconds { get; private set; }
        internal static Color32 CaliberColor(int index) => Palette[index % Palette.Length];
        internal static string CaliberSymbol(int index) => Symbols[index % Symbols.Length];

        internal void Initialize(GraphUi factory, Action<IReadOnlyList<ReferenceAmmo>> onPick,
            Action<IReadOnlyList<ReferenceAmmo>, Vector2?> onHover, Action changed)
        {
            ui = factory;
            pick = onPick;
            hover = onHover;
            viewportChanged = changed;
            var child = GraphUi.Rect("Point mesh", transform);
            GraphUi.Anchor(child, 0, 0, 1, 1);
            overflow = child.gameObject.AddComponent<NativePointLayer>();
            overflow.Owner = this;
            overflow.raycastTarget = false;
            raycastTarget = true;
        }

        internal void Bind(GraphCatalog source, IEnumerable<ReferenceAmmo> points,
            IEnumerable<ReferenceAmmo> scale, string x, string y, GraphViewport view, bool names)
        {
            catalog = source;
            viewport = view;
            showLabels = names;
            axisX = source.Metric(x)?.Label ?? "";
            axisY = source.Metric(y)?.Label ?? "";
            data = points.Select(ammo => CreatePoint(ammo, x, y)).Where(point => point.HasValue).Select(point => point.Value).ToArray();
            var domain = scale.Select(ammo => CreatePoint(ammo, x, y)).Where(point => point.HasValue).Select(point => point.Value).ToArray();
            xBase = GraphAxis.Create(domain.Select(point => point.X));
            yBase = GraphAxis.Create(domain.Select(point => point.Y));
            Invalidate();
        }

        GraphPlotPoint? CreatePoint(ReferenceAmmo ammo, string x, string y)
        {
            var a = GraphCatalog.Value(ammo, x);
            var b = GraphCatalog.Value(ammo, y);
            return a.HasValue && b.HasValue ? new GraphPlotPoint(ammo, a.Value, b.Value, catalog.Caliber(ammo.CaliberId).ColorIndex) : (GraphPlotPoint?)null;
        }

        internal void SetSelection(string current, string baseline)
        {
            if (selected == current && compared == baseline) return;
            selected = current;
            compared = baseline;
            Invalidate();
        }

        internal void Clear()
        {
            data = Array.Empty<GraphPlotPoint>();
            catalog = null;
            rendered.Clear();
            badges.Clear();
            cells.Clear();
            xView = null;
            Invalidate();
        }

        void Invalidate() { dirty = true; }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            Invalidate();
        }

        void LateUpdate()
        {
            if (!dirty || ui == null) return;
            dirty = false;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Rebuild();
            LastRebuildMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d / System.Diagnostics.Stopwatch.Frequency;
        }

        void Rebuild()
        {
            Rect r = rectTransform.rect;
            bounds = Rect.MinMaxRect(r.xMin + 66, r.yMin + 49, r.xMax - 22, r.yMax - 18);
            rendered.Clear();
            occupied.Clear();
            badges.Clear();
            cells.Clear();
            groups = Array.Empty<int[]>();
            labelCount = 0;
            if (catalog != null && bounds.width > 40 && bounds.height > 34)
            {
                double scale = Math.Max(1, Math.Min(viewport.Scale, 100));
                double width = (xBase.Max - xBase.Min) / scale;
                double height = (yBase.Max - yBase.Min) / scale;
                double cx = (xBase.Max + xBase.Min) / 2 + viewport.X * (xBase.Max - xBase.Min);
                double cy = (yBase.Max + yBase.Min) / 2 + viewport.Y * (yBase.Max - yBase.Min);
                xView = GraphAxis.Range(cx - width / 2, cx + width / 2);
                yView = GraphAxis.Range(cy - height / 2, cy + height / 2);
                foreach (double tick in xView.Ticks)
                    Label(new Vector2(X(tick) - 48, bounds.yMin - 23), 96, GraphNumbers.Format(tick, catalog.Culture), TextAlignmentOptions.Center, 13);
                foreach (double tick in yView.Ticks)
                    Label(new Vector2(bounds.xMin - 65, Y(tick) - 10), 57, GraphNumbers.Format(tick, catalog.Culture), TextAlignmentOptions.MidlineRight, 13);
                Label(new Vector2(bounds.xMin, bounds.yMin - 45), bounds.width, axisX, TextAlignmentOptions.Center, 14);
                Label(new Vector2(bounds.xMin + 8, bounds.yMax - 22), bounds.width - 16, axisY, TextAlignmentOptions.MidlineLeft, 14);
                foreach (var datum in data)
                {
                    var position = new Vector2(X(datum.X), Y(datum.Y));
                    if (position.x >= bounds.xMin && position.x <= bounds.xMax && position.y >= bounds.yMin && position.y <= bounds.yMax)
                        rendered.Add(new PlotPoint(datum, position));
                }
                var anchors = GroupPoints();
                if (showLabels)
                    foreach (int i in anchors.OrderByDescending(i => groups[i].Length > 1)
                        .ThenByDescending(i => groups[i].Any(index => rendered[index].Datum.Ammo.VariantId == selected))
                        .ThenByDescending(i => groups[i].Any(index => rendered[index].Datum.Ammo.VariantId == compared)))
                    {
                        if (occupied.Count >= 90) break;
                        PointLabel(rendered[i], groups[i]);
                    }
            }
            for (int i = labelCount; i < labels.Count; i++) labels[i].gameObject.SetActive(false);
            SetVerticesDirty();
            overflow.SetVerticesDirty();
            RefreshHover();
        }

        static Vector2Int Cell(Vector2 position) => new Vector2Int(Mathf.FloorToInt(position.x / HitRadius), Mathf.FloorToInt(position.y / HitRadius));

        IEnumerable<int> Nearby(Vector2 position)
        {
            var cell = Cell(position);
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    if (cells.TryGetValue(cell + new Vector2Int(x, y), out List<int> indices))
                        foreach (int i in indices)
                            if ((rendered[i].Position - position).sqrMagnitude <= HitRadius * HitRadius)
                                yield return i;
        }

        List<int> GroupPoints()
        {
            var anchors = new List<int>();
            groups = new int[rendered.Count][];
            for (int i = 0; i < rendered.Count; i++)
            {
                var key = Cell(rendered[i].Position);
                if (!cells.TryGetValue(key, out var bucket)) cells.Add(key, bucket = new List<int>());
                bucket.Add(i);
            }
            for (int i = 0; i < rendered.Count; i++)
            {
                if (groups[i] != null) continue;
                var group = Nearby(rendered[i].Position).Where(index => groups[index] == null).ToArray();
                foreach (int member in group) groups[member] = group;
                anchors.Add(i);
            }
            return anchors;
        }

        void PointLabel(PlotPoint point, int[] group)
        {
            bool badge = group.Length > 1;
            string value = badge ? "+" + group.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) : point.Datum.Ammo.Name;
            var label = AvailableLabel();
            label.fontSize = 13;
            var preferred = label.GetPreferredValues(value, 4096, 4096);
            float height = Mathf.Ceil(preferred.y) + 1;
            float width = Mathf.Ceil(preferred.x) + 3;
            Rect room = default;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 1;
                float min = left ? bounds.xMin : point.Position.x + 12;
                float max = left ? point.Position.x - 12 : bounds.xMax;
                float y = Mathf.Clamp(point.Position.y - height / 2, bounds.yMin, bounds.yMax - height);
                foreach (var used in occupied)
                {
                    if (used.yMin >= y + height || used.yMax <= y || used.xMax <= min || used.xMin >= max) continue;
                    if (left) min = Mathf.Max(min, used.xMax + 3);
                    else max = Mathf.Min(max, used.xMin - 3);
                }
                float available = Mathf.Min(width, max - min);
                if (available > room.width) room = new Rect(left ? max - available : min, y, available, height);
                if (room.width >= width) break;
            }
            if (room.width < (badge ? width : Mathf.Min(width, label.GetPreferredValues("…W", 4096, 4096).x))) return;
            occupied.Add(room);
            Label(room.position, room.width, value, TextAlignmentOptions.MidlineLeft, 13, room.height, badge);
            if (badge) badges.Add(new KeyValuePair<Rect, int[]>(room, group));
        }

        TextMeshProUGUI AvailableLabel()
        {
            if (labelCount == labels.Count) labels.Add(ui.Label(transform));
            return labels[labelCount];
        }

        void Label(Vector2 position, float width, string value, TextAlignmentOptions alignment, float size, float height = 19, bool badge = false)
        {
            var label = AvailableLabel();
            labelCount++;
            label.text = value;
            label.fontSize = size;
            label.color = badge ? (Color)Highlight : GraphUi.Muted;
            label.alignment = alignment;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rectTransform.pivot;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, height);
            label.gameObject.SetActive(true);
        }

        float X(double value) => (float)(bounds.xMin + (value - xView.Min) / (xView.Max - xView.Min) * bounds.width);
        float Y(double value) => (float)(bounds.yMin + (value - yView.Min) / (yView.Max - yView.Min) * bounds.height);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (catalog == null || xView == null || bounds.width <= 40 || bounds.height <= 34) return;
            var grid = new Color32(61, 65, 62, 255);
            var major = new Color32(122, 123, 108, 255);
            foreach (double x in xView.Ticks)
                Quad(mesh, X(x), bounds.yMin, X(x) + 1, bounds.yMax, grid);
            foreach (double y in yView.Ticks)
                Quad(mesh, bounds.xMin, Y(y), bounds.xMax, Y(y) + 1, grid);
            Quad(mesh, bounds.xMin - 1, bounds.yMin, bounds.xMin, bounds.yMax, major);
            Quad(mesh, bounds.xMin, bounds.yMin - 1, bounds.xMax, bounds.yMin, major);
        }

        internal void DrawPoints(VertexHelper mesh)
        {
            // A 16-bit uGUI mesh keeps a bounded number of markers. All members remain selectable
            // through the spatial hit list and recycled table even when the mesh is saturated.
            int stride = Math.Max(1, (int)Math.Ceiling(rendered.Count / (double)PointLimitPerMesh));
            for (int i = 0; i < rendered.Count; i++)
            {
                var point = rendered[i];
                string id = point.Datum.Ammo.VariantId;
                if (id == selected || id == compared || i % stride != 0) continue;
                DrawMarker(mesh, point);
            }
            foreach (var point in rendered)
                if (point.Datum.Ammo.VariantId == compared) DrawMarker(mesh, point, 1);
            foreach (var point in rendered)
                if (point.Datum.Ammo.VariantId == selected) DrawMarker(mesh, point, 2);
        }

        static void DrawMarker(VertexHelper mesh, PlotPoint point, int emphasis = 0)
        {
            if (emphasis == 1) Ring(mesh, point.Position, 8.5f, 1.1f, GraphUi.Accent);
            if (emphasis == 2) Ring(mesh, point.Position, 10.1f, 2.2f, Highlight);
            Marker(mesh, point.Position, emphasis == 2 ? 6.5f : 5, point.Datum.ColorIndex % Symbols.Length,
                CaliberColor(point.Datum.ColorIndex));
        }

        static void Ring(VertexHelper mesh, Vector2 center, float radius, float width, Color32 color)
        {
            const int segments = 16;
            int start = mesh.currentVertCount;
            for (int i = 0; i < segments; i++)
            {
                float angle = 2 * Mathf.PI * i / segments;
                var normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(center + normal * radius, color, Vector2.zero);
                mesh.AddVert(center + normal * (radius - width), color, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = start + i * 2;
                int b = start + ((i + 1) % segments) * 2;
                mesh.AddTriangle(a, b, b + 1);
                mesh.AddTriangle(a, b + 1, a + 1);
            }
        }

        static void Quad(VertexHelper mesh, float x, float y, float x2, float y2, Color32 color)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x, y), color, Vector2.zero);
            mesh.AddVert(new Vector3(x, y2), color, Vector2.zero);
            mesh.AddVert(new Vector3(x2, y2), color, Vector2.zero);
            mesh.AddVert(new Vector3(x2, y), color, Vector2.zero);
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }

        static void Marker(VertexHelper mesh, Vector2 center, float radius, int mode, Color32 color)
        {
            if (mode == 5)
            {
                Quad(mesh, center.x - radius, center.y - 1.6f, center.x + radius, center.y + 1.6f, color);
                Quad(mesh, center.x - 1.6f, center.y - radius, center.x + 1.6f, center.y + radius, color);
                return;
            }
            int vertices = mode == 0 ? 9 : mode == 1 || mode == 2 ? 4 : mode == 6 ? 5 : mode == 7 ? 6 : 3;
            float rotation = mode == 1 ? Mathf.PI / 4 : mode == 4 ? -Mathf.PI / 2 : mode == 8 ? Mathf.PI : Mathf.PI / 2;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i < vertices; i++)
            {
                float angle = rotation + Mathf.PI * 2 * i / vertices;
                var position = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                mesh.AddVert(position, color, Vector2.zero);
            }
            for (int i = 0; i < vertices; i++)
                mesh.AddTriangle(first, first + i + 1, first + 1 + (i + 1) % vertices);
        }

        bool Position(PointerEventData e, out Vector2 position) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, e.position, e.enterEventCamera, out position);

        internal ReferenceAmmo[] GroupAt(Vector2 position) => PointsAt(position).Select(item => item.Datum.Ammo).ToArray();

        IEnumerable<PlotPoint> PointsAt(Vector2 position)
        {
            var indices = badges.FirstOrDefault(badge => badge.Key.Contains(position)).Value;
            if (indices == null)
            {
                int nearest = Nearby(position).OrderBy(i => (rendered[i].Position - position).sqrMagnitude)
                    .ThenBy(i => rendered[i].Datum.Ammo.VariantId, StringComparer.Ordinal).DefaultIfEmpty(-1).First();
                if (nearest < 0) return Enumerable.Empty<PlotPoint>();
                indices = groups[nearest];
            }
            return indices.Select(i => rendered[i]).OrderBy(item => (item.Position - position).sqrMagnitude)
                .ThenBy(item => item.Datum.Ammo.VariantId, StringComparer.Ordinal);
        }

        public void OnPointerMove(PointerEventData e)
        {
            if (Position(e, out var position)) { pointer = position; focus = null; RefreshHover(); }
        }
        public void OnPointerExit(PointerEventData e) { pointer = null; RefreshHover(); }
        public void OnDeselect(BaseEventData e) { focus = null; RefreshHover(); }

        void RefreshHover()
        {
            var focused = rendered.FindIndex(point => point.Datum.Ammo.VariantId == focus);
            Vector2? anchor = focused >= 0 ? rendered[focused].Position : pointer;
            var options = !dragging && anchor.HasValue && bounds.Contains(anchor.Value)
                ? PointsAt(anchor.Value).OrderByDescending(item => item.Datum.Ammo.VariantId == focus).ToArray()
                : Array.Empty<PlotPoint>();
            hover(options.Select(item => item.Datum.Ammo).ToArray(), options.Length != 0 ? options[0].Position : (Vector2?)null);
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (!dragging && e.button == PointerEventData.InputButton.Left && Position(e, out var position))
            {
                EventSystem.current?.SetSelectedGameObject(gameObject);
                pick(GroupAt(position));
            }
        }

        public void OnScroll(PointerEventData e)
        {
            if (viewport == null || !Position(e, out var pos) || !bounds.Contains(pos)) return;
            Zoom(Math.Pow(1.22, e.scrollDelta.y), pos);
            e.Use();
        }

        internal void Zoom(double factor, Vector2? anchor = null)
        {
            if (viewport == null || bounds.width <= 0 || bounds.height <= 0) return;
            Vector2 point = anchor ?? bounds.center;
            double change = 1 / viewport.Scale;
            viewport.Scale = Math.Max(1, Math.Min(100, viewport.Scale * factor));
            change -= 1 / viewport.Scale;
            viewport.X += (point.x - bounds.center.x) * change / bounds.width;
            viewport.Y += (point.y - bounds.center.y) * change / bounds.height;
            if (viewport.Scale == 1) viewport.X = viewport.Y = 0;
            UpdatedViewport();
        }

        public void OnBeginDrag(PointerEventData e)
        {
            dragging = viewport != null && Position(e, out dragPoint) && bounds.Contains(dragPoint);
            if (dragging) RefreshHover();
        }
        public void OnDrag(PointerEventData e)
        {
            if (!dragging || !Position(e, out var point) || bounds.width <= 0 || bounds.height <= 0) return;
            var delta = point - dragPoint;
            dragPoint = point;
            viewport.X -= delta.x / bounds.width / viewport.Scale;
            viewport.Y -= delta.y / bounds.height / viewport.Scale;
            UpdatedViewport();
        }
        public void OnEndDrag(PointerEventData e) { dragging = false; RefreshHover(); }

        void UpdatedViewport()
        {
            viewport.X = Math.Max(-0.75, Math.Min(0.75, viewport.X));
            viewport.Y = Math.Max(-0.75, Math.Min(0.75, viewport.Y));
            Invalidate();
            viewportChanged();
        }

        public void OnMove(AxisEventData e)
        {
            if (rendered.Count == 0) return;
            focusIndex = (focusIndex + (e.moveDir == MoveDirection.Right || e.moveDir == MoveDirection.Down ? 1 : rendered.Count - 1)) % rendered.Count;
            focus = rendered[focusIndex].Datum.Ammo.VariantId;
            RefreshHover();
            e.Use();
        }
        public void OnSubmit(BaseEventData e)
        {
            if (rendered.Count > 0)
                pick(PointsAt(rendered[focusIndex % rendered.Count].Position).OrderByDescending(item => item.Datum.Ammo.VariantId == focus)
                    .Select(item => item.Datum.Ammo).ToArray());
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal bool ProbeLabelConsistency()
        {
            if (data.Length == 0) return false;
            var original = data;
            var names = showLabels;
            var source = original[0];
            var other = catalog.Reference.Data.Ammunition.First(ammo => ammo.VariantId != source.Ammo.VariantId);
            try
            {
                data = new[] { source, new GraphPlotPoint(other, source.X, source.Y, source.ColorIndex) };
                showLabels = true;
                Rebuild();
                if (badges.Count != 1 || badges[0].Value.Length != 2 || GroupAt(badges[0].Key.center).Length != 2 ||
                    !labels.Any(label => label.gameObject.activeSelf && label.text == "+2" && label.color == (Color)Highlight)) return false;
                var longName = Newtonsoft.Json.Linq.JObject.FromObject(other, ClientJson.Create());
                longName["name"] = "Ammunition label with a name longer than the previous fixed width";
                var descriptor = longName.ToObject<ReferenceAmmo>(ClientJson.Create());
                var centerX = (xView.Min + xView.Max) / 2;
                var centerY = (yView.Min + yView.Max) / 2;
                data = new[] { new GraphPlotPoint(descriptor, centerX, centerY, source.ColorIndex) };
                Rebuild();
                var measured = labels.FirstOrDefault(label => label.gameObject.activeSelf && label.text == descriptor.Name);
                if (measured == null || measured.rectTransform.rect.width <= 138) return false;
                bounds.width = 160;
                occupied.Clear();
                PointLabel(new PlotPoint(data[0], bounds.center), new[] { 0 });
                var shortened = labels[labelCount - 1];
                return shortened.rectTransform.rect.width < measured.GetPreferredValues(descriptor.Name, 4096, 4096).x &&
                    shortened.rectTransform.anchoredPosition.x + shortened.rectTransform.rect.width <= bounds.xMax;
            }
            finally { data = original; showLabels = names; Invalidate(); }
        }

        internal Vector2 ProbePoint(string variant)
        {
            var point = rendered.First(item => item.Datum.Ammo.VariantId == variant).Position;
            var canvas = GetComponentInParent<Canvas>().rootCanvas;
            return RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rectTransform.TransformPoint(point));
        }
#endif

        readonly struct GraphPlotPoint
        {
            internal readonly ReferenceAmmo Ammo;
            internal readonly double X, Y;
            internal readonly int ColorIndex;

            internal GraphPlotPoint(ReferenceAmmo ammo, double x, double y, int color)
            { Ammo = ammo; X = x; Y = y; ColorIndex = color; }
        }

        readonly struct PlotPoint
        {
            internal readonly GraphPlotPoint Datum;
            internal readonly Vector2 Position;

            internal PlotPoint(GraphPlotPoint datum, Vector2 position) { Datum = datum; Position = position; }
        }
    }

    internal sealed class NativePointLayer : MaskableGraphic
    {
        internal NativeScatterPlot Owner { get; set; }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Owner?.DrawPoints(mesh);
        }
    }
}
