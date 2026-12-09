using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        RawImage referenceImage;
        TextMeshProUGUI referenceStatus;
        ReferenceTargetPreview characterPreview;
        bool referenceUnavailable, legacyTargetOpen, referenceClickRejected;
        bool ShowReferenceCharacter => ReferenceTargetPreview.Enabled && !referenceUnavailable && application.NativeAvailabilityIssue == null;

        void DrawReferenceCharacter(EditorFlow flow)
        {
            var space = flow.Row(Mathf.Clamp(targetScroll.viewport.rect.height - 185, 225, 490), GraphUi.Background);
            if (referenceImage == null)
            {
                referenceImage = GraphUi.Rect("Native reference character", space).gameObject.AddComponent<RawImage>();
                var input = referenceImage.gameObject.AddComponent<ReferenceCharacterPointer>();
                input.OwnsInput = () => modal == null && characterPreview?.Ready == true;
                input.Move = delta => characterPreview?.Rotate(delta);
                input.Select = SelectReferenceCharacter;
            }
            else referenceImage.transform.SetParent(space, false);
            GraphUi.Anchor(referenceImage.rectTransform, 0, 0, 1, 1, 5, 5, -5, -5);
            var display = flow.Row(33, GraphUi.Background);
            referenceStatus = RowLabel(display, 0, .66f, "", 16, GraphUi.Ink);
            Button(display, .68f, 1, T("Editor.LegacyTarget"), () => { legacyTargetOpen = !legacyTargetOpen; targetDirty = true; });
            if (!legacyTargetOpen) return;
            var legacy = flow.Row(34, GraphUi.Background);
            Button(legacy, 0, .5f, T("Editor.ZoneList"), () => OpenZonePicker(null));
            Button(legacy, .51f, 1, T("Editor." + Draft.Approach), () => OpenChoices(T("Editor.LegacyTarget"),
                Enum.GetValues(typeof(ImpactApproach)).Cast<ImpactApproach>().Select(direction => new EditorChoice(
                    T("Editor." + direction), null, () => { CloseModal(); SetTarget(Draft.HitZone, direction, Draft.PelletHitPercent); })).ToArray()));
        }

        void TickReferenceCharacter()
        {
            if (referenceImage == null) return;
            if (!ShowReferenceCharacter || native == null)
            {
                CloseReferenceCharacter();
                targetDirty = true;
                return;
            }
            if (characterPreview == null && ReferenceTargetPreview.CanOpen)
            {
                try { characterPreview = new ReferenceTargetPreview(native, Draft, referenceImage, log); }
                catch (Exception issue)
                {
                    FallBackToLegacyReference(issue.Message);
                    return;
                }
            }
            characterPreview?.Tick(Draft);
            if (characterPreview?.Issue is string unavailable)
            {
                FallBackToLegacyReference(unavailable);
                return;
            }
            if (referenceStatus == null) return;
            var selected = selectedZone();
            if (referenceClickRejected) referenceStatus.text = T("Editor.ReferencePointUnavailable");
            else if (Draft.TargetKind == TargetSelectionKind.Precise && !Draft.TargetMatchesEquipment)
                referenceStatus.text = T("Editor.ReferencePointUnavailable");
            else if (selected != null) referenceStatus.text = Draft.TargetKind == TargetSelectionKind.Legacy
                ? T("Editor.LegacyTarget") + " · " + ZoneName(selected) : ZoneName(selected);
            else referenceStatus.text = T(characterPreview?.Ready == true ? "Editor.ReferenceClick" : "Editor.ReferenceLoading");
        }

        void SelectReferenceCharacter(PointerEventData pointer)
        {
            if (characterPreview == null || modal != null) return;
            var pick = characterPreview.Pick(pointer, out string zone);
            referenceClickRejected = pick == null;
            if (pick == null) return;
            Commit(EditorDraft.WithPreciseTarget(Draft, zone, pick));
        }

        void InterruptReferenceGesture()
        {
            if (referenceImage != null) referenceImage.GetComponent<ReferenceCharacterPointer>().CancelGesture();
        }

        void FallBackToLegacyReference(string reason)
        {
            if (characterPreview?.Issue == null) log?.Invoke("Reference target unavailable · " + reason);
            CloseReferenceCharacter();
            referenceUnavailable = true;
            targetDirty = true;
        }

        void CloseReferenceCharacter()
        {
            characterPreview?.Dispose();
            characterPreview = null;
            if (referenceImage != null) UnityEngine.Object.Destroy(referenceImage.gameObject);
            referenceImage = null;
            referenceStatus = null;
            referenceUnavailable = referenceClickRejected = legacyTargetOpen = false;
        }
    }

    internal sealed class ReferenceCharacterPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerExitHandler, ICancelHandler
    {
        internal Func<bool> OwnsInput;
        internal Action<float> Move;
        internal Action<PointerEventData> Select;
        int pointer;
        bool pressed, dragging, click;

        public void OnPointerDown(PointerEventData value)
        {
            if (value.button != PointerEventData.InputButton.Left || pressed || !OwnsPoint(value)) return;
            pointer = value.pointerId;
            pressed = true;
            dragging = click = false;
        }
        public void OnPointerUp(PointerEventData value)
        {
            if (!Matches(value)) return;
            click = pressed && !dragging && OwnsPoint(value);
            pressed = dragging = false;
        }
        public void OnPointerClick(PointerEventData value)
        {
            if (!click || !Matches(value)) return;
            click = false;
            if (OwnsPoint(value)) Select?.Invoke(value);
        }
        public void OnBeginDrag(PointerEventData value) { if (pressed && Matches(value)) dragging = true; }
        public void OnDrag(PointerEventData value)
        {
            if (pressed && dragging && Matches(value) && OwnsInput?.Invoke() == true) Move?.Invoke(value.delta.x);
        }
        public void OnEndDrag(PointerEventData value) { if (Matches(value)) CancelGesture(); }
        public void OnPointerExit(PointerEventData value)
        {
            if (value.pointerId == pointer && !dragging) pressed = click = false;
        }

        public void OnCancel(BaseEventData value) => CancelGesture();
        void OnDisable() => CancelGesture();
        void OnApplicationFocus(bool focused) { if (!focused) CancelGesture(); }
        internal void CancelGesture() => pressed = dragging = click = false;

        bool Matches(PointerEventData value) => value.pointerId == pointer && value.button == PointerEventData.InputButton.Left;
        bool OwnsPoint(PointerEventData value) => OwnsInput?.Invoke() == true && value.pointerCurrentRaycast.gameObject == gameObject;
    }
}
