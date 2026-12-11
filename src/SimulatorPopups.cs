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
        void OpenMagazineChoices(string name, RectTransform anchor, EditorChoice[] choices, bool artwork = false, bool preset = false)
        {
            var panel = ProtectionPopup(preset ? "Simulator preset selection" : "Simulator magazine selector", anchor,
                artwork ? 405 : 330, 342);
            if (panel == null) return;
            TrackSelector(anchor);
            if (preset)
            {
                presetModal = modal;
                PassiveEftVisuals.Place(magazineArt.PresetFrame, panel, "Native preset selection artwork");
            }
            var header = GraphUi.Rect("Magazine selector header", panel);
            EditorFlow.Place(header, 0, 1, 0, 34);
            RowLabel(header, 0, .88f, name, 17, GraphUi.Accent);
            Button(header, .88f, 1, "×", CloseModal).gameObject.name = "Close";
            var searchRow = GraphUi.Rect("Magazine selector search", panel);
            EditorFlow.Place(searchRow, .015f, .985f, 35, 36);
            var scroll = GraphUi.Scroll(panel, "Magazine choices", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 4, 4, -4, -75);
            var list = ContinuousRows.Attach(scroll, 34);
            scroll.onValueChanged.AddListener(_ => ClearProtectionTip());
            var empty = ui.Label(panel, T("Editor.NoResults"));
            EditorFlow.Place(empty.rectTransform, .04f, .96f, 78, 35);
            string query = "";
            Action bind = () =>
            {
                ClearProtectionTip();
                var matching = choices.Where(choice => GraphNumbers.Matches(query, choice.Label, choice.Search)).ToArray();
                int columns = artwork && application.State.ProtectionTilePicker ? 3 : 1;
                list.RowHeight(columns == 1 ? 36 : 86);
                var entries = new List<ContinuousRows.Entry>();
                for (int i = 0; i < matching.Length; i += columns)
                {
                    int start = i;
                    entries.Add(new ContinuousRows.Entry(matching[i].Search, row =>
                    {
                        for (int column = 0; column < columns && start + column < matching.Length; column++)
                            DrawMagazineChoice(row, matching[start + column], column, columns);
                    }));
                }
                empty.gameObject.SetActive(matching.Length == 0);
                list.Set(entries, false);
            };
            var search = ui.Input(searchRow, preset ? T("Editor.PresetSearch") : T("Editor.Search"),
                value => { query = value; bind(); });
            GraphUi.Anchor(EditorFlow.Rect(search), 0, 0, artwork ? .74f : 1, 1, 0, 2, -3, -2);
            if (artwork)
            {
                var mode = Button(searchRow, .74f, 1, T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"),
                    () =>
                    {
                        application.State.ProtectionTilePicker = !application.State.ProtectionTilePicker;
                        application.QueueGraphSave();
                        bind();
                    });
                mode.gameObject.name = "Magazine picker layout";
                mode.onClick.AddListener(() => mode.GetComponentInChildren<TMP_Text>().text =
                    T(application.State.ProtectionTilePicker ? "Editor.Tiles" : "Editor.List"));
            }
            bind();
        }

        void DrawMagazineChoice(RectTransform row, EditorChoice choice, int column, int columns)
        {
            var option = ui.Button(row, choice.Label, () => { CloseModal(); choice.Select(); }, 14, false);
            option.gameObject.name = "Magazine choice " + (choice.Template ?? choice.Label);
            option.interactable = choice.Supported;
            if (choice.Selected) option.image.color = GraphUi.Selected;
            var rect = EditorFlow.Rect(option);
            GraphUi.Anchor(rect, (float)column / columns, 0, (float)(column + 1) / columns, 1, 1, 1, -2, -1);
            var label = option.GetComponentInChildren<TMP_Text>();
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.color = choice.Color ?? GraphUi.Ink;
            if (choice.Template != null)
            {
                var image = GraphUi.Rect("Choice image", rect);
                if (columns == 1)
                {
                    GraphUi.Anchor(image, 0, 0, 0, 1, 2, 1, 42, -1);
                    GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 48, 0, choice.Ammo != null ? -106 : choice.Detail == null ? -5 : -44, 0);
                }
                else
                {
                    GraphUi.Anchor(image, 0, .10f, 1, .77f, 4, 1, -4, 0);
                    GraphUi.Anchor(label.rectTransform, 0, .76f, 1, 1, 4, 0, -3, -1);
                }
                DrawCatalogImage(image, choice.Template);
            }
            if (choice.Detail != null)
            {
                var count = ui.Label(rect, choice.Detail, 12, TextAlignmentOptions.MidlineRight);
                GraphUi.Anchor(count.rectTransform, 1, 0, 1, columns == 1 ? 1 : .24f, -44, 0, -4, 0);
            }
            if (choice.Ammo == null) return;
            MagazineMetrics(rect, choice.Ammo, columns);
            var hover = option.gameObject.AddComponent<ProtectionDetailHover>();
            hover.Enter = pointer =>
            {
                if (ProtectionDetailHover.OwnsPointer(rect, pointer)) ShowMagazineAmmoTip(rect, choice.Ammo);
            };
            hover.Exit = () => ClearProtectionTip(rect);
        }

        void MagazineMetrics(RectTransform rect, ReferenceAmmo ammo, int columns)
        {
            var settings = application.State.Graph;
            string damage = GraphCatalog.AmmoPickerStat(reference, ammo, "Damage", "Editor.DamageAbbreviation", settings, text);
            string penetration = GraphCatalog.AmmoPickerStat(reference, ammo, "PenetrationPower", "Editor.PenetrationAbbreviation", settings, text);
            var dmg = ui.Label(rect, damage, 12, columns == 1 ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            var pen = ui.Label(rect, penetration, 12, TextAlignmentOptions.MidlineRight);
            if (columns == 1)
            {
                GraphUi.Anchor(dmg.rectTransform, 1, 0, 1, 1, -108, 0, -55, 0);
                GraphUi.Anchor(pen.rectTransform, 1, 0, 1, 1, -54, 0, -5, 0);
            }
            else
            {
                GraphUi.Anchor(dmg.rectTransform, 0, 0, .52f, .22f, 3, 0, 0, 0);
                GraphUi.Anchor(pen.rectTransform, .48f, 0, 1, .22f, 0, 0, -3, 0);
            }
        }

        void ShowMagazineAmmoTip(RectTransform owner, ReferenceAmmo ammo, bool loadingCell = false)
        {
            if (reference == null) return;
            var content = reference.AmmoTooltip(ammo, application.State.Graph, text);
            if (string.IsNullOrWhiteSpace(content)) return;
            BeginProtectionTip(owner);
            const int width = 300;
            var tooltip = ui.Label(protectionTip, content, 15, TextAlignmentOptions.TopLeft);
            tooltip.enableWordWrapping = true;
            float height = tooltip.GetPreferredValues(content, width - 18, 4096).y + 16;
            GraphUi.Anchor(tooltip.rectTransform, 0, 0, 1, 1, 9, 5, -9, -6);
            var bounds = PopupBounds(owner);
            float x = loadingCell ? bounds.center.x :
                bounds.xMax + width + 6 < root.rect.width ? bounds.xMax + 6 : bounds.xMin - width - 6;
            PlaceWindow(protectionTip, new Vector2(x, bounds.yMin), width, height);
        }

        void DrawCatalogImage(RectTransform parent, string template)
        {
            var image = GraphUi.Paint(parent, Color.white);
            image.preserveAspect = true;
            parent.gameObject.AddComponent<EditorThumbnail>().Bind(art, image, template, true);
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
            var panel = PushPopup("AmmoGraph confirmation", 0, 0, 1, 1);
            PassiveEftVisuals.Place(skin.Frame, panel, "Native confirmation frame");
            var caption = ui.Label(panel, title, 20);
            caption.color = GraphUi.Accent;
            GraphUi.Anchor(caption.rectTransform, 0, 1, 1, 1, 12, -36, -12, -5);
            var label = ui.Label(panel, detail, 16, TextAlignmentOptions.TopLeft);
            label.enableWordWrapping = true;
            label.richText = false;
            const float header = 38, footer = 43, padding = 12;
            float width = Mathf.Min(520, root.rect.width - 8);
            float room = Mathf.Max(20, Mathf.Min(440, root.rect.height - 8) - header - footer);
            float height = Mathf.Ceil(label.GetPreferredValues(detail, Mathf.Max(1, width - padding * 2), 4096).y) + 5;
            if (height > room)
            {
                var scroll = GraphUi.Scroll(panel, "Confirmation details", false, true);
                GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, padding, footer, -padding, -header);
                GraphUi.AddVerticalScrollbar(scroll);
                height = Mathf.Ceil(label.GetPreferredValues(detail, Mathf.Max(1, width - padding * 2 - 18), 4096).y) + 5;
                label.rectTransform.SetParent(scroll.content, false);
                EditorFlow.Place(label.rectTransform, 0, 1, 0, height);
                scroll.content.sizeDelta = new Vector2(0, height);
                height = room;
            }
            else GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, padding, footer, -padding, -header);
            float totalHeight = header + height + footer;
            PlaceWindow(panel, new Vector2((root.rect.width - width) / 2, (root.rect.height - totalHeight) / 2), width, totalHeight);
            var buttons = GraphUi.Rect("Confirm or cancel", panel);
            GraphUi.Anchor(buttons, 0, 0, 1, 0, padding, 6, -padding, 36);
            Button(buttons, 0, .48f, T("Editor.Cancel"), CloseModal);
            Button(buttons, .52f, 1, T("Editor.Confirm"), () => { CloseModal(); accept(); });
        }
    }

    internal sealed class SimulatorPresetButton : MonoBehaviour
    {
        internal Func<bool> Open;
        internal Button Button;
        internal Image OpenArt, ClosedArt;
        bool selected;
        void LateUpdate() { if (Open() != selected) Refresh(); }

        internal void Refresh()
        {
            selected = Open();
            Button.image.color = selected ? GraphUi.Selected : GraphUi.Field;
            if (OpenArt != null) OpenArt.gameObject.SetActive(selected);
            if (ClosedArt != null) ClosedArt.gameObject.SetActive(!selected);
        }
    }
}
