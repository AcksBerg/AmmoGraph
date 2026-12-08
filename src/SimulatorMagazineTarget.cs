using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        static readonly string[] PatternNames = { "Editor.Start", "Editor.Middle", "Editor.End" };
        static readonly int[] PatternCells = { 1, 3, 1 };
        RectTransform presetModal;
        bool fullOrder;
        int loadPage;

        string ActiveCaliber => application.State.SimulatorCaliber;

        IEnumerable<ReferenceAmmo> AllowedRounds()
        {
            if (reference == null) return Enumerable.Empty<ReferenceAmmo>();
            var filter = reference.Selector(application.State.Graph);
            return reference.Reference.Data.Ammunition.Where(entry => entry.Variant != "pellet" &&
                filter.Allowed(entry) && native.SupportsCartridge(entry.TemplateId));
        }

        string EffectiveCaliber(string template) => native.Describe(template)?.Caliber;

        EditorItem[] EligibleRounds(string caliber, string magazine)
        {
            if (caliber == null || magazine != null && native.Describe(magazine)?.Supported != true) return Array.Empty<EditorItem>();
            var compatible = magazine == null ? null : native.CompatibleCartridges(magazine);
            return AllowedRounds().Select(entry => native.Describe(entry.TemplateId)).Where(item =>
                item.Caliber == caliber && (compatible == null || compatible.Contains(item.Id))).Distinct()
                .OrderBy(item => item.ShortName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        bool MagazineAccepts(string template, string caliber)
        {
            if (template == null) return true;
            return native.Describe(template)?.Supported == true &&
                native.CompatibleCartridges(template).Any(round => EffectiveCaliber(round) == caliber);
        }

        void ResolveSimulatorCaliber()
        {
            if (native == null || ActiveCaliber != null) return;
            var draft = Draft;
            var actual = EditorDraft.ConfiguredCartridges(draft).Select(EffectiveCaliber).Distinct().Take(2).ToArray();
            if (actual.Length == 0 && draft.MagazineTemplate != null && native.Describe(draft.MagazineTemplate)?.Supported == true)
                actual = native.CompatibleCartridges(draft.MagazineTemplate).Select(EffectiveCaliber).Distinct().Take(2).ToArray();
            if (actual.Length != 1 || actual[0] == null) return;
            application.State.SimulatorCaliber = actual[0];
            application.QueueGraphSave();
        }

        string CaliberCaption(string caliber)
        {
            if (caliber == null) return T("Editor.SelectCaliber");
            var known = reference?.Calibers.FirstOrDefault(entry => entry.Id == caliber) ??
                reference?.Calibers.FirstOrDefault(entry => GraphCatalog.RawCaliber(entry.Id) == caliber && entry.Ammunition[0].Variant != "pellet");
            return known == null ? NativeEditorData.Localize(caliber, GraphCatalog.NameKey(caliber)) :
                reference.CaliberName(known, application.State.Graph, text);
        }

        void SelectCaliber(string caliber)
        {
            var before = Draft;
            bool keepMagazine = MagazineAccepts(before.MagazineTemplate, caliber);
            var proposed = EditorDraft.ForCaliber(before, keepMagazine, id => EffectiveCaliber(id) == caliber);
            Action apply = () =>
            {
                if (!ReferenceEquals(Draft, before)) { MagazineError(new EditorIssue("Editor.ConflictChanged")); return; }
                application.State.SimulatorCaliber = caliber;
                magazineDirty = true;
                Commit(proposed);
            };
            if (ReferenceEquals(proposed, before)) { apply(); return; }
            var detail = new List<string>();
            if (before.MagazineTemplate != proposed.MagazineTemplate) detail.Add(T("Editor.CaliberClearsMagazine"));
            if (before.EditorPattern != proposed.EditorPattern || before.FiringOrder.Count != proposed.FiringOrder.Count)
                detail.Add(T("Editor.CaliberClearsLoad"));
            Confirm(T("Editor.SelectCaliber"), CaliberCaption(caliber) + "\n\n" + string.Join("\n", detail), apply);
        }

        void OpenCalibers(RectTransform anchor)
        {
            if (ToggleSelector(anchor) || modal != null || reference == null) return;
            var entries = AllowedRounds().GroupBy(entry => EffectiveCaliber(entry.TemplateId)).Where(group => group.Key != null)
                .Select(group => (Id: group.Key, Palette: reference.Caliber(group.First().CaliberId).ColorIndex))
                .OrderBy(entry => CaliberCaption(entry.Id), StringComparer.CurrentCultureIgnoreCase).ToArray();
            OpenMagazineChoices(T("Editor.SelectCaliber"), anchor, entries.Select(entry => new EditorChoice(
                NativeScatterPlot.CaliberSymbol(entry.Palette) + " " + CaliberCaption(entry.Id), entry.Id,
                () => SelectCaliber(entry.Id), selected: entry.Id == ActiveCaliber,
                color: NativeScatterPlot.CaliberColor(entry.Palette))).ToArray());
        }

        void DrawMagazine(EditorFlow flow)
        {
            if (magazineArt == null)
                magazineArt = PassiveEftVisuals.Load(PassiveEftVisuals.WindowKind.Magazine);
            flow.Text(T("Editor.Magazine"), 30, 20, GraphUi.Accent);
            var heading = flow.Row(103, GraphUi.Background);
            var card = GraphUi.Rect("Magazine card", heading);
            GraphUi.Anchor(card, .73f, 0, 1, 1, 2, 0, -4, 0);
            var tile = GraphUi.Rect("Magazine artwork", card);
            GraphUi.Anchor(tile, 0, 0, 1, 1, 0, 0, 0, -24);
            GraphUi.Paint(tile, GearBackground, true);
            var input = tile.gameObject.AddComponent<ProtectionCardInput>();
            input.OwnsInput = () => Active && modal == null && tile.gameObject.activeInHierarchy;
            input.Select = () => ChooseMagazine(card);
            SlotHeader(card, "Magazine", T("Editor.Magazine"),
                protectionArtwork != null && protectionArtwork.TryGetValue("Headwear", out var style) ? style : null,
                input, false, 24);
            var current = native.Describe(Draft.MagazineTemplate);
            if (current?.Supported == true)
            {
                var illustration = GraphUi.Rect("Configured magazine artwork", tile);
                GraphUi.Anchor(illustration, 0, 0, 1, 1, 4, 4, -4, -17);
                var image = GraphUi.Paint(illustration, Color.white);
                image.preserveAspect = true;
                var snapshot = Draft;
                illustration.gameObject.AddComponent<EditorThumbnail>().Bind(art, image, current.Id, true,
                    createConfigured: () => native.CreateMagazineArtwork(snapshot.MagazineTemplate, snapshot.FiringOrder));
                var label = RowLabel(tile, 0, 1, current.ShortName, 11, GraphUi.Ink);
                label.overflowMode = TextOverflowModes.Ellipsis;
                GraphUi.Anchor(label.rectTransform, 0, 1, 1, 1, 2, -18, -2, 0);
            }
            else PassiveEftVisuals.Place(magazineArt.EmptyMagazine, tile, "Native empty magazine");

            var caliber = ui.Button(heading, CaliberCaption(ActiveCaliber), () => OpenCalibers((RectTransform)heading), 16);
            caliber.interactable = reference != null;
            GraphUi.Anchor(EditorFlow.Rect(caliber), 0, .56f, .71f, 1, 4, 0, -2, -4);
            var count = RowLabel(heading, 0, .71f, MagazineCount(), 15, GraphUi.Ink);
            GraphUi.Anchor(count.rectTransform, 0, .27f, .71f, .57f, 5, 0, -2, 0);
            var loose = Button(heading, 0, .32f, T("Editor.Loose"), () => SetMagazine(null));
            GraphUi.Anchor(EditorFlow.Rect(loose), 0, 0, .32f, .25f, 4, 1, -3, 0);
            loose.interactable = Draft.MagazineTemplate != null;
            var exclusions = Button(heading, .33f, .71f, T("Graph.ExcludedMagazines"), openMagazineSettings);
            GraphUi.Anchor(EditorFlow.Rect(exclusions), .33f, 0, .71f, .25f, 1, 1, -2, 0);

            var controls = flow.Row(34, GraphUi.Background);
            var presets = ui.Button(controls, T("Editor.GamePresets"), () => OpenGamePresets(controls), 14);
            presets.gameObject.name = "Preset button";
            GraphUi.Anchor(EditorFlow.Rect(presets), 0, 0, .32f, 1, 2, 1, -3, -1);
            var closedArt = PassiveEftVisuals.Place(magazineArt.PresetClosed, EditorFlow.Rect(presets), "Native preset closed artwork");
            var openArt = PassiveEftVisuals.Place(magazineArt.PresetOpen, EditorFlow.Rect(presets), "Native preset open artwork");
            var state = controls.gameObject.AddComponent<SimulatorPresetButton>();
            state.Open = () => presetModal != null && modal == presetModal;
            state.Button = presets;
            state.OpenArt = openArt;
            state.ClosedArt = closedArt;
            state.Refresh();
            Button(controls, .32f, .66f, T(Draft.EditorPattern == null ? "Editor.PatternMode" : "Editor.ExactMode"), ChangeMode);
            Button(controls, .66f, 1, T("Editor.Order"), () => ShowFiringOrder(controls));
            DrawLoadingCells(flow);
            if (MagazineExcluded()) flow.Text(T("Editor.MagazineExcluded"), 38, 15, GraphUi.Negative);
            if (reference == null) flow.Text(T("Editor.MagazineReferenceMissing"), 38, 15, GraphUi.Muted);
            var issue = magazineIssue ?? CaliberIssue();
            if (issue != null) flow.Text(issue.Text(text), 43, 15, GraphUi.Negative);
            else if (Draft.FiringOrder.Count == 0)
                flow.Text(T(Draft.EditorPattern != null && Draft.EditorPattern.Loaded > 0 ? "Editor.PatternInvalid" : "Editor.EmptyMagazine"),
                    34, 15, GraphUi.Muted);
        }

        EditorIssue CaliberIssue()
        {
            if (!EditorDraft.ConfiguredCartridges(Draft).All(id => ActiveCaliber != null && EffectiveCaliber(id) == ActiveCaliber))
                return new EditorIssue("Editor.CaliberConflict");
            if (ActiveCaliber != null && !MagazineAccepts(Draft.MagazineTemplate, ActiveCaliber))
                return new EditorIssue("Editor.CaliberConflict");
            return null;
        }

        string MagazineCount()
        {
            int capacity = Draft.ImportedMagazineCapacity ?? (native.Describe(Draft.MagazineTemplate)?.Supported == true
                ? native.Capacity(Draft.MagazineTemplate) : 0);
            return T("Editor.Loaded") + " " + Draft.FiringOrder.Count +
                (capacity > 0 ? " / " + capacity : "  ·  " + T("Editor.Loose"));
        }

        bool MagazineExcluded() => application.State.Graph.ExcludedMagazines.Contains(Draft.MagazineTemplate);

        internal void OpenMagazinePopup()
        {
            Canvas.ForceUpdateCanvases();
            var scroll = content.content.rect.height - content.viewport.rect.height;
            if (scroll > 0) content.verticalNormalizedPosition = 1 - Mathf.Clamp01(gearHeight / scroll);
        }

        void DrawLoadingCells(EditorFlow flow)
        {
            var pattern = Draft.EditorPattern;
            var cells = new List<(CartridgeGroup Group, int Index, int Part, int Total)>();
            bool more = false;
            if (pattern == null)
                AddCells(EditorDraft.Groups(Draft.FiringOrder), -1, 5, cells, ref more);
            else
            {
                var amount = flow.Row(32);
                RowLabel(amount, 0, .70f, T("Editor.Loaded"), 15, GraphUi.Ink);
                Number(amount, .72f, 1, pattern.Loaded, SetPatternCount, "Editor.CountInvalid");
                var parts = new[] { pattern.Start, pattern.Middle, pattern.End };
                for (int part = 0; part < parts.Length; part++)
                    AddCells(parts[part], part, PatternCells[part], cells, ref more);
            }
            const int pageSize = 12;
            int pages = Math.Max(1, (cells.Count + pageSize - 1) / pageSize);
            loadPage = Mathf.Clamp(loadPage, 0, pages - 1);
            foreach (var cell in cells.Skip(loadPage * pageSize).Take(pageSize))
                DrawLoadingCell(flow, cell.Group, cell.Index, cell.Part, cell.Total);
            if (pages > 1)
            {
                var row = flow.Row(27);
                Button(row, 0, .20f, "‹", () => { loadPage--; magazineDirty = true; }).interactable = loadPage > 0;
                RowLabel(row, .23f, .78f, (loadPage + 1) + " / " + pages, 13, GraphUi.Ink);
                Button(row, .81f, 1, "›", () => { loadPage++; magazineDirty = true; }).interactable = loadPage + 1 < pages;
            }
            if (more || fullOrder)
            {
                var expansion = flow.Row(28);
                Button(expansion, 0, 1, T(fullOrder ? "Editor.CompactGroups" : "Editor.ExpandGroups"),
                    () => { fullOrder = !fullOrder; loadPage = 0; magazineDirty = true; });
            }
        }

        void AddCells(IReadOnlyList<CartridgeGroup> groups, int part, int compact,
            List<(CartridgeGroup Group, int Index, int Part, int Total)> cells, ref bool more)
        {
            int count = fullOrder ? Math.Max(compact, groups.Count + 1) : compact;
            more |= groups.Count >= compact;
            for (int i = 0; i < count; i++)
                cells.Add((i < groups.Count ? groups[i] : null, i, part, groups.Count));
        }

        void ShowFiringOrder(RectTransform anchor)
        {
            var panel = ProtectionPopup("Exact firing order", anchor, 388, 310);
            if (panel == null) return;
            var top = GraphUi.Rect("Firing order header", panel);
            EditorFlow.Place(top, 0, 1, 0, 34);
            RowLabel(top, 0, .84f, T("Editor.Order") + " · " + Draft.FiringOrder.Count, 16, GraphUi.Accent);
            Button(top, .86f, 1, "×", CloseModal).gameObject.name = "Close";
            var scroll = GraphUi.Scroll(panel, "Firing groups", false, true);
            GraphUi.Anchor(EditorFlow.Rect(scroll), 0, 0, 1, 1, 3, 3, -3, -37);
            var rows = ContinuousRows.Attach(scroll, 28);
            var entries = FiringRows().ToArray();
            if (entries.Length == 0)
                entries = new[] { new ContinuousRows.Entry("empty", row => RowLabel(row, 0, 1,
                    T("Editor.EmptyMagazine"), 15, GraphUi.Muted)) };
            rows.Set(entries, false);
        }

        void DrawLoadingCell(EditorFlow flow, CartridgeGroup group, int index, int part, int total)
        {
            var row = flow.Row(43, part == 1 ? new Color32(54, 35, 29, 255) : GearBackground);
            var silhouette = GraphUi.Rect("Native cartridge silhouette", row);
            GraphUi.Anchor(silhouette, .10f, 0, 1, 1, 0, 1, -4, -1);
            PassiveEftVisuals.Place(magazineArt.Row, silhouette, "Native cartridge cell");
            if (part >= 0)
            {
                var icon = GraphUi.Rect("Native composition icon", row);
                GraphUi.Anchor(icon, 0, .2f, .078f, .8f, 5, 0, -2, 0);
                CopySprite(icon, magazineArt.Pattern[part], group == null ? GraphUi.Muted : Color.white).preserveAspect = true;
                icon.gameObject.AddComponent<GraphHover>().Changed = over =>
                {
                    if (over) ShowTip(T(PatternNames[part]));
                    else ClearTip();
                };
                icon.GetComponent<Image>().raycastTarget = true;
            }
            var cell = GraphUi.Rect("Native selector cell", row);
            GraphUi.Anchor(cell, .09f, 0, .61f, 1, 1, 3, 0, -3);
            var pick = ui.Button(cell, "", () => ChooseCartridge(cell, id =>
            {
                patternPart = Math.Max(0, part);
                if (group == null)
                {
                    if (id != null) AddCartridge(id);
                }
                else ChangeGroup(index, id == null ? 0 : group.Count, id);
            }, group?.Template), 15, false);
            GraphUi.Anchor(EditorFlow.Rect(pick), 0, 0, 1, 1);
            pick.image.color = Color.clear;
            pick.interactable = ActiveCaliber != null && reference != null && (group != null || (index == total || index < (part < 0 ? 5 : PatternCells[part]) && index > total));
            var face = GraphUi.Rect("Native cartridge selector artwork", cell);
            GraphUi.Anchor(face, 0, 0, 0, 1, 0, 0, 42, 0);
            PassiveEftVisuals.Place(magazineArt.Selector, face, "Native selector artwork");
            if (group == null) return;
            var thumbnail = GraphUi.Rect("Cartridge image", face);
            GraphUi.Anchor(thumbnail, 0, 0, 1, 1, 5, 3, -8, -3);
            DrawCatalogImage(thumbnail, group.Template);
            var label = RowLabel(cell, 0, 1, native.Describe(group.Template)?.ShortName ?? group.Template, 14, GraphUi.Ink);
            GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 45, 0, -3, 0);
            label.overflowMode = TextOverflowModes.Ellipsis;

            Action<double> change = value => { patternPart = Math.Max(0, part); ChangeGroup(index, value); };
            Action<int> move = offset => { patternPart = Math.Max(0, part); Reorder(index, offset); };
            var minus = Button(row, .61f, .68f, "−", () => change(group.Count - 1));
            PassiveEftVisuals.Place(magazineArt.Decrement, EditorFlow.Rect(minus), "Native count decrement");
            Number(row, .68f, .78f, group.Count, change, "Editor.CountInvalid");
            var plus = Button(row, .78f, .85f, "+", () => change(group.Count + 1));
            PassiveEftVisuals.Place(magazineArt.Increment, EditorFlow.Rect(plus), "Native count increment");
            Button(row, .85f, .925f, "↑", () => move(-1), T("Editor.Up")).interactable = index > 0;
            Button(row, .925f, 1, "↓", () => move(1), T("Editor.Down")).interactable = index + 1 < total;
        }

        IEnumerable<ContinuousRows.Entry> FiringRows()
        {
            int shot = 1;
            foreach (var group in EditorDraft.Groups(Draft.FiringOrder))
            {
                int first = shot;
                shot += group.Count;
                yield return new ContinuousRows.Entry("shot" + first, row => RowLabel(row, 0, 1,
                    Prefix(first, group.Count) + "   " + (native.Describe(group.Template)?.ShortName ?? group.Template) +
                    (first == 1 ? "  ·  " + T("Editor.First") : ""), 15, first == 1 ? GraphUi.Accent : GraphUi.Ink));
            }
        }

        void OpenGamePresets(RectTransform anchor)
        {
            if (presetModal != null && modal == presetModal) { CloseModal(); return; }
            if (ActiveCaliber == null) { MagazineError(new EditorIssue("Editor.SelectCaliber")); return; }
            if (Draft.MagazineTemplate == null) { MagazineError(new EditorIssue("Editor.MustSelectMagazine")); return; }
            var source = application.ReadGameMagazinePresets();
            OpenMagazineChoices(T("Editor.GamePresets"), anchor, source.Where(preset => preset.Caliber == ActiveCaliber)
                .Select(preset => new EditorChoice(preset.Name, preset.Id, () => PreviewPreset(preset))).ToArray(), preset: true);
        }

        void PreviewPreset(NativeMagazinePresetImport preset)
        {
            try
            {
                var before = Draft;
                var imported = preset.Import(native, before.MagazineTemplate);
                var replacement = EditorDraft.Import(before, imported);
                var issue = native.MagazineIssue(replacement);
                if (issue != null) { MagazineError(issue); return; }
                string order = string.Join("  →  ", EditorDraft.Groups(imported.FiringOrder)
                    .Select(group => (native.Describe(group.Template)?.ShortName ?? group.Template) + " ×" + group.Count));
                Confirm(T("Editor.GamePresets"), string.Format(textCulture(), T("Editor.ImportPresetConfirm"), preset.Name,
                    imported.FiringOrder.Count) + "\n\n" + order, () =>
                {
                    if (ReferenceEquals(Draft, before)) Commit(replacement);
                    else MagazineError(new EditorIssue("Editor.ConflictChanged"));
                });
            }
            catch (Exception error) { MagazineError(NativeEditorData.Issue(error)); }
        }

        void ChooseMagazine(RectTransform card)
        {
            if (ToggleSelector(card) || modal != null) return;
            if (ActiveCaliber == null) { MagazineError(new EditorIssue("Editor.SelectCaliber")); return; }
            if (reference == null) { MagazineError(new EditorIssue("Editor.MagazineReferenceMissing")); return; }
            var allowed = new HashSet<string>(EligibleRounds(ActiveCaliber, null).Select(item => item.Id), StringComparer.Ordinal);
            var excluded = new HashSet<string>(application.State.Graph.ExcludedMagazines, StringComparer.Ordinal);
            var choices = native.Magazines().Where(item => item.Supported && !excluded.Contains(item.Id) &&
                native.CompatibleCartridges(item.Id).Overlaps(allowed));
            OpenMagazineChoices(T("Editor.MagazineCatalog"), card, choices.Select(item => new EditorChoice(
                item.ShortName, item.Name + " " + item.Id, () => SetMagazine(item.Id), true, item.Id, item.Id == Draft.MagazineTemplate,
                detail: native.Capacity(item.Id).ToString(textCulture()))).ToArray(), artwork: true);
        }

        static string Prefix(long first, int count) => count == 1 ? first.ToString(CultureInfo.InvariantCulture) :
            first.ToString(CultureInfo.InvariantCulture) + "–" + (first + count - 1).ToString(CultureInfo.InvariantCulture);

        internal void SetMagazine(string template)
        {
            var draft = Draft;
            if (template == draft.MagazineTemplate) return;
            if (template != null && ActiveCaliber != null && !MagazineAccepts(template, ActiveCaliber))
            { MagazineError(new EditorIssue("Editor.CaliberConflict")); return; }
            var replacement = EditorDraft.WithMagazine(draft, draft.FiringOrder, template, draft.EditorPattern);
            var issue = native.MagazineIssue(replacement);
            if (issue != null) { MagazineError(issue); return; }
            Commit(replacement);
        }

        void ChangeMode()
        {
            var draft = Draft;
            fullOrder = false;
            loadPage = 0;
            if (draft.EditorPattern == null)
            {
                if (draft.FiringOrder.Count > EditorDraft.MaximumGeneratedRounds)
                {
                    MagazineError(new EditorIssue("Editor.CapacityInvalid", EditorDraft.MaximumGeneratedRounds.ToString()));
                    return;
                }
                patternPart = 1;
                Commit(EditorDraft.ApplyPattern(draft, new MagazinePattern(null, EditorDraft.Groups(draft.FiringOrder),
                    null, draft.FiringOrder.Count)));
            }
            else
            {
                var explicitOrder = EditorDraft.WithMagazine(draft, draft.FiringOrder, draft.MagazineTemplate,
                    capacity: draft.ImportedMagazineCapacity);
                if (draft.FiringOrder.Count == 0 && EditorDraft.ConfiguredCartridges(draft).Any())
                    Confirm(T("Editor.Explicit"), T("Editor.DiscardPattern"), () => Commit(explicitOrder));
                else Commit(explicitOrder);
            }
        }

        List<CartridgeGroup> EditableGroups()
        {
            var pattern = Draft.EditorPattern;
            return pattern == null ? EditorDraft.Groups(Draft.FiringOrder) :
                (patternPart == 0 ? pattern.Start : patternPart == 1 ? pattern.Middle : pattern.End).ToList();
        }

        void SetPatternCount(double number)
        {
            int capacity = Draft.MagazineTemplate == null ? EditorDraft.MaximumGeneratedRounds :
                Math.Min(native.Capacity(Draft.MagazineTemplate), EditorDraft.MaximumGeneratedRounds);
            if (!(number >= 0 && number <= capacity) || number != Math.Floor(number))
            {
                MagazineError(new EditorIssue("Editor.CountInvalid"));
                return;
            }
            var pattern = Draft.EditorPattern;
            if (pattern != null)
                Commit(EditorDraft.ApplyPattern(Draft, new MagazinePattern(pattern.Start, pattern.Middle, pattern.End, (int)number)));
        }

        internal void ApplyPattern(MagazinePattern pattern) => Commit(EditorDraft.ApplyPattern(Draft, pattern));

        void ChooseCartridge(RectTransform anchor, Action<string> choose, string current = null)
        {
            if (ToggleSelector(anchor) || modal != null || ActiveCaliber == null || reference == null) return;
            var options = new List<EditorChoice>
            {
                new EditorChoice(T("Editor.Empty"), "", () => choose(null), selected: current == null)
            };
            var definitions = AllowedRounds().GroupBy(entry => entry.TemplateId)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            foreach (var item in EligibleRounds(ActiveCaliber, Draft.MagazineTemplate))
            {
                var ammo = definitions[item.Id];
                options.Add(new EditorChoice(item.ShortName, item.Name + " " + item.Id, () => choose(item.Id),
                    true, item.Id, item.Id == current, ammo: ammo));
            }
            OpenMagazineChoices(T("Editor.AmmoCatalog"), anchor, options.ToArray(), artwork: true);
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal void OpenCartridgePickerForProbe() => ChooseCartridge(magazinePanel, _ => { });
#endif

        internal void AddCartridge(string variant, int count = 1)
        {
            var groups = EditableGroups();
            groups.Add(new CartridgeGroup(EditorDraft.CartridgeId(variant), count));
            StoreGroups(groups);
        }

        internal void Reorder(int index, int offset)
        {
            var groups = EditableGroups();
            if (index < 0 || index >= groups.Count || index + offset < 0 || index + offset >= groups.Count) return;
            var item = groups[index];
            groups.RemoveAt(index);
            groups.Insert(index + offset, item);
            StoreGroups(groups);
        }

        void ChangeGroup(int index, double count, string replacement = null)
        {
            var groups = EditableGroups();
            if (index < 0 || index >= groups.Count) return;
            if (!(count >= 0 && count <= EditorDraft.MaximumGeneratedRounds) || Math.Floor(count) != count)
            {
                MagazineError(new EditorIssue("Editor.CountInvalid"));
                return;
            }
            if (count == 0) groups.RemoveAt(index);
            else groups[index] = new CartridgeGroup(EditorDraft.CartridgeId(replacement ?? groups[index].Template), (int)count);
            StoreGroups(groups);
        }

        void StoreGroups(List<CartridgeGroup> groups)
        {
            var draft = Draft;
            if (groups.Any(group => group.Template == null || group.Count <= 0) ||
                groups.Sum(group => (long)group.Count) > EditorDraft.MaximumGeneratedRounds)
            {
                MagazineError(new EditorIssue("Editor.CapacityInvalid", EditorDraft.MaximumGeneratedRounds.ToString()));
                return;
            }
            if (draft.EditorPattern == null && draft.MagazineTemplate != null &&
                groups.Sum(group => (long)group.Count) > native.Capacity(draft.MagazineTemplate))
            { MagazineError(new EditorIssue("Editor.CapacityInvalid", native.Capacity(draft.MagazineTemplate).ToString(textCulture()))); return; }
            if (draft.EditorPattern is MagazinePattern pattern)
                Commit(EditorDraft.ApplyPattern(draft, new MagazinePattern(patternPart == 0 ? groups : pattern.Start,
                    patternPart == 1 ? groups : pattern.Middle, patternPart == 2 ? groups : pattern.End, pattern.Loaded)));
            else Commit(EditorDraft.WithMagazine(draft, groups.SelectMany(group => Enumerable.Repeat(group.Template, group.Count)),
                draft.MagazineTemplate, capacity: draft.ImportedMagazineCapacity));
        }

        void MagazineError(EditorIssue issue) => Error(issue, 1);

        bool HeadDetail => application.State.SimulatorHeadDetail;
        bool showPlateCandidates;
        ImpactApproach PreferredSide => application.State.SimulatorRightSide ? ImpactApproach.Right : ImpactApproach.Left;

        HitZoneDescriptor selectedZone() => zones.FirstOrDefault(zone => zone.Id == Draft.HitZone);
        string RegionName(string part) => T("Editor." + part);
        static readonly Regex WordBoundary = new Regex("(?<=[a-z])(?=[A-Z])", RegexOptions.CultureInvariant);

        string ZoneName(HitZoneDescriptor zone)
        {
            string key = "Editor.Zone." + zone.Id;
            string translated = T(key);
            return translated == key ? WordBoundary.Replace(zone.Id, " ") : translated;
        }

        void DrawTarget(EditorFlow flow)
        {
            flow.Text(T("Editor.Target"), 42, 23, GraphUi.Accent);
            flow.Text(T("Editor.Pose"), 27, 15, GraphUi.Muted);
            var direction = flow.Row(34, GraphUi.Background);
            var isSide = Draft.Approach == ImpactApproach.Left || Draft.Approach == ImpactApproach.Right;
            var approaches = new[] { ImpactApproach.Front, ImpactApproach.Rear, PreferredSide, ImpactApproach.Above };
            for (int i = 0; i < approaches.Length; i++)
            {
                var approach = approaches[i];
                var button = Button(direction, i / 4f, (i + 1) / 4f, T(i == 2 ? "Editor.Side" : "Editor." + approach),
                    () => SetTarget(Draft.HitZone, approach, Draft.PelletHitPercent));
                if (i == 2 ? isSide : approach == Draft.Approach) button.image.color = GraphUi.Selected;
            }
            if (isSide)
            {
                var side = flow.Row(29);
                Button(side, 0, .5f, T("Editor.Left"), () => SetTarget(Draft.HitZone, ImpactApproach.Left, Draft.PelletHitPercent))
                    .image.color = Draft.Approach == ImpactApproach.Left ? GraphUi.Selected : GraphUi.Field;
                Button(side, .5f, 1, T("Editor.Right"), () => SetTarget(Draft.HitZone, ImpactApproach.Right, Draft.PelletHitPercent))
                    .image.color = Draft.Approach == ImpactApproach.Right ? GraphUi.Selected : GraphUi.Field;
            }
            var view = flow.Row(35, GraphUi.Background);
            Button(view, 0, .33f, T("Editor.TorsoView"), () => SetHeadDetail(false))
                .image.color = HeadDetail ? GraphUi.Field : GraphUi.Selected;
            Button(view, .33f, .66f, T("Editor.HeadDetail"), () => SetHeadDetail(true))
                .image.color = HeadDetail ? GraphUi.Selected : GraphUi.Field;
            Button(view, .66f, 1, T("Editor.ZoneList"), () => OpenZonePicker(null));
            var active = selectedZone();
            if (zones.Count != 0)
            {
                float height = Mathf.Clamp(targetScroll.viewport.rect.height - (isSide ? 225 : 195), 255, 540);
                var body = flow.Row(height, GraphUi.Background);
                float projectionWidth = Mathf.Min(targetScroll.viewport.rect.width * .64f, height * 1.05f);
                var graphic = GraphUi.Rect("Native hit-zone projection", body);
                GraphUi.Anchor(graphic, 0, 0, 0, 1, 5, 5, projectionWidth, -5);
                var information = RowLabel(body, 0, 1, "", 17, GraphUi.Ink);
                GraphUi.Anchor(information.rectTransform, 0, 0, 1, 1, projectionWidth + 10, 4, -8, -4);
                information.enableWordWrapping = true;
                Action<string> describe = id =>
                {
                    var pointing = id == null ? active : zones.FirstOrDefault(zone => zone.Id == id);
                    if (pointing == null) { information.text = T("Editor.ChooseZone"); return; }
                    string maximum = health.TryGetValue(pointing.BodyPart, out float value)
                        ? " · " + value.ToString("0.#", CultureInfo.InvariantCulture) + " HP" : "";
                    information.text = ZoneName(pointing) + "\n" + RegionName(pointing.BodyPart) + maximum;
                    if (id == null && !HitZoneProjection.VisibleZone(pointing, HeadDetail))
                        information.text += "\n\n" + T("Editor.ZoneOutsideProjection");
                };
                describe(null);
                graphic.gameObject.AddComponent<HitZoneProjection>().Bind(native.Adapter().GetCatalog(), Draft.Approach, HeadDetail,
                    Draft.HitZone, id => SetTarget(id, Draft.Approach, Draft.PelletHitPercent), describe);
            }
            var pellets = flow.Row(42, GraphUi.Background);
            bool selectable = native.HasMultipleProjectiles(Draft.FiringOrder);
            string hint = selectable ? T("Editor.PelletRule") : T("Editor.PelletsInactive");
            RowLabel(pellets, .011f, .37f, T("Editor.Pellets"), 18, selectable ? GraphUi.Ink : GraphUi.Muted);
            var field = Number(pellets, .375f, .52f, Draft.PelletHitPercent,
                value => SetTarget(Draft.HitZone, Draft.Approach, value), "Editor.PelletInvalid");
            field.interactable = selectable;
            field.gameObject.AddComponent<GraphHover>().Changed = over => { if (over) ShowTip(hint); else ClearTip(); };
            Button(pellets, .54f, .69f, "0%", () => SetTarget(Draft.HitZone, Draft.Approach, 0), hint).interactable = selectable;
            Button(pellets, .70f, .84f, "50%", () => SetTarget(Draft.HitZone, Draft.Approach, 50), hint).interactable = selectable;
            Button(pellets, .85f, 1, "100%", () => SetTarget(Draft.HitZone, Draft.Approach, 100), hint).interactable = selectable;
            flow.Text(hint, 32, 14, GraphUi.Muted);
            if (application.State.Simulation.ResultOutdated) flow.Text(T("Editor.Outdated"), 34, 15, GraphUi.Muted);
            if (active == null) return;

            var row = flow.Row(43);
            var check = Button(row, 0, .52f, T("Editor.Coverage"), CheckCoverage, equipmentIssue?.Text(text));
            check.interactable = equipmentIssue == null && application.NativeAvailabilityIssue == null;
            Button(row, .54f, 1, T("Editor.CandidatePlates") + " (" + active.PlateCollidersForBodyPart.Count + ")",
                () => { showPlateCandidates = !showPlateCandidates; targetDirty = true; });
            if (showPlateCandidates && active.PlateCollidersForBodyPart.Count > 0)
                flow.Text(string.Join(", ", active.PlateCollidersForBodyPart), 48, 14, GraphUi.Muted);
            flow.Text(T("Editor.CoverageLimit"), 43, 16, GraphUi.Muted);
            if (coverageIssue != null) flow.Text(coverageIssue.Text(text), 76, 17, GraphUi.Negative);
            if (coverage == null) return;
            flow.Text(T("Editor.CoverageRay"), 39, 19, GraphUi.Accent);
            foreach (var contact in coverage.Contacts)
                flow.Text((contact.Plate ?? contact.Collider) + "  ·  " +
                    (contact.MatchingSlots.Length == 0 ? T("Editor.Uncovered") : string.Join(", ", contact.MatchingSlots)), 47, 16);
        }

        void SetHeadDetail(bool selected)
        {
            application.State.SimulatorHeadDetail = selected;
            application.QueueGraphSave();
            targetDirty = true;
        }

        internal void OpenZonePicker(string healthPart)
        {
            OpenChoices(T("Editor.Zone"), zones.Where(zone => healthPart == null || zone.BodyPart == healthPart).Select(zone => new EditorChoice(
                ZoneName(zone), RegionName(zone.BodyPart), () => { CloseModal(); SetTarget(zone.Id, Draft.Approach, Draft.PelletHitPercent); })).ToArray());
        }

        internal void SetTarget(string zone, ImpactApproach approach, double percent)
        {
            if (!(percent >= 0 && percent <= 100))
            {
                Error(new EditorIssue("Editor.PelletInvalid"), 2);
                return;
            }
            if (approach == ImpactApproach.Right || approach == ImpactApproach.Left)
                application.State.SimulatorRightSide = approach == ImpactApproach.Right;
            if (zone == Draft.HitZone && approach == Draft.Approach && percent == Draft.PelletHitPercent) return;
            Commit(EditorDraft.WithTarget(Draft, zone, approach, percent));
        }

        internal void CheckCoverage()
        {
            coverageRequested = true;
            coverage = null;
            coverageIssue = null;
            var watch = Stopwatch.StartNew();
            try { coverage = NativeProtectionPreview.Inspect(native.Adapter(), Draft); }
            catch (Exception error) { coverageIssue = new EditorIssue("Editor.Unresolved", error.Message); }
            log?.Invoke(FormattableString.Invariant($"Phase 4 coverage in {watch.Elapsed.TotalMilliseconds:F1} ms, contacts {coverage?.Contacts.Count ?? 0}"));
            targetDirty = true;
        }

        internal EditorIssue CoverageIssue => coverageIssue;
    }
}
