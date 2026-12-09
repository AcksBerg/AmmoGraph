using System;
using System.Linq;
using System.Reflection;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal static class PassiveEftVisuals
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal enum WindowKind { Inspect, Magazine, Confirmation }

        internal sealed class Artwork
        {
            internal Image Frame, Caption, Row, Selector, ConditionTrack, ConditionFill, EmptyMagazine, PresetFrame,
                PresetOpen, PresetClosed, Increment, Decrement, InvalidLoop;
            internal Sprite[] Pattern;
            internal Sprite Weight;
        }

        internal static Artwork Load(WindowKind kind)
        {
            NativeMenuContext.RequireMainThread();
            var context = ItemUiContext.Instance;
            if (context == null || !LocalTemplateData.NativeSupported)
                throw new NotSupportedException("Native popup assets require the verified menu context");
            var window = (Component)Get(context, kind == WindowKind.Inspect ? "_infoWindowTemplate" :
                kind == WindowKind.Magazine ? "_magPresetWindow" : "_messageWindow");
            var root = (RectTransform)Get(window, "_windowTransform");
            var heading = ((TMP_Text)Get(window, "_caption")).transform.parent;
            var frame = window.GetComponentsInChildren<Image>(true).FirstOrDefault(image =>
                image.name == (kind == WindowKind.Inspect ? "Inner" : "Background")) ?? FindFrame(root);
            var caption = heading.GetComponent<Image>() ?? heading.GetComponentsInChildren<Image>(true).FirstOrDefault(image =>
                image.sprite != null && !image.name.Contains("Close"));
            if (kind == WindowKind.Confirmation) return new Artwork { Frame = frame, Caption = caption };
            if (kind == WindowKind.Inspect)
            {
                var specification = Get(window, "_itemSpecificationPanel");
                var slot = (Component)Get(specification, "_modSlotViewPrefab");
                var condition = Get(specification, "_charDurability");
                var labels = Get(specification, "_itemLabels");
                var weight = Get(labels, "_weightText") as Component;
                var weightSprite = weight == null ? null : weight.transform.parent.GetComponentsInChildren<Image>(true)
                    .FirstOrDefault(image => image.sprite != null)?.sprite;
                return new Artwork { Frame = frame, Caption = caption, Row = FindFrame(slot.transform), Weight = weightSprite,
                    ConditionTrack = condition == null ? null : Get(condition, "Border") as Image,
                    ConditionFill = condition == null ? null : Get(condition, "Current") as Image };
            }

            var editor = Get(window, "_presetEditor");
            var cell = ((Array)Get(editor, "_ammoViews")).OfType<Component>().FirstOrDefault();
            var selected = (GameObject)Get(cell, "_ammoSelectedBack");
            var selector = (Component)Get(cell, "_ammoSelector");
            return new Artwork
            {
                Frame = frame, Caption = caption, Row = FindFrame(selected.transform), Selector = FindFrame(selector.transform),
                Pattern = new[] { (Sprite)Get(cell, "_topIcon"), (Sprite)Get(cell, "_loopIcon"), (Sprite)Get(cell, "_bottomIcon") },
                EmptyMagazine = FirstArtwork(((GameObject)Get(window, "_emptyIcon")).transform),
                PresetFrame = FirstArtwork(((GameObject)Get(window, "_presetsContainer")).transform),
                // Use directional artwork. The borrowed icons indicate the native list transition,
                // whose direction is opposite to the addon selector’s right-hand placement.
                PresetOpen = PresetIcon((Component)Get(window, "_showListButton")),
                PresetClosed = PresetIcon((Component)Get(window, "_hideListButton")),
                InvalidLoop = FirstArtwork(((GameObject)Get(Get(editor, "_loopGroup"), "Blocker")).transform),
                Increment = ((Button)Get(cell, "_incrementButton")).image,
                Decrement = ((Button)Get(cell, "_decrementButton")).image
            };
        }

        static Image FirstArtwork(Transform root) =>
            root.GetComponentsInChildren<Image>(true).FirstOrDefault(image => image.sprite != null);

        static Image PresetIcon(Component button) => button.GetComponentsInChildren<Image>(true)
            .FirstOrDefault(image => image.name == "NormalIcon" && image.sprite != null);

        static Image FindFrame(Transform root)
        {
            var images = root.GetComponentsInChildren<Image>(true);
            return images.Where(image => image.sprite != null)
                .OrderBy(image => Distance(image.transform, root))
                .ThenByDescending(image => image.rectTransform.rect.width * image.rectTransform.rect.height)
                .FirstOrDefault() ?? throw new NotSupportedException("Native visual frame has no sprite");
        }

        static int Distance(Transform child, Transform source)
        {
            int depth = 0;
            while (child != source) { child = child.parent; depth++; }
            return depth;
        }

        internal static object Get(object instance, string name)
        {
            if (instance == null) throw new NotSupportedException("Missing native popup reference " + name);
            for (Type type = instance.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, Fields | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(instance);
            }
            throw new MissingFieldException(instance.GetType().FullName, name);
        }

        internal static Image Place(Image source, RectTransform parent, string name)
        {
            if (source == null || parent == null) return null;
            var rect = GraphUi.Rect(name, parent);
            GraphUi.Anchor(rect, 0, 0, 1, 1);
            rect.SetAsFirstSibling();
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = source.sprite;
            image.overrideSprite = source.overrideSprite;
            image.material = source.material;
            image.color = source.color;
            image.type = source.type;
            image.preserveAspect = source.preserveAspect;
            image.fillCenter = source.fillCenter;
            image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            image.useSpriteMesh = source.useSpriteMesh;
            if (image.type == Image.Type.Filled)
            {
                image.fillMethod = source.fillMethod;
                image.fillOrigin = source.fillOrigin;
                image.fillAmount = source.fillAmount;
                image.fillClockwise = source.fillClockwise;
            }
            image.raycastTarget = false;
            return image;
        }
    }
}
