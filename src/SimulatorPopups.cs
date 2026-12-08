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
        RectTransform OpenNativeWindow(PassiveEftVisuals.WindowKind kind, out PassiveEftVisuals.Artwork artwork)
        {
            RectTransform panel = null;
            artwork = null;
            try
            {
                artwork = PassiveEftVisuals.Load(kind);
                panel = PushPopup(kind == PassiveEftVisuals.WindowKind.Inspect ? "Native Inspect" : "Native Magazine Presets",
                    .12f, .07f, .88f, .95f);
                PassiveEftVisuals.Place(artwork.Frame, panel, "Native window frame");
                return GraphUi.Rect("Owned window content", panel);
            }
            catch (Exception error)
            {
                if (panel != null) CloseModal();
                Error(new EditorIssue("Editor.PassiveUnavailable", error.GetBaseException().Message));
                return null;
            }
        }

        void PrepareWindow(RectTransform panel, string caption, PassiveEftVisuals.Artwork artSource)
        {
            EditorFlow.Clear(panel);
            GraphUi.Anchor(panel, 0, 0, 1, 1, 9, 9, -9, -9);
            var heading = GraphUi.Rect("Native caption", panel);
            EditorFlow.Place(heading, 0, 1, 0, 43);
            PassiveEftVisuals.Place(artSource.Caption, heading, "Native title artwork");
            RowLabel(heading, .015f, .82f, caption, 23, GraphUi.Accent);
            Button(heading, .86f, .995f, T("Graph.Close"), CloseModal);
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
                var names = removals.Select(removal => new
                {
                    Item = native.Describe(removal.Item.Template)?.LocalizedName ?? T("Editor.UnknownEquipment"),
                    Slot = SlotAt(baseline.Equipment, removal.Path)?.Name ?? T("Editor.AttachmentSlot")
                }).ToArray();
                string itemName = native.Describe(candidate)?.LocalizedName ?? T("Editor.UnknownEquipment");
                string message = names.Length == 1
                    ? string.Format(textCulture(), T("Editor.ConflictProposal"), itemName, names[0].Item, names[0].Slot)
                    : string.Format(textCulture(), T("Editor.ConflictMultiple"), itemName,
                        string.Join("\n", names.Select(name => string.Format(textCulture(), T("Editor.ConflictEntry"), name.Item, name.Slot))));
                var detail = problem.Detail ?? problem.Key;
                RuntimeDiagnostics.Current?.Event("Protection conflict: " + detail.Substring(0, Math.Min(detail.Length, 280)));
                Confirm(T("Editor.ConflictTitle"), message, () =>
                {
                    if (!ReferenceEquals(Draft, baseline) || native.EquipmentIssue(outcome, false) != null)
                    {
                        Error(new EditorIssue("Editor.ConflictChanged"));
                        return;
                    }
                    InvalidateInspections(selected);
                    foreach (var removal in removals) InvalidateInspections(removal.Path);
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
            PassiveEftVisuals.Place(skin.Frame, panel, "Native confirmation frame");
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
