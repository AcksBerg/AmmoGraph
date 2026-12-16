using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class NativeAmmoTable
    {
        const float RowHeight = 32;
        const float HeaderHeight = 34;
        readonly GraphUi ui;
        readonly RectTransform root, header, headerCells;
        readonly ScrollRect scroll;
        readonly List<TableRow> pool = new List<TableRow>();
        readonly Action<ReferenceAmmo> select;
        readonly Action<string> sort;
        ReferenceAmmo[] items = Array.Empty<ReferenceAmmo>();
        string[] columns = Array.Empty<string>();
        float[] widths = Array.Empty<float>();
        float width, viewportHeight;
        GraphCatalog catalog;
        GraphPreferences preferences;
        ClientText text;
        int previousStart = -1;

        internal int VisibleRows => pool.Count;
        internal int Count => items.Length;
        internal float VerticalPosition => scroll.verticalNormalizedPosition;

        internal NativeAmmoTable(RectTransform root, GraphUi ui, Action<ReferenceAmmo> select, Action<string> sort)
        {
            this.root = root;
            this.ui = ui;
            this.select = select;
            this.sort = sort;
            GraphUi.Paint(root, GraphUi.Panel);
            var band = GraphUi.Rect("Table heading background", root);
            GraphUi.Anchor(band, 0, 1, 1, 1, 0, -HeaderHeight, 0, 0);
            GraphUi.Paint(band, GraphUi.Field);
            header = GraphUi.Rect("Table headings", root);
            GraphUi.Anchor(header, 0, 1, 1, 1, 0, -HeaderHeight, -12, 0);
            header.gameObject.AddComponent<RectMask2D>();
            headerCells = GraphUi.Rect("Table heading cells", header);
            scroll = GraphUi.Scroll(root, "Ammunition rows", true, true);
            GraphUi.Anchor((RectTransform)scroll.transform, 0, 0, 1, 1, 0, 0, 0, -HeaderHeight);
            GraphUi.Anchor(scroll.viewport, 0, 0, 1, 1, 0, 12, -12, 0);
            scroll.verticalScrollbar = MakeScrollbar(true);
            scroll.horizontalScrollbar = MakeScrollbar(false);
            scroll.onValueChanged.AddListener(_ => Render());
        }

        Scrollbar MakeScrollbar(bool vertical)
        {
            var track = GraphUi.Rect(vertical ? "Table vertical scrollbar" : "Table horizontal scrollbar", scroll.transform);
            if (vertical)
                GraphUi.Anchor(track, 1, 0, 1, 1, -12, 12, 0, 0);
            else
                GraphUi.Anchor(track, 0, 0, 1, 0, 0, 0, -12, 12);
            GraphUi.Paint(track, GraphUi.Field, true);
            var sliding = GraphUi.Rect("Track", track);
            GraphUi.Anchor(sliding, 0, 0, 1, 1, 2, 2, -2, -2);
            var handle = GraphUi.Rect("Thumb", sliding);
            GraphUi.Anchor(handle, 0, 0, 1, 1);
            var image = GraphUi.Paint(handle, GraphUi.Muted, true);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = image;
            scrollbar.direction = vertical ? Scrollbar.Direction.BottomToTop : Scrollbar.Direction.LeftToRight;
            return scrollbar;
        }

        internal void Bind(GraphCatalog source, GraphPreferences settings, ClientText labels,
            ReferenceAmmo[] rows, string[] orderedColumns, bool reset = false)
        {
            bool redrawHeader = catalog != source || text != labels || !columns.SequenceEqual(orderedColumns) ||
                preferences?.SortKey != settings.SortKey || preferences?.Descending != settings.Descending;
            catalog = source;
            preferences = settings;
            text = labels;
            items = rows;
            if (redrawHeader)
            {
                columns = orderedColumns;
                DrawHeader();
            }
            if (reset) scroll.verticalNormalizedPosition = 1;
            previousStart = -1;
            Render();
        }

        internal void RefreshSort() { DrawHeader(); }
        internal void Clear()
        {
            items = Array.Empty<ReferenceAmmo>();
            catalog = null;
            columns = Array.Empty<string>();
            width = 0;
            foreach (Transform child in headerCells) UnityEngine.Object.Destroy(child.gameObject);
            Render();
        }

        internal void ScrollToEnd()
        {
            scroll.verticalNormalizedPosition = 0;
            Render();
        }

        internal void SelectionChanged() { previousStart = -1; Render(); }
        internal void ScrollTo(string id)
        {
            int index = Array.FindIndex(items, ammo => ammo.VariantId == id);
            if (index < 0) return;
            float range = Mathf.Max(0, items.Length * RowHeight - scroll.viewport.rect.height);
            scroll.verticalNormalizedPosition = range > 0
                ? 1 - Mathf.Clamp01((index * RowHeight - scroll.viewport.rect.height / 2) / range) : 1;
            Render();
        }

        void DrawHeader()
        {
            if (catalog == null) return;
            foreach (Transform child in headerCells) UnityEngine.Object.Destroy(child.gameObject);
            widths = columns.Select(key => key == "Name" ? 280f : key == "Caliber" ? 190f :
                Mathf.Clamp(catalog.MetricLabel(key, text).Length * 8f + 32, 118, 236)).ToArray();
            width = widths.Sum();
            float x = 0;
            for (int i = 0; i < columns.Length; i++)
            {
                string key = columns[i];
                string arrow = key == preferences.SortKey ? preferences.Descending ? " ↓" : " ↑" : "";
                var button = ui.Button(headerCells, catalog.MetricLabel(key, text) + arrow, () => sort(key), 15,
                    key != "Name" && key != "Caliber", styled: false);
                GraphUi.Top((RectTransform)button.transform, x, 0, widths[i] - 1, HeaderHeight - 1);
                x += widths[i];
            }
            GraphUi.Top(headerCells, 0, 0, Mathf.Max(width, root.rect.width), HeaderHeight);
            previousStart = -1;
        }

        internal void Render()
        {
            float contentWidth = Mathf.Max(width, scroll.viewport.rect.width);
            float contentHeight = Mathf.Max(items.Length * RowHeight, scroll.viewport.rect.height);
            Vector2 size = new Vector2(contentWidth, contentHeight);
            if (scroll.content.sizeDelta != size) scroll.content.sizeDelta = size;
            headerCells.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x + headerCells.rect.width / 2, -HeaderHeight / 2);
            float height = scroll.viewport.rect.height;
            int start = Mathf.Clamp(Mathf.FloorToInt(scroll.content.anchoredPosition.y / RowHeight), 0, Mathf.Max(0, items.Length - 1));
            if (start == previousStart && Mathf.Abs(height - viewportHeight) < 0.1f) return;
            previousStart = start;
            viewportHeight = height;
            int count = Mathf.Min(items.Length - start, Mathf.CeilToInt(height / RowHeight) + 2);
            var baseline = catalog?.Reference.FindVariant(preferences.ComparisonVariant);
            while (pool.Count < count)
                pool.Add(new TableRow(scroll.content, ui, select));
            for (int i = 0; i < pool.Count; i++)
            {
                var row = pool[i];
                row.Root.gameObject.SetActive(i < count);
                if (i < count)
                    row.Bind(ui, items[start + i], start + i, columns, widths, contentWidth, catalog, preferences, text, baseline);
            }
        }

        sealed class TableRow
        {
            readonly List<TextMeshProUGUI> cells = new List<TextMeshProUGUI>();
            readonly List<TextMeshProUGUI> differences = new List<TextMeshProUGUI>();
            readonly Image fill;
            ReferenceAmmo item;
            internal readonly RectTransform Root;

            internal TableRow(Transform parent, GraphUi ui, Action<ReferenceAmmo> select)
            {
                var button = ui.Button(parent, "", () => select(item));
                Root = (RectTransform)button.transform;
                fill = button.GetComponent<Image>();
            }

            internal void Bind(GraphUi ui, ReferenceAmmo ammo, int index, string[] columns, float[] widths, float width,
                GraphCatalog catalog, GraphPreferences preferences, ClientText text, ReferenceAmmo baseline)
            {
                item = ammo;
                GraphUi.Top(Root, 0, index * RowHeight, width, RowHeight - 1);
                fill.color = preferences.SelectedVariant == ammo.VariantId ? GraphUi.Selected :
                    index % 2 == 0 ? GraphUi.Panel : (Color)new Color32(32, 35, 34, 255);
                while (cells.Count < columns.Length)
                {
                    cells.Add(ui.Label(Root, size: 16));
                    var comparison = ui.Label(Root, size: 15, alignment: TextAlignmentOptions.MidlineRight);
                    comparison.enableAutoSizing = true;
                    comparison.fontSizeMin = 12;
                    comparison.fontSizeMax = 15;
                    differences.Add(comparison);
                }
                float x = 0;
                for (int i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    var difference = differences[i];
                    difference.gameObject.SetActive(false);
                    difference.text = "";
                    difference.color = GraphUi.Ink;
                    cell.gameObject.SetActive(i < columns.Length);
                    if (i >= columns.Length) continue;
                    string key = columns[i];
                    bool numeric = key != "Name" && key != "Caliber";
                    var comparison = numeric ? catalog.Compare(baseline, ammo, key) : null;
                    float reserved = numeric && baseline != null ? Mathf.Clamp(widths[i] * .4f, 48, 72) : 0;
                    cell.text = catalog.Display(ammo, key, preferences, text);
                    cell.alignment = numeric ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                    cell.color = key == "Caliber" ? (Color)NativeScatterPlot.CaliberColor(catalog.Caliber(ammo.CaliberId).ColorIndex) : GraphUi.Ink;
                    GraphUi.Top(cell.rectTransform, x + 8, 0, widths[i] - 16 - reserved, RowHeight - 1);
                    if (comparison != null)
                    {
                        difference.gameObject.SetActive(true);
                        difference.text = catalog.DeltaText(comparison).TrimStart();
                        difference.color = GraphUi.ComparisonColor(comparison.Quality);
                        GraphUi.Top(difference.rectTransform, x + widths[i] - reserved - 4, 0, reserved - 4, RowHeight - 1);
                    }
                    x += widths[i];
                }
            }
        }
    }

    internal sealed class GraphHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler,
        UnityEngine.EventSystems.IPointerExitHandler, UnityEngine.EventSystems.ISelectHandler, UnityEngine.EventSystems.IDeselectHandler
    {
        internal Action<bool> Changed { get; set; }
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => Changed?.Invoke(true);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => Changed?.Invoke(false);
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e) => Changed?.Invoke(true);
        public void OnDeselect(UnityEngine.EventSystems.BaseEventData e) => Changed?.Invoke(false);
    }
}
