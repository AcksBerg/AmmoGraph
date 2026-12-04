using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class EditorFlow
    {
        readonly GraphUi ui;
        readonly RectTransform content;
        internal float Height { get; private set; }

        internal EditorFlow(GraphUi ui, RectTransform content) { this.ui = ui; this.content = content; }

        internal RectTransform Row(float height, Color? color = null)
        {
            var row = GraphUi.Rect("Editor row", content);
            Place(row, 0, 1, Height, height);
            if (color.HasValue) GraphUi.Paint(row, color.Value);
            Height += height + 5;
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
        ItemIcon icon;
        Image image;
        float expires;
        internal bool HasSprite => image != null && image.sprite != null;
        internal void Bind(ItemIcon source, Image target)
        {
            icon = source;
            image = target;
            expires = Time.unscaledTime + 4;
            SetSprite();
        }
        void Update()
        {
            if (icon == null || Time.unscaledTime > expires)
                enabled = false;
            else SetSprite();
        }
        void SetSprite()
        {
            if (image != null && icon?.Sprite != null)
            {
                image.sprite = icon.Sprite;
                image.enabled = true;
                enabled = false;
            }
        }
    }
}
