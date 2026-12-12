using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class GraphUi
    {
        internal static readonly Color Ink = new Color32(218, 216, 203, 255);
        internal static readonly Color Muted = new Color32(165, 165, 153, 255);
        internal static readonly Color Accent = new Color32(211, 191, 142, 255);
        internal static readonly Color Background = new Color32(19, 21, 21, 250);
        internal static readonly Color Panel = new Color32(27, 30, 30, 255);
        internal static readonly Color Field = new Color32(42, 46, 45, 255);
        internal static readonly Color Selected = new Color32(69, 65, 50, 255);
        internal static readonly Color Positive = new Color32(151, 204, 153, 255);
        internal static readonly Color Negative = new Color32(235, 150, 146, 255);
        internal const float ControlHeight = 32;
        readonly TMP_FontAsset font;

        internal GraphUi(TMP_FontAsset font) { this.font = font; }
        internal static Color ComparisonColor(int quality) => quality > 0 ? Positive : quality < 0 ? Negative : Ink;

        internal static RectTransform Rect(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Anchor(RectTransform rect, float left, float bottom, float right, float top,
            float leftOffset = 0, float bottomOffset = 0, float rightOffset = 0, float topOffset = 0)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = new Vector2(leftOffset, bottomOffset);
            rect.offsetMax = new Vector2(rightOffset, topOffset);
        }

        internal static void Top(RectTransform rect, float left, float top, float width, float height) =>
            Anchor(rect, 0, 1, 0, 1, left, -top - height, left + width, -top);

        internal static Image Paint(RectTransform rect, Color color, bool input = false)
        {
            var graphic = rect.gameObject.AddComponent<Image>();
            graphic.color = color;
            graphic.raycastTarget = input;
            return graphic;
        }

        internal TextMeshProUGUI Label(Transform parent, string value = "", float size = 17,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var rect = Rect("Label", parent);
            Anchor(rect, 0, 0, 1, 1);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.text = value;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = Ink;
            label.richText = false;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        internal Button Button(Transform parent, string title, Action activate, float size = 16, bool center = true)
        {
            var rect = Rect(title, parent);
            var button = Button(rect, activate);
            var label = Label(rect, title, size, center ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            Anchor(label.rectTransform, 0, 0, 1, 1, 8, 0, -8, 0);
            return button;
        }

        internal static Button Button(RectTransform rect, Action activate)
        {
            var image = Paint(rect, Field, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.37f, 1.37f, 1.30f);
            colors.selectedColor = new Color(1.26f, 1.25f, 1.16f);
            colors.pressedColor = new Color(0.82f, 0.79f, 0.70f);
            button.colors = colors;
            button.onClick.AddListener(() => activate());
            return button;
        }

        internal TMP_InputField Input(Transform parent, string hint, Action<string> change, int limit = 128)
        {
            var rect = Rect(hint, parent);
            rect.gameObject.SetActive(false);
            var image = Paint(rect, Field, true);
            var viewport = Rect("Text area", rect);
            Anchor(viewport, 0, 0, 1, 1, 8, 1, -8, -1);
            viewport.gameObject.AddComponent<RectMask2D>();
            var value = Label(viewport, size: 16);
            Anchor(value.rectTransform, 0, 0, 1, 1, 3, 0, -3, 0);
            value.overflowMode = TextOverflowModes.Overflow;
            var placeholder = Label(viewport, hint, 16);
            Anchor(placeholder.rectTransform, 0, 0, 1, 1, 6, 0, -3, 0);
            placeholder.color = Muted;
            var input = rect.gameObject.AddComponent<GraphInput>();
            input.targetGraphic = image;
            input.transition = Selectable.Transition.None;
            input.textViewport = viewport;
            input.textComponent = value;
            input.placeholder = placeholder;
            input.richText = false;
            input.characterLimit = limit;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.selectionColor = new Color(.56f, .52f, .34f, .65f);
            input.onSelect.AddListener(_ => image.color = Selected);
            input.onDeselect.AddListener(_ => image.color = Field);
            input.onValueChanged.AddListener(valueChanged => change(valueChanged));
            rect.gameObject.SetActive(true);
            return input;
        }

        internal static void AddVerticalScrollbar(ScrollRect view)
        {
            if (view.verticalScrollbar != null) return;
            var track = Rect("Vertical scrollbar", view.transform);
            Anchor(track, 1, 0, 1, 1, -12, 0, 0, 0);
            Anchor(view.viewport, 0, 0, 1, 1, 0, 0, -15, 0);
            Paint(track, Field, true);
            var area = Rect("Track", track);
            Anchor(area, 0, 0, 1, 1, 2, 2, -2, -2);
            var thumb = Rect("Thumb", area);
            Anchor(thumb, 0, 0, 1, 1);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = thumb;
            scrollbar.targetGraphic = Paint(thumb, Muted, true);
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            view.verticalScrollbar = scrollbar;
            view.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        internal static ScrollRect Scroll(Transform parent, string name, bool horizontal, bool vertical)
        {
            var box = Rect(name, parent);
            var view = Rect("Viewport", box);
            Anchor(view, 0, 0, 1, 1);
            Paint(view, Color.clear, true);
            view.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", view);
            content.pivot = new Vector2(0, 1);
            Anchor(content, 0, 1, horizontal ? 0 : 1, 1);
            var scroll = box.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = content;
            scroll.horizontal = horizontal;
            scroll.vertical = vertical;
            scroll.inertia = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28;
            return scroll;
        }

        internal static void Glass(RectTransform rect) => Paint(rect, new Color32(0, 0, 0, 175), true);
    }

    internal sealed class GraphInput : TMP_InputField
    {
        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
            EventSystem.current?.SetSelectedGameObject(gameObject, eventData);
            base.OnPointerClick(eventData);
            ActivateInputField();
        }
    }
}
