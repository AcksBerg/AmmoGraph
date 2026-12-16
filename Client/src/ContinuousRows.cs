using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class ContinuousRows : MonoBehaviour
    {
        internal sealed class Entry
        {
            internal readonly string Key;
            internal readonly Action<RectTransform> Build;
            internal Entry(string key, Action<RectTransform> build) { Key = key; Build = build; }
        }

        sealed class Row
        {
            internal RectTransform Root;
            internal Entry Entry;
        }

        readonly List<Row> pool = new List<Row>();
        Entry[] entries = Array.Empty<Entry>();
        ScrollRect scroll;
        float height, lastOffset = -1, lastHeight = -1;
        float rowGap;
        bool updating;
        GameObject selectedField;
        Action afterInput;

        internal static ContinuousRows Attach(ScrollRect scroll, float rowHeight, float rowGap = 3)
        {
            GraphUi.AddVerticalScrollbar(scroll);
            var result = scroll.gameObject.AddComponent<ContinuousRows>();
            result.scroll = scroll;
            result.height = rowHeight;
            result.rowGap = rowGap;
            return result;
        }

        internal void RowHeight(float rowHeight)
        {
            height = rowHeight;
        }

        internal float Offset => Mathf.Max(0, scroll.content.anchoredPosition.y);
        float VisibleHeight => scroll.viewport.rect.height;

        internal void Set(IEnumerable<Entry> values, bool preserve = true, float? offset = null)
        {
            float previous = Offset;
            int first = Mathf.FloorToInt(previous / height);
            var key = preserve && first < entries.Length ? entries[first].Key : null;
            entries = values.ToArray();
            scroll.content.sizeDelta = new Vector2(0, Mathf.Max(0, entries.Length * height - rowGap));
            int next = key == null ? -1 : Array.FindIndex(entries, item => item.Key == key);
            ScrollTo(offset ?? (preserve ? next < 0 ? previous : next * height + previous % height : 0));
        }

        internal void ScrollTo(float offset)
        {
            scroll.StopMovement();
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, scroll.content.rect.height - VisibleHeight)));
            Render();
        }

        internal void RefreshAfterInput(Action refresh) => afterInput = refresh;

        void LateUpdate()
        {
            var refresh = afterInput;
            afterInput = null;
            refresh?.Invoke();
            if (scroll != null && (selectedField != SelectedField() ||
                !Mathf.Approximately(Offset, lastOffset) || !Mathf.Approximately(VisibleHeight, lastHeight)))
                Render();
        }

        void Render()
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.VirtualRows)) RenderRows();
        }

        void RenderRows()
        {
            if (updating) return;
            updating = true;
            try
            {
                GraphUi.FitVerticalScrollbar(scroll);
                lastOffset = Offset;
                lastHeight = VisibleHeight;
                int start = Mathf.Max(0, Mathf.FloorToInt(lastOffset / height));
                int end = Mathf.Min(entries.Length, Mathf.CeilToInt((lastOffset + lastHeight) / height));
                var visible = new HashSet<string>();
                for (int i = start; i < end; i++) visible.Add(entries[i].Key);
                selectedField = SelectedField();
                var selected = selectedField;
                foreach (var row in pool)
                    if (row.Entry != null && !visible.Contains(row.Entry.Key) && !Focused(row, selected))
                    {
                        row.Root.gameObject.SetActive(false);
                        row.Entry = null;
                    }
                for (int i = start; i < end; i++)
                {
                    var item = entries[i];
                    var row = pool.FirstOrDefault(value => value.Entry?.Key == item.Key) ??
                        pool.FirstOrDefault(value => value.Entry == null);
                    if (row == null)
                    {
                        row = new Row { Root = GraphUi.Rect("List row", scroll.content) };
                        pool.Add(row);
                    }
                    GraphUi.Anchor(row.Root, 0, 1, 1, 1, 0, -(i + 1) * height + rowGap, 0, -i * height);
                    if (row.Entry != item && !Focused(row, selected))
                    {
                        row.Root.gameObject.SetActive(false);
                        row.Entry = item;
                        EditorFlow.Clear(row.Root);
                        item.Build(row.Root);
                    }
                    row.Root.gameObject.SetActive(true);
                }
            }
            finally { updating = false; }
        }

        static GameObject SelectedField()
        {
            var events = EventSystem.current;
            return events == null ? null : events.currentSelectedGameObject;
        }

        static bool Focused(Row row, GameObject selected) =>
            ProtectionCardInput.IsEditing(selected) && selected.transform.IsChildOf(row.Root);
    }
}
