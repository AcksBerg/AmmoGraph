using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class PassiveEftVisuals : MonoBehaviour
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        readonly List<KeyValuePair<GameObject, int>> awaiting = new List<KeyValuePair<GameObject, int>>();
        Action failed;
        bool rejected;

        internal enum WindowKind { Inspect, Magazine, Confirmation }

        internal sealed class Artwork
        {
            internal Image Frame, Caption, Row, Selector, ConditionTrack, ConditionFill;
            internal Sprite[] Pattern;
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
                return new Artwork { Frame = frame, Caption = caption, Row = FindFrame(slot.transform),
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
                Pattern = new[] { (Sprite)Get(cell, "_topIcon"), (Sprite)Get(cell, "_loopIcon"), (Sprite)Get(cell, "_bottomIcon") }
            };
        }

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

        internal static PassiveEftVisuals Attach(RectTransform root, Action onFailure)
        {
            var owner = root.gameObject.AddComponent<PassiveEftVisuals>();
            owner.failed = onFailure;
            return owner;
        }

        internal void Place(Image source, RectTransform parent, string name)
        {
            if (source == null || rejected) return;
            var quarantine = GraphUi.Rect(name, parent);
            quarantine.gameObject.SetActive(false);
            GraphUi.Anchor(quarantine, 0, 0, 1, 1);
            quarantine.SetAsFirstSibling();
            if (source.GetComponent<RectTransform>() == null)
                throw new InvalidOperationException("Native artwork source is not rectangular");

            var clone = Instantiate(source.gameObject, quarantine, false);
            var image = clone.GetComponent<Image>();
            if (clone.activeInHierarchy || image == null)
                throw new InvalidOperationException("Native artwork must initialize under an inactive owner");
            foreach (Transform child in clone.transform) Destroy(child.gameObject);
            foreach (var component in clone.GetComponents<Component>())
                if (component != image && !(component is RectTransform) && !(component is CanvasRenderer) && component != null)
                    Destroy(component);
            image.raycastTarget = false;
            image.enabled = true;
            GraphUi.Anchor(image.rectTransform, 0, 0, 1, 1);
            image.rectTransform.localScale = Vector3.one;
            image.rectTransform.localRotation = Quaternion.identity;
            clone.SetActive(true);
            awaiting.Add(new KeyValuePair<GameObject, int>(quarantine.gameObject, Time.frameCount));
        }

        void LateUpdate()
        {
            if (rejected) return;
            for (int i = awaiting.Count - 1; i >= 0; i--)
            {
                var item = awaiting[i];
                if (item.Value == Time.frameCount) continue;
                awaiting.RemoveAt(i);
                if (item.Key == null) continue;
                if (item.Key.GetComponentsInChildren<Component>(true).Any(component =>
                    component == null || component.GetType() != typeof(RectTransform) &&
                    component.GetType() != typeof(CanvasRenderer) && component.GetType() != typeof(Image)))
                {
                    rejected = true;
                    failed();
                    return;
                }
                item.Key.SetActive(true);
            }
        }
    }
}
