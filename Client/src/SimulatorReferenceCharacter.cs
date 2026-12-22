using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        Texture2D referenceResetIcon;
        TextMeshProUGUI referenceStatus, referenceImpactAngle;
        RectTransform referenceInsertOutline;
        ReferenceTargetPreview characterPreview;
        bool referenceUnavailable, referenceClickRejected;
        string referenceUnavailableReason;
        bool ShowReferenceCharacter => !referenceUnavailable && application.NativeAvailabilityIssue == null;
        const float ViewerFraction = .40f;
        const float CoverageRowHeight = 20;
        const float ReferenceImageInset = 5;
        const float ReferenceOverlayInset = 7;
        const float ReferenceFooterHeight = 24;
        const float ReferenceFooterGap = 3;
        const float ReferenceOutlinePanelTop = ReferenceOverlayInset + ReferenceFooterHeight * 2 + ReferenceFooterGap;
        static readonly Color32 ReferenceFooterColor = new Color32(16, 20, 22, 225);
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
            var row = flow.Row(GraphUi.ControlHeight + 4, GraphUi.Background);
            const float fieldWidth = .30f, presetWidth = (1 - fieldWidth) / 3;
            var field = Number(row, 0, fieldWidth, Draft.PelletHitPercent, SetPelletPercent, "Editor.PelletInvalid");
            field.interactable = selectable;
            field.gameObject.AddComponent<GraphHover>().Changed = over => { if (over) ShowTip(hint); else ClearTip(); };
            Button(row, fieldWidth, fieldWidth + presetWidth, "50%", () => SetPelletPercent(50), hint).interactable = selectable;
            Button(row, fieldWidth + presetWidth, 1 - presetWidth, "75%", () => SetPelletPercent(75), hint).interactable = selectable;
            Button(row, 1 - presetWidth, 1, "100%", () => SetPelletPercent(100), hint).interactable = selectable;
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
            UpdateReferenceImpactAngle();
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
            UpdateReferenceImpactAngle();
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
                if (issue == null && !string.IsNullOrEmpty(referenceUnavailableReason))
                    textValue += "\n" + referenceUnavailableReason;
                CoverageRow(flow, textValue, 0, issue == null && referenceUnavailableReason == null ? GraphUi.Muted : GraphUi.Negative);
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
            label.overflowMode = TextOverflowModes.Overflow;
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
                input.OwnsInput = () => modal == null && characterPreview?.CanAdjustView == true;
                input.Rotate = delta =>
                {
                    characterPreview.Rotate(delta.x, delta.y);
                    if (application.State.SetReferenceRotation(characterPreview.Yaw, characterPreview.Pitch)) application.QueueGraphSave();
                };
                input.Pan = drag => characterPreview?.Pan(drag);
                input.Zoom = scroll => characterPreview?.Zoom(scroll);
                input.Select = SelectReferenceCharacter;
                input.Reject = () => characterPreview?.ReportInputRejection(modal == null ? (ReferencePickReason?)null : ReferencePickReason.Input);
            }
            else referenceImage.transform.SetParent(space, false);
            GraphUi.Anchor(referenceImage.rectTransform, 0, 0, 1, 1, ReferenceImageInset, ReferenceImageInset,
                -ReferenceImageInset, -ReferenceImageInset);
            DrawReferenceCameraReset(space);
            DrawReferenceImpactAngle(space);

            const float division = .54f;
            var display = GraphUi.Rect("Selected reference location", space);
            GraphUi.Anchor(display, 0, 0, division, 0, ReferenceOverlayInset, ReferenceOverlayInset,
                -ReferenceFooterGap / 2, ReferenceOverlayInset + ReferenceFooterHeight);
            GraphUi.Frame(display, ReferenceFooterColor);
            referenceStatus = RowLabel(display, 0, 1, "", 14, GraphUi.Ink);
            referenceStatus.raycastTarget = false;
            referenceStatus.overflowMode = TextOverflowModes.Ellipsis;

            var outlinePanel = GraphUi.Rect("Reference protection outlines", space);
            GraphUi.Anchor(outlinePanel, division, 0, 1, 0, ReferenceFooterGap / 2, ReferenceOverlayInset,
                -ReferenceOverlayInset, ReferenceOutlinePanelTop);
            ReferenceOutlineToggle(outlinePanel, "Show Plate Outline", "Editor.ShowPlateOutline", 0, ReferenceOverlay.PlateColor,
                application.State.ShowPlateOutline, value => application.State.ShowPlateOutline = value);
            referenceInsertOutline = ReferenceOutlineToggle(outlinePanel, "Show Integrated Outline", "Editor.ShowIntegratedOutline",
                ReferenceFooterHeight + ReferenceFooterGap, NativeSimulationPlot.LatestColor,
                application.State.ShowIntegratedOutline, value => application.State.ShowIntegratedOutline = value);
            ApplyReferenceSettings();
        }

        RectTransform ReferenceOutlineToggle(RectTransform parent, string name, string caption, float bottom, Color ink, bool initial, Action<bool> change)
        {
            var control = GraphUi.Rect(name, parent);
            GraphUi.Anchor(control, 0, 0, 1, 0, 0, bottom, 0, bottom + ReferenceFooterHeight);
            var toggle = control.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = GraphUi.Frame(control, ReferenceFooterColor, true);
            var box = GraphUi.Rect("Checkbox", control);
            GraphUi.Anchor(box, 0, .5f, 0, .5f, 6, -7, 20, 7);
            GraphUi.Paint(box, GraphUi.Field);
            var check = GraphUi.Rect("Checked", box);
            GraphUi.Anchor(check, 0, 0, 1, 1, 3, 3, -3, -3);
            var checkmark = GraphUi.Paint(check, ink);
            checkmark.enabled = initial;
            var label = ui.Label(control, T(caption), 14);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 24, 1, -6, -1);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 14;
            toggle.isOn = initial;
            toggle.onValueChanged.AddListener(value =>
            {
                checkmark.enabled = value;
                change(value);
                ApplyReferenceSettings();
                application.QueueGraphSave();
            });
            return control;
        }

        void ApplyReferenceSettings()
        {
            var settings = application.ReferenceTargetSettings;
            bool showInserts = settings?.ShowInsertOutlineToggle == true;
            if (referenceInsertOutline != null && referenceInsertOutline.gameObject.activeSelf != showInserts)
                referenceInsertOutline.gameObject.SetActive(showInserts);
            characterPreview?.SetProtectionOutlines(application.State.ShowPlateOutline, showInserts && application.State.ShowIntegratedOutline);
            characterPreview?.SetBrightness(settings?.Brightness ?? ReferenceTargetSettings.DefaultBrightness);
        }

        void DrawReferenceImpactAngle(RectTransform parent)
        {
            var display = GraphUi.Rect("Reference impact angle", parent);
            const float edge = ReferenceOverlayInset;
            GraphUi.Anchor(display, 0, 1, 0, 1, edge, -edge - GraphUi.ControlHeight, edge + 88, -edge);
            GraphUi.Frame(display, ReferenceFooterColor, true);
            var icon = GraphUi.Rect("Reference impact angle icon", display);
            GraphUi.Anchor(icon, 0, .5f, 0, .5f, 5, -12, 29, 12);
            EditorSymbol.Put(icon, EditorSymbol.Kind.ImpactAngle);
            referenceImpactAngle = ui.Label(display, "", 16, TextAlignmentOptions.MidlineRight);
            GraphUi.Anchor(referenceImpactAngle.rectTransform, 0, 0, 1, 1, 31, 0, -7, 0);
            UpdateReferenceImpactAngle();

            var tooltip = GraphUi.Rect("Reference impact angle tooltip", display);
            GraphUi.Tooltip(tooltip);
            var caption = ui.Label(tooltip, T("Editor.ImpactAngleTooltip"), 14);
            caption.enableWordWrapping = true;
            caption.overflowMode = TextOverflowModes.Overflow;
            GraphUi.Anchor(caption.rectTransform, 0, 0, 1, 1, 8, 5, -8, -5);
            float width = Mathf.Min(300, Mathf.Max(120, parent.rect.width - 2 * edge));
            float height = Mathf.Ceil(caption.GetPreferredValues(caption.text, width - 16, 10000).y) + 10;
            GraphUi.Anchor(tooltip, 0, 0, 0, 0, 0, -height - 4, width, -4);
            tooltip.gameObject.SetActive(false);
            display.gameObject.AddComponent<GraphHover>().Changed = over => tooltip.gameObject.SetActive(over && modal == null);
        }

        void UpdateReferenceImpactAngle()
        {
            if (referenceImpactAngle == null) return;
            referenceImpactAngle.text = coverage != null && HasCoverageTarget
                ? coverage.ImpactAngle.ToString("0.#", textCulture()) + "°" : "—";
        }

        void DrawReferenceCameraReset(RectTransform parent)
        {
            var reset = GraphUi.Rect("Reference camera reset", parent);
            const float edge = -ReferenceOverlayInset;
            GraphUi.Anchor(reset, 1, 1, 1, 1, edge - GraphUi.ControlHeight, edge - GraphUi.ControlHeight, edge, edge);
            GraphUi.Button(reset, ResetReferenceCamera, styled: true);
            if (referenceResetIcon == null) referenceResetIcon = LoadReferenceResetIcon();
            var resetIcon = GraphUi.Rect("Reference camera reset icon", reset).gameObject.AddComponent<RawImage>();
            GraphUi.Anchor(resetIcon.rectTransform, .5f, .5f, .5f, .5f, -10, -10, 10, 10);
            resetIcon.texture = referenceResetIcon;
            resetIcon.color = referenceResetIcon != null ? GraphUi.Ink : Color.clear;
            resetIcon.raycastTarget = false;

            var tooltip = GraphUi.Rect("Reference camera reset tooltip", reset);
            GraphUi.Tooltip(tooltip);
            var caption = ui.Label(tooltip, T("Editor.ResetReferenceCamera"), 14);
            GraphUi.Anchor(caption.rectTransform, 0, 0, 1, 1, 8, 0, -8, 0);
            float width = Mathf.Ceil(caption.GetPreferredValues(caption.text).x) + 16;
            GraphUi.Anchor(tooltip, 1, 0, 1, 0, -width, -28, 0, -4);
            tooltip.gameObject.SetActive(false);
            reset.gameObject.AddComponent<GraphHover>().Changed = over => tooltip.gameObject.SetActive(over && modal == null);
        }

        static Texture2D LoadReferenceResetIcon()
        {
            using (var source = typeof(SimulatorEditorView).Assembly.GetManifestResourceStream("AmmoGraph.Client.CameraResetIcon.png"))
            using (var bytes = new MemoryStream())
            {
                if (source == null) return null;
                source.CopyTo(bytes);
                var icon = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Reference camera reset icon" };
                if (ImageConversion.LoadImage(icon, bytes.ToArray(), true)) return icon;
                UnityEngine.Object.Destroy(icon);
                return null;
            }
        }

        void ResetReferenceCamera()
        {
            if (modal != null || characterPreview?.CanAdjustView != true) return;
            InterruptReferenceGesture();
            characterPreview.ResetCamera();
            if (application.State.SetReferenceRotation(null, null)) application.QueueGraphSave();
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
                    characterPreview = new ReferenceTargetPreview(native, Draft, referenceImage, log, application.State.ReferenceYaw,
                        ReferenceOutlinePanelTop - ReferenceImageInset, application.State.ReferencePitch);
                }
                catch (Exception issue)
                {
                    MarkReferenceUnavailable(issue.Message);
                    return;
                }
            }
            ApplyReferenceSettings();
            characterPreview?.Tick(Draft);
            if (characterPreview?.Issue is string unavailable)
            {
                MarkReferenceUnavailable(unavailable);
                return;
            }
            if (characterPreview?.GeometryDigest is string digest && application.State.Simulation.ObserveTargetGeometry(digest))
            {
                InvalidateCoverage();
                DrawCoverageRows();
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
            if (!characterPreview.CanPick(Draft))
            {
                characterPreview.ReportInputRejection();
                referenceClickRejected = true;
                return;
            }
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
            referenceUnavailableReason = reason;
            InvalidateCoverage();
            targetDirty = true;
        }

        void CloseReferenceCharacter()
        {
            characterPreview?.Dispose();
            characterPreview = null;
            if (referenceImage != null) UnityEngine.Object.Destroy(referenceImage.gameObject);
            referenceImage = null;
            if (referenceResetIcon != null) UnityEngine.Object.Destroy(referenceResetIcon);
            referenceResetIcon = null;
            referenceStatus = null;
            referenceImpactAngle = null;
            referenceInsertOutline = null;
            referenceUnavailable = referenceClickRejected = false;
            referenceUnavailableReason = null;
        }
    }

    internal sealed class ReferenceCharacterPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerExitHandler, ICancelHandler, IScrollHandler
    {
        internal Func<bool> OwnsInput;
        internal Action<Vector2> Rotate;
        internal Action<PointerEventData> Pan, Zoom;
        internal Action<PointerEventData> Select;
        internal Action Reject;
        int pointer;
        PointerEventData.InputButton button;
        bool pressed, dragging, click;

        public void OnPointerDown(PointerEventData value)
        {
            if (value.button == PointerEventData.InputButton.Middle || pressed) return;
            if (!OwnsPoint(value))
            {
                if (value.button == PointerEventData.InputButton.Left && value.pointerCurrentRaycast.gameObject == gameObject)
                    Reject?.Invoke();
                return;
            }
            pointer = value.pointerId;
            button = value.button;
            pressed = true;
            dragging = click = false;
        }
        public void OnPointerUp(PointerEventData value)
        {
            if (!Matches(value)) return;
            click = button == PointerEventData.InputButton.Left && pressed && !dragging && OwnsPoint(value);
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
            if (!pressed || !dragging || !Matches(value) || OwnsInput?.Invoke() != true) return;
            if (button == PointerEventData.InputButton.Right) Pan?.Invoke(value);
            else Rotate?.Invoke(value.delta);
        }
        public void OnEndDrag(PointerEventData value) { if (Matches(value)) CancelGesture(); }
        public void OnPointerExit(PointerEventData value)
        {
            if (Matches(value) && !dragging) pressed = click = false;
        }

        public void OnScroll(PointerEventData value)
        {
            if (!OwnsPoint(value) || value.scrollDelta.y == 0) return;
            Zoom?.Invoke(value);
            value.Use();
        }

        public void OnCancel(BaseEventData value) => CancelGesture();
        void OnDisable() => CancelGesture();
        void OnApplicationFocus(bool focused) { if (!focused) CancelGesture(); }
        internal void CancelGesture() => pressed = dragging = click = false;

        bool Matches(PointerEventData value) => value.pointerId == pointer && value.button == button;
        bool OwnsPoint(PointerEventData value) => OwnsInput?.Invoke() == true && value.pointerCurrentRaycast.gameObject == gameObject;
    }
}
