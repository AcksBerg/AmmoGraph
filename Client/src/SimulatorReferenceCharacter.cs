using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        bool referenceUnavailable, referenceClickRejected;
        bool ShowReferenceCharacter => !referenceUnavailable && application.NativeAvailabilityIssue == null;
        const float ViewerFraction = .40f;
        const float CoverageRowHeight = 20;
        ScrollRect coverageScroll;
        bool coveragePending;
        float coverageAfter;

        void DrawTarget(EditorFlow flow)
        {
            flow.Text(T("Editor.Target"), 42, 23, GraphUi.Accent);
            float width = EditorFlow.Rect(targetScroll).rect.width;
            float viewerHeight = Mathf.Min(Mathf.Clamp(targetScroll.viewport.rect.height - 185, 225, 490),
                Mathf.Max(80, (width * ViewerFraction - 20) / .56f));
            var row = flow.Row(viewerHeight);
            var viewer = GraphUi.Rect("Compact reference viewer", row);
            EditorFlow.Place(viewer, 0, ViewerFraction, 0, viewerHeight);
            viewer.offsetMax -= new Vector2(5, 0);
            GraphUi.Paint(viewer, GraphUi.Background);
            if (ShowReferenceCharacter) DrawReferenceCharacter(viewer);
            else RowLabel(viewer, 0, 1, T("Editor.ReferenceUnavailable"), 15, GraphUi.Muted);

            var detail = GraphUi.Rect("Reference coverage and pellets", row);
            EditorFlow.Place(detail, ViewerFraction, 1, 0, viewerHeight);
            detail.offsetMin += new Vector2(5, 0);
            var details = new EditorFlow(ui, detail);
            details.Text(T("Editor.GeometricCoverage"), 30, 19, GraphUi.Accent);
            var list = details.Row(6 * (CoverageRowHeight + EditorFlow.RowSpacing) + 8);
            coverageScroll = GraphUi.Scroll(list, "Geometric coverage list", false, true);
            GraphUi.Anchor(EditorFlow.Rect(coverageScroll), 0, 0, 1, 1);
            GraphUi.AddVerticalScrollbar(coverageScroll);
            var pelletGroup = GraphUi.Rect("Pellet selection group", detail);
            var pellets = new EditorFlow(ui, pelletGroup);
            DrawPelletOptions(pellets);
            float pelletHeight = pellets.Height - EditorFlow.RowSpacing;
            float rowHeight = Mathf.Max(viewerHeight, details.Height + pelletHeight);
            details.ResizeLast(list, rowHeight - details.Height - pelletHeight);
            DrawCoverageRows();
            detail.offsetMin -= new Vector2(0, rowHeight - viewerHeight);
            EditorFlow.Place(pelletGroup, 0, 1, rowHeight - pelletHeight, pelletHeight);
            flow.ResizeLast(row, rowHeight - viewerHeight);
            if (application.State.Simulation.ResultOutdated) flow.Text(T("Editor.Outdated"), 29, 13, GraphUi.Muted);
        }

        void DrawPelletOptions(EditorFlow flow)
        {
            bool selectable = native?.HasMultipleProjectiles(Draft.FiringOrder) == true;
            string hint = T(selectable ? "Editor.PelletRule" : "Editor.PelletsInactive");
            flow.Text(T("Editor.Pellets"), 23, 16, selectable ? GraphUi.Ink : GraphUi.Muted);
            var row = flow.Row(34, GraphUi.Background);
            var field = Number(row, .012f, .29f, Draft.PelletHitPercent, SetPelletPercent, "Editor.PelletInvalid");
            field.interactable = selectable;
            field.gameObject.AddComponent<GraphHover>().Changed = over => { if (over) ShowTip(hint); else ClearTip(); };
            Button(row, .31f, .53f, "50%", () => SetPelletPercent(50), hint).interactable = selectable;
            Button(row, .55f, .77f, "75%", () => SetPelletPercent(75), hint).interactable = selectable;
            Button(row, .79f, 1, "100%", () => SetPelletPercent(100), hint).interactable = selectable;
            flow.Text(hint, 39, 13, GraphUi.Muted);
        }

        bool HasCoverageTarget => Draft.TargetKind == TargetSelectionKind.Precise && Draft.TargetMatchesEquipment &&
            (characterPreview?.GeometryDigest == null || Draft.PreciseTarget?.GeometryDigest == characterPreview.GeometryDigest) &&
            selectedZone() != null;

        void InvalidateCoverage()
        {
            coverage = null;
            coverageIssue = null;
            coveragePending = true;
            coverageAfter = Time.unscaledTime + .12f;
        }

        void TickCoverage()
        {
            if (coveragePending && Time.unscaledTime >= coverageAfter && HasCoverageTarget && equipmentIssue == null &&
                native != null && characterPreview?.Ready == true && application.NativeAvailabilityIssue == null)
                CheckCoverage();
        }

        internal void CheckCoverage()
        {
            coveragePending = false;
            coverage = null;
            coverageIssue = null;
            var watch = Stopwatch.StartNew();
            try { coverage = NativeProtectionPreview.Inspect(native.Adapter(), Draft); }
            catch (Exception error) { coverageIssue = new EditorIssue("Editor.Unresolved", error.Message); }
            log?.Invoke(FormattableString.Invariant($"Phase 4 coverage in {watch.Elapsed.TotalMilliseconds:F1} ms, contacts {coverage?.Contacts.Count ?? 0}"));
            DrawCoverageRows();
        }

        internal EditorIssue CoverageIssue => coverageIssue;

        void DrawCoverageRows()
        {
            if (coverageScroll == null) return;
            EditorFlow.Clear(coverageScroll.content);
            var flow = new EditorFlow(ui, coverageScroll.content);
            if (coverage == null)
            {
                var issue = coverageIssue ?? equipmentIssue;
                string textValue = issue?.Text(text) ?? T(!ShowReferenceCharacter ? "Editor.ReferenceUnavailable" : HasCoverageTarget
                    ? "Editor.CoveragePending" : "Editor.CoverageEmpty");
                CoverageRow(flow, textValue, 0, issue == null ? GraphUi.Muted : GraphUi.Negative);
            }
            else
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                string[] previous = Array.Empty<string>();
                foreach (var contact in coverage.Contacts)
                foreach (var match in contact.MatchingSlots)
                {
                    if (!seen.Add(match)) continue;
                    var path = match.Split('/');
                    var leaf = CoverageSlot(Draft.Equipment, path, path.Length - 1);
                    int prefix = 0;
                    while (prefix < previous.Length && prefix < path.Length && previous[prefix] == path[prefix]) prefix++;
                    for (int i = prefix; i < path.Length; i++)
                    {
                        var slot = i == path.Length - 1 ? leaf : CoverageSlot(Draft.Equipment, path, i);
                        CoverageRow(flow, slot?.Name ?? T("Editor.AttachmentSlot"), i, i == 0 ? GraphUi.Accent : GraphUi.Ink);
                    }
                    if (leaf?.Locked == false)
                        CoverageRow(flow, native.Describe(EditorDraft.At(Draft.Equipment, path)?.Template)?.LocalizedName ??
                            T("Editor.UnknownEquipment"), path.Length, GraphUi.Ink);
                    previous = path;
                }
                if (seen.Count == 0) CoverageRow(flow, T("Editor.Uncovered"), 0, GraphUi.Muted);
            }
            flow.End();
            coverageScroll.verticalNormalizedPosition = 1;
        }

        EditorSlot CoverageSlot(IReadOnlyList<EquipmentSpec> equipment, string[] path, int depth)
        {
            if (depth == 0) return native?.RootPresentation(path[0]);
            var parent = EditorDraft.At(equipment, path.Take(depth).ToArray());
            return parent == null ? null : native?.AttachmentPresentation(parent.Template, path[depth]);
        }

        void CoverageRow(EditorFlow flow, string value, int depth, Color color)
        {
            float indent = 7 + depth * 14;
            var row = flow.Row(CoverageRowHeight);
            var label = RowLabel(row, 0, 1, value, 15, color);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, indent, 0, -6, 0);
            label.enableWordWrapping = true;
            label.richText = false;
            float width = Mathf.Max(1, coverageScroll.viewport.rect.width - indent - 16);
            float needed = Mathf.Ceil(label.GetPreferredValues(value, width, 4096).y) + 2;
            if (needed > CoverageRowHeight) flow.ResizeLast(row, needed - CoverageRowHeight);
        }

        void DrawReferenceCharacter(RectTransform space)
        {
            if (referenceImage == null)
            {
                referenceImage = GraphUi.Rect("Native reference character", space).gameObject.AddComponent<RawImage>();
                referenceImage.color = Color.clear;
                var input = referenceImage.gameObject.AddComponent<ReferenceCharacterPointer>();
                input.OwnsInput = () => modal == null && characterPreview?.Ready == true;
                input.Move = delta =>
                {
                    if (characterPreview?.Ready != true) return;
                    characterPreview.Rotate(delta);
                    if (application.State.SetReferenceYaw(characterPreview.Yaw)) application.QueueGraphSave();
                };
                input.Select = SelectReferenceCharacter;
                input.Reject = () => characterPreview?.ReportInputRejection(modal == null ? (ReferencePickReason?)null : ReferencePickReason.Input);
            }
            else referenceImage.transform.SetParent(space, false);
            GraphUi.Anchor(referenceImage.rectTransform, 0, 0, 1, 1, 5, 5, -5, -5);
            var display = GraphUi.Rect("Selected reference location", space);
            GraphUi.Anchor(display, 0, 0, 1, 0, 6, 6, -6, 31);
            GraphUi.Paint(display, new Color32(16, 20, 22, 185));
            referenceStatus = RowLabel(display, 0, 1, "", 14, GraphUi.Ink);
            referenceStatus.raycastTarget = false;
            referenceStatus.overflowMode = TextOverflowModes.Ellipsis;

            var control = GraphUi.Rect("Show Plate Outline", display);
            var hit = GraphUi.Paint(control, Color.clear, true);
            var toggle = control.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = hit;
            var box = GraphUi.Rect("Checkbox", control);
            GraphUi.Anchor(box, 0, .5f, 0, .5f, 2, -7, 16, 7);
            GraphUi.Paint(box, GraphUi.Field);
            var check = GraphUi.Rect("Checked", box);
            GraphUi.Anchor(check, 0, 0, 1, 1, 3, 3, -3, -3);
            toggle.graphic = GraphUi.Paint(check, GraphUi.Accent);
            var label = ui.Label(control, T("Editor.ShowPlateOutline"), 14);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 20, 0, 0, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 14;
            float outlineWidth = Mathf.Min(display.rect.width * .58f, label.GetPreferredValues(label.text).x + 24);
            GraphUi.Anchor(control, 1, 0, 1, 1, -outlineWidth, 0, -3, 0);
            GraphUi.Anchor(referenceStatus.rectTransform, 0, 0, 1, 1, 5, 0, -outlineWidth - 4, 0);
            toggle.isOn = application.State.ShowPlateOutline;
            toggle.onValueChanged.AddListener(value =>
            {
                application.State.ShowPlateOutline = value;
                characterPreview?.SetPlateOutline(value);
                application.QueueGraphSave();
            });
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
                try
                {
                    characterPreview = new ReferenceTargetPreview(native, Draft, referenceImage, log, application.State.ReferenceYaw);
                    characterPreview.SetPlateOutline(application.State.ShowPlateOutline);
                }
                catch (Exception issue)
                {
                    MarkReferenceUnavailable(issue.Message);
                    return;
                }
            }
            characterPreview?.Tick(Draft);
            if (characterPreview?.Issue is string unavailable)
            {
                MarkReferenceUnavailable(unavailable);
                return;
            }
            if (characterPreview?.GeometryDigest is string digest && application.State.Simulation.ObserveTargetGeometry(digest))
            {
                InvalidateCoverage();
                application.QueueGraphSave();
            }
            if (referenceStatus == null) return;
            var selected = selectedZone();
            if (referenceClickRejected) referenceStatus.text = T("Editor.ReferencePointUnavailable");
            else if (Draft.TargetKind == TargetSelectionKind.Precise && (!Draft.TargetMatchesEquipment ||
                characterPreview?.GeometryDigest is string current && Draft.PreciseTarget?.GeometryDigest != current))
                referenceStatus.text = T("Editor.ReferencePointUnavailable");
            else if (selected != null && Draft.TargetKind == TargetSelectionKind.Precise) referenceStatus.text = ZoneName(selected);
            else if (Draft.TargetKind == TargetSelectionKind.Legacy && selected != null && characterPreview?.Ready == true)
                referenceStatus.text = T("Editor.ReferenceSavedPoint");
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

        void MarkReferenceUnavailable(string reason)
        {
            if (characterPreview?.Issue == null) log?.Invoke("Reference target unavailable · " + reason);
            CloseReferenceCharacter();
            referenceUnavailable = true;
            InvalidateCoverage();
            targetDirty = true;
        }

        void CloseReferenceCharacter()
        {
            characterPreview?.Dispose();
            characterPreview = null;
            if (referenceImage != null) UnityEngine.Object.Destroy(referenceImage.gameObject);
            referenceImage = null;
            referenceStatus = null;
            referenceUnavailable = referenceClickRejected = false;
        }
    }

    internal sealed class ReferenceCharacterPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerExitHandler, ICancelHandler
    {
        internal Func<bool> OwnsInput;
        internal Action<float> Move;
        internal Action<PointerEventData> Select;
        internal Action Reject;
        int pointer;
        bool pressed, dragging, click;

        public void OnPointerDown(PointerEventData value)
        {
            if (value.button != PointerEventData.InputButton.Left || pressed) return;
            if (!OwnsPoint(value))
            {
                if (value.pointerCurrentRaycast.gameObject == gameObject) Reject?.Invoke();
                return;
            }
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
