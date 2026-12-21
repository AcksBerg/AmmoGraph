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
        static readonly Color Control = new Color32(42, 53, 56, 255);
        static readonly Color ActiveControl = new Color32(183, 197, 184, 255);
        static readonly Color ActiveInk = new Color32(20, 29, 27, 255);
        static readonly Color Recess = new Color32(15, 20, 21, 255);
        static readonly Color FrameEdge = new Color32(82, 98, 97, 255);
        static readonly Color FocusEdge = new Color32(136, 159, 148, 255);
        internal static readonly Color Positive = new Color32(151, 204, 153, 255);
        internal static readonly Color Negative = new Color32(235, 150, 146, 255);
        internal const float ControlHeight = 32;
        const float ScrollbarGutter = 15;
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

        internal static void InsetRow(RectTransform rect, float left, float right, float inset = 2) =>
            Anchor(rect, left, 0, right, 1, inset, inset, -inset, -inset);

        internal static void ListCell(RectTransform rect, int column, int columns) =>
            Anchor(rect, (float)column / columns, 0, (float)(column + 1) / columns, 1,
                column == 0 ? 0 : 2, 0, column == columns - 1 ? 0 : -2, 0);

        internal static Image Paint(RectTransform rect, Color color, bool input = false)
        {
            var graphic = rect.gameObject.AddComponent<Image>();
            graphic.color = color;
            graphic.raycastTarget = input;
            return graphic;
        }

        internal static Image Frame(RectTransform rect, Color fill, bool input = false) =>
            Surface(rect, fill, input);

        internal static void Tooltip(RectTransform rect, bool input = false) =>
            Frame(rect, new Color32(13, 17, 18, 253), input);

        static GraphControlSurface Surface(RectTransform rect, Color fill, bool input)
        {
            var surface = rect.gameObject.AddComponent<GraphControlSurface>();
            surface.color = fill;
            surface.raycastTarget = input;
            surface.Edge = FrameEdge;
            return surface;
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

        internal Button Button(Transform parent, string title, Action activate, float size = 16, bool center = true, bool styled = true)
        {
            var rect = Rect(title, parent);
            var button = Button(rect, activate, styled && !string.IsNullOrEmpty(title));
            var label = Label(rect, title, size, center ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            Anchor(label.rectTransform, 0, 0, 1, 1, 8, 0, -8, 0);
            return button;
        }

        internal static Button Button(RectTransform rect, Action activate, bool styled = false) =>
            CreateButton(styled ? Surface(rect, Control, true) : Paint(rect, Field, true), activate);

        internal static RectTransform CloseButton(Transform parent, Action close)
        {
            var rect = Rect("Close", parent);
            Button(rect, close, styled: true);
            EditorSymbol.Put(rect, EditorSymbol.Kind.Close);
            return rect;
        }

        internal static Button CreateButton(Graphic image, Action activate)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.37f, 1.37f, 1.30f);
            colors.selectedColor = new Color(1.26f, 1.25f, 1.16f);
            colors.pressedColor = new Color(0.82f, 0.79f, 0.70f);
            button.colors = colors;
            button.onClick.AddListener(() => activate());
            return button;
        }

        internal static void SetToggle(Button button, bool active)
        {
            button.image.color = active ? ActiveControl : Control;
            button.GetComponentInChildren<TMP_Text>().color = active ? ActiveInk : Ink;
        }

        internal Button Dropdown(Transform parent, string title, Action activate, out RectTransform arrow, float size = 16)
        {
            var rect = Rect(title, parent);
            var button = CreateButton(Surface(rect, Recess, true), activate);
            var label = Label(rect, title, size, TextAlignmentOptions.Center);
            Anchor(label.rectTransform, 0, 0, 1, 1, 8, 0, -31, 0);
            var marker = Rect("Dropdown indicator", rect);
            Anchor(marker, 1, .5f, 1, .5f, -25, -9, -6, 9);
            Paint(marker, Control);
            arrow = EditorSymbol.Put(marker, EditorSymbol.Kind.Chevron).rectTransform;
            Anchor(arrow, 0, 0, 1, 1, 3, 3, -3, -3);
            return button;
        }

        internal static void DropdownOpen(RectTransform arrow, bool expanded) =>
            arrow.localRotation = expanded ? Quaternion.Euler(0, 0, 180) : Quaternion.identity;

        internal TMP_InputField Input(Transform parent, string hint, Action<string> change, int limit = 128, bool search = false)
        {
            var rect = Rect(hint, parent);
            rect.gameObject.SetActive(false);
            Image image = search ? Surface(rect, Recess, true) : Paint(rect, Field, true);
            var viewport = Rect("Text area", rect);
            Anchor(viewport, 0, 0, 1, 1, 8, 1, search ? -30 : -8, -1);
            viewport.gameObject.AddComponent<RectMask2D>();
            var value = Label(viewport, size: 16);
            Anchor(value.rectTransform, 0, 0, 1, 1, 3, 0, -3, 0);
            value.overflowMode = TextOverflowModes.Overflow;
            var placeholder = Label(viewport, hint, 16);
            Anchor(placeholder.rectTransform, 0, 0, 1, 1, 3, 0, -3, 0);
            placeholder.color = Muted;
            if (search)
            {
                placeholder.fontStyle = FontStyles.Italic;
                var icon = Rect("Search icon", rect);
                Anchor(icon, 1, .5f, 1, .5f, -26, -10, -6, 10);
                EditorSymbol.Put(icon, EditorSymbol.Kind.Inspect).color = Muted;
            }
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
            if (image is GraphControlSurface searchSurface)
            {
                input.onSelect.AddListener(_ => searchSurface.Edge = FocusEdge);
                input.onDeselect.AddListener(_ => searchSurface.Edge = FrameEdge);
            }
            else
            {
                input.onSelect.AddListener(_ => image.color = Selected);
                input.onDeselect.AddListener(_ => image.color = Field);
            }
            input.onValueChanged.AddListener(valueChanged => change(valueChanged));
            rect.gameObject.SetActive(true);
            return input;
        }

        internal static void AddVerticalScrollbar(ScrollRect view)
        {
            if (view.verticalScrollbar != null) return;
            var track = Rect("Vertical scrollbar", view.transform);
            Anchor(track, 1, 0, 1, 1, -12, 0, 0, 0);
            Anchor(view.viewport, 0, 0, 1, 1, 0, 0, -ScrollbarGutter, 0);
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

        internal static void FitVerticalScrollbar(ScrollRect view)
        {
            float right = view.content.rect.height > view.viewport.rect.height + .01f ? -ScrollbarGutter : 0;
            var edge = view.viewport.offsetMax;
            if (edge.x != right) view.viewport.offsetMax = new Vector2(right, edge.y);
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

    internal sealed class GraphControlSurface : Image
    {
        Color edge;
        internal Color Edge
        {
            get => edge;
            set { edge = value; SetVerticesDirty(); }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            Quad(mesh, rect.xMin, rect.xMax, rect.yMin, rect.yMax, color);
            if (rect.width <= 2 || rect.height <= 2) return;
            float left = rect.xMin + 1, right = rect.xMax - 1;
            float bottom = rect.yMin + 1, top = rect.yMax - 1;
            Quad(mesh, rect.xMin, rect.xMax, top, rect.yMax, edge);
            Quad(mesh, rect.xMin, rect.xMax, rect.yMin, bottom, edge);
            Quad(mesh, rect.xMin, left, bottom, top, edge);
            Quad(mesh, right, rect.xMax, bottom, top, edge);
        }

        static void Quad(VertexHelper mesh, float left, float right, float bottom, float top, Color color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, bottom), color, Vector2.zero);
            mesh.AddVert(new Vector2(left, top), color, Vector2.zero);
            mesh.AddVert(new Vector2(right, top), color, Vector2.zero);
            mesh.AddVert(new Vector2(right, bottom), color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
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
