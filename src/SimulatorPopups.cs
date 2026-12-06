using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        RectTransform OpenNativeWindow(PassiveEftVisuals.WindowKind kind, out PassiveEftVisuals visuals,
            out PassiveEftVisuals.Artwork artwork)
        {
            visuals = null;
            artwork = null;
            try
            {
                artwork = PassiveEftVisuals.Load(kind);
                var panel = PushPopup(kind == PassiveEftVisuals.WindowKind.Inspect ? "Native Inspect" : "Native Magazine Presets",
                    .12f, .07f, .88f, .95f);
                visuals = PassiveEftVisuals.Attach(panel, () =>
                {
                    CloseAllModals();
                    Error(new EditorIssue("Editor.PassiveUnavailable"));
                });
                visuals.Place(artwork.Frame, panel, "Native window frame");
                return GraphUi.Rect("Owned window content", panel);
            }
            catch (Exception error)
            {
                if (visuals != null) CloseModal();
                Error(new EditorIssue("Editor.PassiveUnavailable", error.GetBaseException().Message));
                return null;
            }
        }

        void PrepareWindow(RectTransform panel, string caption, PassiveEftVisuals skin, PassiveEftVisuals.Artwork artSource)
        {
            EditorFlow.Clear(panel);
            GraphUi.Anchor(panel, 0, 0, 1, 1, 9, 9, -9, -9);
            var heading = GraphUi.Rect("Native caption", panel);
            EditorFlow.Place(heading, 0, 1, 0, 43);
            skin.Place(artSource.Caption, heading, "Native title artwork");
            RowLabel(heading, .015f, .82f, caption, 23, GraphUi.Accent);
            Button(heading, .86f, .995f, T("Graph.Close"), CloseModal);
        }

        ScrollRect inspectScroll;

        void RenderInspect()
        {
            if (inspectScroll != null) inspectOffset = inspectScroll.content.anchoredPosition.y;
            var piece = EditorDraft.At(Draft.Equipment, selectedPath);
            if (piece == null)
            {
                if (modal != null && equipmentPopup.IsChildOf(modal)) CloseModal();
                return;
            }
            var item = native.Describe(piece.Template);
            PrepareWindow(equipmentPopup, T("Editor.Inspect") + " · " + (item?.Name ?? piece.Template), inspectVisuals, inspectArt);
            inspectScroll = GraphUi.Scroll(equipmentPopup, "Inspect characteristics and attachments", false, true);
            GraphUi.Anchor(EditorFlow.Rect(inspectScroll), 0, 0, 1, 1, 5, 5, -5, -48);
            GraphUi.AddVerticalScrollbar(inspectScroll);
            var flow = new EditorFlow(ui, inspectScroll.content);
            var preview = flow.Row(138, GraphUi.Field);
            if (item != null) Icon(preview, piece.Template, 111);
            var name = RowLabel(preview, .18f, .98f, item == null ? T("Editor.Missing") + " · " + piece.Template :
                ItemText(item) + (item.Material == null ? "" : "\n" + NativeEditorData.Localize(item.Material, item.Material)), 23, GraphUi.Ink);
            name.enableWordWrapping = true;
            if (selectedPath.Length > 1)
            {
                var parentPath = selectedPath.Take(selectedPath.Length - 1).ToArray();
                var breadcrumb = flow.Row(39, GraphUi.Background);
                Button(breadcrumb, 0, .35f, T("Editor.Back"), () => { inspectOffset = 0; inspectScroll = null; Inspect(parentPath); });
                RowLabel(breadcrumb, .37f, 1, string.Join(" / ", selectedPath), 16, GraphUi.Muted);
            }
            if (piece.OriginalMaxDurability.HasValue) Condition(flow, piece);
            if (piece.Toggle.HasValue)
            {
                var toggle = flow.Row(40, GraphUi.Background);
                RowLabel(toggle, .012f, .58f, T("Editor.Toggle"), 19, GraphUi.Ink);
                var path = selectedPath.ToArray();
                Button(toggle, .60f, 1, T(piece.Toggle.Value ? "Editor.On" : "Editor.Off"),
                    () => Toggle(path, !piece.Toggle.Value));
            }
            flow.Text(T("Editor.Attachments"), 33, 18);
            if (item?.Supported == true)
            {
                var slots = native.Attachments(piece.Template);
                var known = new HashSet<string>(slots.Select(slot => slot.Id), StringComparer.Ordinal);
                int columns = equipmentPopup.rect.width < 830 ? 2 : 3;
                for (int first = 0; first < slots.Length; first += columns)
                {
                    var row = flow.Row(126);
                    for (int i = first; i < slots.Length && i < first + columns; i++)
                    {
                        var slot = slots[i];
                        float left = (float)(i - first) / columns, right = left + 1f / columns;
                        var tile = GraphUi.Rect("Attachment slot " + slot.Id, row);
                        GraphUi.Anchor(tile, left, 0, right, 1, 2, 0, -2, 0);
                        DrawInspectSlot(tile, slot, selectedPath.Concat(new[] { slot.Id }).ToArray());
                    }
                }
                foreach (var missing in piece.Children.Where(child => !known.Contains(child.Slot)))
                {
                    var path = selectedPath.Concat(new[] { missing.Slot }).ToArray();
                    var row = flow.Row(46);
                    RowLabel(row, 0, .77f, missing.Slot + " · " + missing.Template, 17, GraphUi.Negative);
                    Button(row, .78f, 1, T("Editor.Remove"), () => Remove(path));
                }
                if (slots.Length == 0) flow.Text(T("Editor.NoAttachments"));
            }
            flow.End();
            inspectScroll.content.anchoredPosition = new Vector2(0, inspectOffset);
        }

        void DrawInspectSlot(RectTransform tile, EditorSlot slot, string[] path)
        {
            var installed = EditorDraft.At(Draft.Equipment, path);
            var item = installed == null ? null : native.Describe(installed.Template);
            GraphUi.Paint(tile, GraphUi.Field);
            inspectVisuals.Place(inspectArt.Row, tile, "Native attachment cell");
            var caption = GraphUi.Rect("Slot caption", tile);
            EditorFlow.Place(caption, 0, 1, 5, 30);
            var state = slot.Locked ? "Editor.Locked" : slot.Required ? "Editor.RequiredChip" : "Editor.Optional";
            RowLabel(caption, 0, 1, slot.Name + " · " + T(state), 15,
                slot.Required && installed == null ? GraphUi.Negative : GraphUi.Ink);
            var contents = GraphUi.Rect("Clickable attachment", tile);
            GraphUi.Anchor(contents, 0, 0, 1, 1, 3, 37, -3, -37);
            var label = item?.Name ?? (installed != null ? T("Editor.Missing") : T("Editor.Empty"));
            if (slot.Locked)
                RowLabel(contents, .25f, 1, label, 15, GraphUi.Muted);
            else
                Button(contents, 0, 1, label, () => ChooseEquipment(slot, path), T("Editor.Choose") + " · " + slot.Name);
            if (item != null) Icon(contents, item.Id, 35);
            var actions = GraphUi.Rect("Attachment actions", tile);
            GraphUi.Anchor(actions, 0, 0, 1, 0, 3, 2, -3, 33);
            if (installed != null)
            {
                Button(actions, 0, .51f, T("Editor.Inspect"), () =>
                {
                    inspectOffset = 0;
                    inspectScroll = null;
                    Inspect(path);
                });
                if (!slot.Locked && !slot.Required)
                    Button(actions, .53f, 1, T("Editor.Remove"), () => Remove(path));
            }
        }

        sealed class Removal
        {
            internal string[] Path;
            internal EquipmentSpec Item;
        }

        bool ProposeConflict(SimulationRequest baseline, EquipmentSpec[] proposed, string[] selected, string candidate, EditorIssue problem)
        {
            var alternatives = Removable(baseline.Equipment, Array.Empty<string>(), selected)
                .OrderBy(item => Descendants(item.Item).Count()).Take(48).ToArray();
            int checks = 0;
            foreach (var removals in Removals(alternatives))
            {
                if (++checks > 96) break;
                IReadOnlyList<EquipmentSpec> result = proposed;
                foreach (var removal in removals) result = EditorDraft.Replace(result, removal.Path, null);
                if (native.EquipmentIssue(result, false) != null) continue;
                var outcome = result;
                var names = removals.SelectMany(removal =>
                    Descendants(removal.Item).Select(item => native.Describe(item.Template)?.Name ?? item.Template));
                Confirm(T("Editor.ConflictTitle"), string.Format(textCulture(), T("Editor.ConflictProposal"),
                    native.Describe(candidate)?.Name ?? candidate, string.Join("\n", names), problem.Text(text)), () =>
                {
                    if (!ReferenceEquals(Draft, baseline) || native.EquipmentIssue(outcome, false) != null)
                    {
                        Error(new EditorIssue("Editor.ConflictChanged"));
                        return;
                    }
                    Commit(EditorDraft.WithEquipment(baseline, outcome));
                });
                return true;
            }
            return false;
        }

        IEnumerable<Removal> Removable(IReadOnlyList<EquipmentSpec> roots, string[] path, string[] selection)
        {
            foreach (var item in roots)
            {
                var childPath = path.Concat(new[] { item.Slot }).ToArray();
                if (childPath.SequenceEqual(selection) || childPath.Take(selection.Length).SequenceEqual(selection)) continue;
                var slot = SlotAt(Draft.Equipment, childPath);
                if (!selection.Take(childPath.Length).SequenceEqual(childPath) && slot?.Locked == false && !slot.Required)
                    yield return new Removal { Path = childPath, Item = item };
                foreach (var child in Removable(item.Children, childPath, selection)) yield return child;
            }
        }

        static IEnumerable<Removal[]> Removals(Removal[] choices)
        {
            foreach (var first in choices) yield return new[] { first };
            for (int i = 0; i < choices.Length; i++)
            for (int j = i + 1; j < choices.Length; j++)
            {
                var first = choices[i];
                var next = choices[j];
                if (!first.Path.Take(next.Path.Length).SequenceEqual(next.Path) &&
                    !next.Path.Take(first.Path.Length).SequenceEqual(first.Path))
                    yield return new[] { first, next };
            }
        }

        static IEnumerable<EquipmentSpec> Descendants(EquipmentSpec item) =>
            new[] { item }.Concat(item.Children.SelectMany(Descendants));

        CultureInfo textCulture() => reference?.Culture ?? CultureInfo.InvariantCulture;

        void Confirm(string title, string detail, Action accept)
        {
            PassiveEftVisuals.Artwork skin;
            try { skin = PassiveEftVisuals.Load(PassiveEftVisuals.WindowKind.Confirmation); }
            catch (Exception error) { Error(new EditorIssue("Editor.PassiveUnavailable", error.Message)); return; }
            var panel = PushPopup("AmmoGraph confirmation", .25f, .22f, .75f, .78f);
            var visuals = PassiveEftVisuals.Attach(panel, () => { CloseModal(); Error(new EditorIssue("Editor.PassiveUnavailable")); });
            visuals.Place(skin.Frame, panel, "Native confirmation frame");
            var flow = new EditorFlow(ui, panel);
            flow.Text(title, 47, 24, GraphUi.Accent);
            var message = GraphUi.Scroll(panel, "Confirmation details", false, true);
            GraphUi.Anchor(EditorFlow.Rect(message), 0, 0, 1, 1, 12, 65, -12, -52);
            GraphUi.AddVerticalScrollbar(message);
            var label = ui.Label(message.content, detail, 18, TextAlignmentOptions.TopLeft);
            label.enableWordWrapping = true;
            float height = Mathf.Max(140, label.GetPreferredValues(detail, Mathf.Max(260, panel.rect.width - 45), 4096).y + 22);
            EditorFlow.Place(label.rectTransform, 0, 1, 4, height);
            message.content.sizeDelta = new Vector2(0, height + 12);
            var buttons = GraphUi.Rect("Confirm or cancel", panel);
            GraphUi.Anchor(buttons, 0, 0, 1, 0, 10, 9, -10, 55);
            Button(buttons, 0, .48f, T("Editor.Cancel"), CloseModal);
            Button(buttons, .52f, 1, T("Editor.Confirm"), () => { CloseModal(); accept(); });
        }
    }
}
