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
        static readonly string[] PatternNames = { "Editor.Top", "Editor.Repeating", "Editor.Bottom" };
        RectTransform presetModal;
        Dictionary<string, EditorItem[]> magazineCatalog;
        ReferenceAmmo[] allowedRounds;
        SimulationRequest reconciledMagazine;
        EditorIssue patternIssue, catalogIssue;

        string ActiveCaliber => application.State.SimulatorCaliber;
        NativeMagazinePattern DisplayPattern => Draft.NativePattern ?? NativeMagazinePattern.Empty;
        static bool LegacyLoad(SimulationRequest draft) => draft.NativePattern == null &&
            (draft.EditorPattern != null || draft.ImportedMagazineCapacity.HasValue || draft.FiringOrder.Count != 0);

        void InvalidateMagazineCatalog()
        {
            magazineCatalog = null;
            allowedRounds = null;
            reconciledMagazine = null;
            catalogIssue = null;
        }

        ReferenceAmmo[] AllowedRounds()
        {
            if (reference == null) return Array.Empty<ReferenceAmmo>();
            if (allowedRounds != null) return allowedRounds;
            var filter = reference.Selector(application.State.Graph);
            return allowedRounds = reference.Reference.Data.Ammunition.Where(entry => entry.Variant != "pellet" &&
                filter.Allowed(entry) && native.SupportsCartridge(entry.TemplateId)).ToArray();
        }

        string EffectiveCaliber(string template) => native.Describe(template)?.Caliber;

        Dictionary<string, EditorItem[]> MagazineCatalog()
        {
            if (magazineCatalog != null) return magazineCatalog;
            try { return magazineCatalog = ReadMagazineCatalog(); }
            catch (Exception error) when (!(error is OutOfMemoryException))
            {
                catalogIssue = NativeEditorData.Issue(error);
                return magazineCatalog = new Dictionary<string, EditorItem[]>(StringComparer.Ordinal);
            }
        }

        Dictionary<string, EditorItem[]> ReadMagazineCatalog()
        {
            var byRound = AllowedRounds().GroupBy(entry => entry.TemplateId).ToDictionary(group => group.Key,
                group => EffectiveCaliber(group.Key), StringComparer.Ordinal);
            var lists = new Dictionary<string, List<EditorItem>>(StringComparer.Ordinal);
            var excluded = new HashSet<string>(application.State.Graph.ExcludedMagazines, StringComparer.Ordinal);
            foreach (var item in native.Magazines())
            {
                if (!item.Supported || excluded.Contains(item.Id)) continue;
                var calibers = native.CompatibleCartridges(item.Id).Where(byRound.ContainsKey)
                    .Select(round => byRound[round]).Where(caliber => caliber != null).Distinct();
                foreach (var caliber in calibers)
                {
                    if (native.Capacity(item.Id) < 1 || native.Capacity(item.Id) > EditorDraft.MaximumGeneratedRounds) break;
                    if (!lists.TryGetValue(caliber, out var list)) lists.Add(caliber, list = new List<EditorItem>());
                    list.Add(item);
                }
            }
            return lists.ToDictionary(entry => entry.Key, entry => entry.Value.ToArray(), StringComparer.Ordinal);
        }

        EditorItem[] EligibleMagazines(string caliber) => caliber != null && MagazineCatalog().TryGetValue(caliber, out var choices)
            ? choices : Array.Empty<EditorItem>();

        EditorItem[] EligibleRounds(string caliber, string magazine)
        {
            if (magazine == null) return Array.Empty<EditorItem>();
            var compatible = native.CompatibleCartridges(magazine);
            return AllowedRounds().Select(entry => native.Describe(entry.TemplateId)).Where(item =>
                item.Caliber == caliber && compatible.Contains(item.Id)).Distinct()
                .OrderBy(item => item.ShortName, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
        }

        void ResolveSimulatorCaliber()
        {
            if (native == null || reference == null) return;
            var draft = Draft;
            if (reconciledMagazine != null && SameLoading(reconciledMagazine, draft)) return;
            var catalog = MagazineCatalog();
            string previous = ActiveCaliber;
            string caliber = previous ?? EditorDraft.InitialCaliber(reference.Calibers.Select(entry => GraphCatalog.RawCaliber(entry.Id)),
                application.State.Graph.Calibers.Select(GraphCatalog.RawCaliber), catalog.Keys);
            var eligible = EligibleMagazines(caliber);
            if (caliber != previous)
            {
                application.State.SimulatorCaliber = caliber;
                application.QueueGraphSave();
            }
            patternIssue = null;
            if (LegacyLoad(draft))
            {
                if (eligible.Any(item => item.Id == draft.MagazineTemplate) && TryMigrateMagazine(draft, caliber, out var migrated))
                    Commit(migrated);
            }
            else if (draft.MagazineTemplate == null && eligible.Length != 0)
                ApplyNativePattern(eligible[0].Id, DisplayPattern);
            else if (draft.NativePattern != null && draft.MagazineTemplate != null && caliber != null)
            {
                var result = Plan(draft.MagazineTemplate, caliber, draft.NativePattern, out patternIssue);
                if (!draft.FiringOrder.SequenceEqual(result))
                    Commit(EditorDraft.WithNativePattern(draft, draft.MagazineTemplate, draft.NativePattern, result));
            }
            reconciledMagazine = Draft;
            magazineDirty = true;
        }

        static bool SameLoading(SimulationRequest first, SimulationRequest second) => ReferenceEquals(first, second) ||
            first.MagazineTemplate == second.MagazineTemplate && ReferenceEquals(first.NativePattern, second.NativePattern) &&
            ReferenceEquals(first.EditorPattern, second.EditorPattern) && first.ImportedMagazineCapacity == second.ImportedMagazineCapacity &&
            first.FiringOrder.SequenceEqual(second.FiringOrder);

        bool TryMigrateMagazine(SimulationRequest draft, string caliber, out SimulationRequest migrated)
        {
            migrated = null;
            int capacity = native.Capacity(draft.MagazineTemplate);
            if (capacity < 1 || draft.FiringOrder.Count != capacity ||
                draft.ImportedMagazineCapacity.HasValue && draft.ImportedMagazineCapacity != capacity) return false;
            var pattern = EditorDraft.LegacyPatternCandidate(draft);
            if (pattern == null) return false;
            var order = Plan(draft.MagazineTemplate, caliber, pattern, out var issue);
            if (issue != null || !draft.FiringOrder.SequenceEqual(order)) return false;
            migrated = EditorDraft.WithNativePattern(draft, draft.MagazineTemplate, pattern, order);
            return true;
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
            if (caliber == ActiveCaliber) return;
            var magazine = EligibleMagazines(caliber).FirstOrDefault();
            if (magazine == null) { MagazineError(new EditorIssue("Editor.NoEligibleMagazines")); return; }
            var compatible = native.CompatibleCartridges(magazine.Id);
            var before = Draft;
            application.State.SimulatorCaliber = caliber;
            if (LegacyLoad(before) && EditorDraft.ConfiguredCartridges(before).All(id =>
                compatible.Contains(id) && EffectiveCaliber(id) == caliber) && before.FiringOrder.Count <= native.Capacity(magazine.Id))
            {
                Commit(EditorDraft.WithMagazine(before, before.FiringOrder, magazine.Id, before.EditorPattern, native.Capacity(magazine.Id)));
                return;
            }
            var pattern = before.NativePattern ?? EditorDraft.LegacyPatternCandidate(before) ?? NativeMagazinePattern.Empty;
            ApplyNativePattern(magazine.Id, pattern.Retain(id => compatible.Contains(id) && EffectiveCaliber(id) == caliber));
        }

        void OpenCalibers(RectTransform anchor)
        {
            if (ToggleSelector(anchor) || modal != null || reference == null) return;
            var catalog = MagazineCatalog();
            var known = reference.Calibers.GroupBy(entry => GraphCatalog.RawCaliber(entry.Id), StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().ColorIndex, StringComparer.Ordinal);
            var calibers = reference.Calibers.Select(entry => GraphCatalog.RawCaliber(entry.Id))
                .Concat(catalog.Keys.OrderBy(id => id, StringComparer.Ordinal))
                .Where(catalog.ContainsKey).Distinct(StringComparer.Ordinal);
            OpenMagazineChoices(T("Editor.SelectCaliber"), anchor, calibers.Select((caliber, index) =>
            {
                int palette = known.TryGetValue(caliber, out int color) ? color : reference.Calibers.Length + index;
                return new EditorChoice(NativeScatterPlot.CaliberSymbol(palette) + " " + CaliberCaption(caliber), caliber,
                    () => SelectCaliber(caliber), selected: caliber == ActiveCaliber, color: NativeScatterPlot.CaliberColor(palette));
            }).ToArray());
        }

        void DrawMagazine(EditorFlow flow)
        {
            if (magazineArt == null) magazineArt = PassiveEftVisuals.Load(PassiveEftVisuals.WindowKind.Magazine);
            flow.Text(T("Editor.Magazine"), 30, 20, GraphUi.Accent);
            var heading = flow.Row(103, GraphUi.Background);
            var card = GraphUi.Rect("Magazine card", heading);
            GraphUi.Anchor(card, .73f, 0, 1, 1, 2, 0, -4, 0);
            var tile = GraphUi.Rect("Magazine artwork", card);
            GraphUi.Anchor(tile, 0, 0, 1, 1, 0, 0, 0, -24);
            var artwork = CommonSlotArt();
            CopySprite(tile, artwork.Background, artwork.Background == null ? (Color)GearBackground : Color.white, true);
            var input = tile.gameObject.AddComponent<ProtectionCardInput>();
            input.OwnsInput = () => Active && modal == null && tile.gameObject.activeInHierarchy;
            input.Select = () => ChooseMagazine(card);
            SlotHeader(card, "Magazine", T("Editor.Magazine"), artwork, input, false, 24);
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

            RectTransform caliberAnchor = null;
            var caliber = ui.Button(heading, CaliberCaption(ActiveCaliber), () => OpenCalibers(caliberAnchor), 16);
            caliber.gameObject.name = "Simulator caliber";
            caliber.interactable = reference != null;
            caliberAnchor = SelectorControl(caliber);
            GraphUi.Anchor(caliberAnchor, 0, .54f, .71f, 1, 4, 0, -2, -4);
            var count = RowLabel(heading, 0, .71f, MagazineCount(), 15, GraphUi.Ink);
            GraphUi.Anchor(count.rectTransform, 0, .05f, .71f, .52f, 5, 0, -2, 0);

            DrawMagazineControls(flow);
            bool legacy = LegacyLoad(Draft);
            if (legacy) flow.Text(T("Editor.LegacyMagazine"), 35, 14, GraphUi.Muted);
            DrawLoadingCells(flow);
            if (reference == null) flow.Text(T("Editor.MagazineReferenceMissing"), 36, 14, GraphUi.Muted);
            else if (catalogIssue != null) flow.Text(catalogIssue.Text(text), 36, 14, GraphUi.Negative);
            else if (EligibleMagazines(ActiveCaliber).Length == 0)
                flow.Text(T("Editor.NoEligibleMagazines"), 36, 14, GraphUi.Negative);
            else if (application.State.Graph.ExcludedMagazines.Contains(Draft.MagazineTemplate))
                flow.Text(T("Editor.MagazineExcluded"), 34, 14, GraphUi.Negative);
            var issue = patternIssue ?? magazineIssue;
            if (issue != null) flow.Text(issue.Text(text), 29, 14, GraphUi.Negative);
            else if (!legacy && !DisplayPattern.HasRepeatingAmmo)
                flow.Text(T("Editor.PatternEmptyLoop"), 29, 14, GraphUi.Muted);
        }

        void DrawMagazineControls(EditorFlow flow)
        {
            var controls = flow.Row(34, GraphUi.Background);
            RectTransform presetOwner = null;
            var presets = ui.Button(controls, T("Editor.GamePresets"), () => OpenGamePresets(presetOwner), 14);
            presets.gameObject.name = "Preset button";
            presetOwner = SelectorControl(presets);
            presets.interactable = CanEditMagazine();
            GraphUi.Anchor(presetOwner, 0, 0, .48f, 1, 2, 1, -3, -1);
            GraphUi.Anchor(presets.GetComponentInChildren<TMP_Text>().rectTransform, 0, 0, 1, 1, 48, 0, -3, 0);
            var icon = GraphUi.Rect("Preset icon and arrow", presetOwner);
            GraphUi.Anchor(icon, 0, 0, 0, 1, 2, 2, 47, -2);
            var state = controls.gameObject.AddComponent<SimulatorPresetButton>();
            state.Open = () => presetModal != null && selectorCard == presetOwner && modal == presetModal;
            state.Button = presets;
            state.OpenArt = PassiveEftVisuals.Place(magazineArt.PresetOpen, icon, "Native close preset icon");
            state.ClosedArt = PassiveEftVisuals.Place(magazineArt.PresetClosed, icon, "Native open preset icon");
            if (state.OpenArt != null) state.OpenArt.preserveAspect = true;
            if (state.ClosedArt != null) state.ClosedArt.preserveAspect = true;
            state.Refresh();
            RectTransform orderOwner = null;
            var order = Button(controls, .48f, 1, T("Editor.Order"), () => ShowFiringOrder(orderOwner));
            orderOwner = EditorFlow.Rect(order);
            order.interactable = Draft.FiringOrder.Count != 0;
        }

        string MagazineCount()
        {
            int capacity = Draft.ImportedMagazineCapacity ?? (native.Describe(Draft.MagazineTemplate)?.Supported == true
                ? native.Capacity(Draft.MagazineTemplate) : 0);
            return T("Editor.Loaded") + " " + Draft.FiringOrder.Count + (capacity > 0 ? " / " + capacity : "");
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal void OpenMagazinePopup()
        {
            Canvas.ForceUpdateCanvases();
            var scroll = content.content.rect.height - content.viewport.rect.height;
            if (scroll > 0) content.verticalNormalizedPosition = 1 - Mathf.Clamp01(gearHeight / scroll);
        }
#endif

        void DrawLoadingCells(EditorFlow flow)
        {
            var pattern = DisplayPattern;
            var magazine = Draft.MagazineTemplate;
            var compatible = magazine == null || !pattern.HasRepeatingAmmo ? null : native.CompatibleCartridges(magazine);
            bool validLoop = compatible != null && pattern.Cells.Skip(pattern.BottomCount).Take(pattern.LoopLength)
                .Any(cell => cell != null && compatible.Contains(cell.Template) && EffectiveCaliber(cell.Template) == ActiveCaliber);
            for (int index = NativeMagazinePattern.CellCount - 1; index >= 0; index--)
            {
                if (index == pattern.TopStart - 1 && pattern.TopCount > 0 || index == pattern.BottomCount - 1 && pattern.BottomCount > 0)
                    flow.Row(2, new Color32(76, 80, 72, 255)).gameObject.name = "Native composition boundary";
                DrawLoadingCell(flow, pattern, index, validLoop);
            }
        }

        void DrawLoadingCell(EditorFlow flow, NativeMagazinePattern pattern, int index, bool validLoop)
        {
            var group = pattern.Cells[index];
            int section = pattern.Section(index);
            bool invalid = section == 1 && !validLoop;
            var row = flow.Row(43, invalid ? new Color32(56, 32, 29, 255) : GearBackground);
            row.gameObject.name = "Magazine cell " + index;
            if (invalid) PassiveEftVisuals.Place(magazineArt.InvalidLoop, row, "Invalid repeating background");
            if (group != null)
            {
                var silhouette = GraphUi.Rect("Native cartridge silhouette", row);
                GraphUi.Anchor(silhouette, .10f, 0, 1, 1, 0, 1, -4, -1);
                PassiveEftVisuals.Place(magazineArt.Row, silhouette, "Native selected cartridge");
            }
            var icon = GraphUi.Rect("Native composition icon", row);
            GraphUi.Anchor(icon, 0, .2f, .085f, .8f, 4, 0, -2, 0);
            CopySprite(icon, magazineArt.Pattern[section], group == null ? new Color(1, 1, 1, .40f) : Color.white, true).preserveAspect = true;
            icon.gameObject.AddComponent<GraphHover>().Changed = over =>
            {
                if (over) ShowTip(T(PatternNames[section]));
                else ClearTip();
            };
            RectTransform cell = null;
            var pick = ui.Button(row, "", () => ChooseCartridge(cell, id => SetPatternCell(index, id), group?.Template), 15, false);
            pick.gameObject.name = "Native selector cell";
            cell = SelectorControl(pick);
            GraphUi.Anchor(cell, .09f, 0, .61f, 1, 1, 3, 0, -3);
            pick.image.color = Color.clear;
            pick.interactable = CanEditMagazine();
            var face = GraphUi.Rect("Native cartridge selector artwork", cell);
            GraphUi.Anchor(face, 0, 0, 0, 1, 0, 0, 41, 0);
            PassiveEftVisuals.Place(magazineArt.Selector, face, "Native selector artwork");
            if (group != null)
            {
                var thumbnail = GraphUi.Rect("Cartridge image", face);
                GraphUi.Anchor(thumbnail, 0, 0, 1, 1, 5, 3, -8, -3);
                DrawCatalogImage(thumbnail, group.Template);
                var label = RowLabel(cell, 0, 1, native.Describe(group.Template)?.ShortName ?? group.Template, 14, GraphUi.Ink);
                GraphUi.Anchor(label.rectTransform, 0, 0, 1, 1, 44, 0, -3, 0);
                label.overflowMode = TextOverflowModes.Ellipsis;
                var minus = Button(row, .61f, .68f, "−", () => SetPatternCount(index, group.Count - 1));
                PutControlIcon(minus, magazineArt.Decrement, "Native count decrement");
                minus.interactable = group.Count > 1;
                Number(row, .68f, .78f, group.Count, value => SetPatternCount(index, value), "Editor.CountInvalid");
                var plus = Button(row, .78f, .85f, "+", () => SetPatternCount(index, group.Count + 1));
                PutControlIcon(plus, magazineArt.Increment, "Native count increment");
                plus.interactable = group.Count < ushort.MaxValue;
            }
            var up = Button(row, .85f, .925f, "↑", () => MovePatternCell(index, true), T("Editor.Up"));
            var down = Button(row, .925f, 1, "↓", () => MovePatternCell(index, false), T("Editor.Down"));
            up.gameObject.name = "Native move up";
            down.gameObject.name = "Native move down";
            bool editable = CanEditMagazine() && !LegacyLoad(Draft);
            up.interactable = editable && NativeMagazinePresetImport.CanMove(pattern, index, true);
            down.interactable = editable && NativeMagazinePresetImport.CanMove(pattern, index, false);
            PutControlIcon(up, magazineArt.MoveUp, "Native up artwork", true);
            PutControlIcon(down, magazineArt.MoveDown, "Native down artwork", true);
        }

        static void PutControlIcon(Button button, Image source, string name, bool readableArrow = false)
        {
            var label = button.GetComponentInChildren<TMP_Text>();
            if (readableArrow) label.color = button.interactable ? GraphUi.Ink : GraphUi.Muted;
            if (source == null) return;
            label.gameObject.SetActive(readableArrow);
            var icon = PassiveEftVisuals.Place(source, EditorFlow.Rect(button), name);
            if (readableArrow) icon.color *= new Color(1f, 1f, 1f, .22f);
            icon.preserveAspect = true;
            icon.rectTransform.localRotation = source.rectTransform.localRotation;
            icon.rectTransform.localScale = source.rectTransform.localScale;
            GraphUi.Anchor(icon.rectTransform, 0, .20f, 1, .80f, 2, 0, -2, 0);
        }

        bool CanEditMagazine() => reference != null && ActiveCaliber != null && EligibleMagazines(ActiveCaliber).Length != 0;

        void SetPatternCell(int index, string template)
        {
            if (template == null && DisplayPattern.Cells[index] == null) return;
            ApplyNativePattern(MagazineForEdit(), DisplayPattern.WithCell(index, template == null ? null : new CartridgeGroup(template, 1)));
        }

        void SetPatternCount(int index, double count)
        {
            var cell = DisplayPattern.Cells[index];
            if (cell == null || count == cell.Count) return;
            if (!(count >= 1 && count <= ushort.MaxValue) || Math.Floor(count) != count)
            { MagazineError(new EditorIssue("Editor.CountInvalid")); return; }
            ApplyNativePattern(Draft.MagazineTemplate, DisplayPattern.WithCell(index, new CartridgeGroup(cell.Template, (int)count)));
        }

        void MovePatternCell(int index, bool up)
        {
            var before = DisplayPattern;
            var next = NativeMagazinePresetImport.Move(before, index, up);
            if (!ReferenceEquals(next, before)) ApplyNativePattern(Draft.MagazineTemplate, next);
        }

        string MagazineForEdit() => EligibleMagazines(ActiveCaliber).FirstOrDefault(item => item.Id == Draft.MagazineTemplate)?.Id ??
            EligibleMagazines(ActiveCaliber).FirstOrDefault()?.Id;

        string[] Plan(string template, string caliber, NativeMagazinePattern pattern, out EditorIssue issue)
        {
            try
            {
                var result = NativeMagazinePresetImport.Expand(native, template, caliber, pattern);
                issue = null;
                return result.FiringOrder.ToArray();
            }
            catch (Exception error) when (!(error is OutOfMemoryException))
            {
                issue = NativeEditorData.Issue(error);
                return Array.Empty<string>();
            }
        }

        void ApplyNativePattern(string template, NativeMagazinePattern pattern)
        {
            var order = Plan(template, ActiveCaliber, pattern, out patternIssue);
            Commit(EditorDraft.WithNativePattern(Draft, template, pattern, order));
            reconciledMagazine = Draft;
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
            if (ToggleSelector(anchor) || modal != null) return;
            if (!CanEditMagazine()) { MagazineError(new EditorIssue("Editor.MustSelectMagazine")); return; }
            var source = application.ReadGameMagazinePresets();
            OpenMagazineChoices(T("Editor.GamePresets"), anchor, source.Where(preset => preset.Caliber == ActiveCaliber)
                .Select(preset => new EditorChoice(preset.Name, preset.Id, () => PreviewPreset(preset))).ToArray(), preset: true);
        }

        void PreviewPreset(NativeMagazinePresetImport preset)
        {
            try
            {
                var before = Draft;
                var caliber = ActiveCaliber;
                var magazine = MagazineForEdit();
                var pattern = preset.Pattern();
                var order = Plan(magazine, caliber, pattern, out var issue);
                var detail = issue == null
                    ? string.Format(textCulture(), T("Editor.ImportPresetConfirm"), preset.Name, order.Length)
                    : string.Format(textCulture(), T("Editor.ImportInvalidPreset"), preset.Name) + "\n" + issue.Text(text);
                Confirm(T("Editor.GamePresets"), detail, () =>
                {
                    if (ReferenceEquals(Draft, before) && caliber == ActiveCaliber && magazine == MagazineForEdit())
                        ApplyNativePattern(magazine, pattern);
                    else MagazineError(new EditorIssue("Editor.ConflictChanged"));
                });
            }
            catch (Exception error) { MagazineError(NativeEditorData.Issue(error)); }
        }

        void ChooseMagazine(RectTransform card)
        {
            if (ToggleSelector(card) || modal != null) return;
            if (reference == null) { MagazineError(new EditorIssue("Editor.MagazineReferenceMissing")); return; }
            var choices = EligibleMagazines(ActiveCaliber);
            if (choices.Length == 0) { MagazineError(new EditorIssue("Editor.NoEligibleMagazines")); return; }
            OpenMagazineChoices(T("Editor.MagazineCatalog"), card, choices.Select(item => new EditorChoice(
                item.ShortName, item.Name + " " + item.Id, () => SetMagazine(item.Id), true, item.Id, item.Id == Draft.MagazineTemplate,
                detail: native.Capacity(item.Id).ToString(textCulture()))).ToArray(), artwork: true);
        }

        static string Prefix(long first, int count) => count == 1 ? first.ToString(CultureInfo.InvariantCulture) :
            first.ToString(CultureInfo.InvariantCulture) + "–" + (first + count - 1).ToString(CultureInfo.InvariantCulture);

        internal void SetMagazine(string template)
        {
            var draft = Draft;
            if (template == draft.MagazineTemplate || !EligibleMagazines(ActiveCaliber).Any(item => item.Id == template)) return;
            if (LegacyLoad(draft))
            {
                var compatible = native.CompatibleCartridges(template);
                int capacity = native.Capacity(template);
                if (draft.FiringOrder.Count > capacity || !EditorDraft.ConfiguredCartridges(draft).All(compatible.Contains))
                { MagazineError(new EditorIssue("Editor.LegacyMagazineIncompatible")); return; }
                Commit(EditorDraft.WithMagazine(draft, draft.FiringOrder, template, draft.EditorPattern, capacity));
                return;
            }
            ApplyNativePattern(template, DisplayPattern);
        }

        void ChooseCartridge(RectTransform anchor, Action<string> choose, string current = null)
        {
            if (ToggleSelector(anchor) || modal != null || !CanEditMagazine()) return;
            var options = new List<EditorChoice>
            {
                new EditorChoice(T("Editor.Empty"), "", () => choose(null), selected: current == null)
            };
            var definitions = AllowedRounds().GroupBy(entry => entry.TemplateId)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            foreach (var item in EligibleRounds(ActiveCaliber, MagazineForEdit()))
                options.Add(new EditorChoice(item.ShortName, item.Name + " " + item.Id, () => choose(item.Id),
                    true, item.Id, item.Id == current, ammo: definitions[item.Id]));
            OpenMagazineChoices(T("Editor.AmmoCatalog"), anchor, options.ToArray(), artwork: true);
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal void OpenCartridgePickerForProbe() => ChooseCartridge(magazinePanel, _ => { });
        internal void ProbePattern(string magazine, string caliber, NativeMagazinePattern pattern)
        {
            SelectCaliber(caliber);
            ApplyNativePattern(magazine, pattern);
        }
#endif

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
            if (ShowReferenceCharacter) DrawReferenceCharacter(flow);
            else
            {
                if (ReferenceTargetPreview.Enabled) flow.Text(T("Editor.ReferenceUnavailable"), 27, 15, GraphUi.Muted);
                if (Draft.TargetKind == TargetSelectionKind.Precise) flow.Text(T("Editor.ReferenceSavedPoint"), 34, 15, GraphUi.Muted);
                DrawLegacyProjection(flow);
            }
            var active = selectedZone();
            DrawTargetOptions(flow, active);
        }

        void DrawLegacyProjection(EditorFlow flow)
        {
            bool legacy = Draft.TargetKind == TargetSelectionKind.Legacy;
            flow.Text(T("Editor.Pose"), 27, 15, GraphUi.Muted);
            var direction = flow.Row(34, GraphUi.Background);
            var isSide = Draft.Approach == ImpactApproach.Left || Draft.Approach == ImpactApproach.Right;
            var approaches = new[] { ImpactApproach.Front, ImpactApproach.Rear, PreferredSide, ImpactApproach.Above };
            for (int i = 0; i < approaches.Length; i++)
            {
                var approach = approaches[i];
                var button = Button(direction, i / 4f, (i + 1) / 4f, T(i == 2 ? "Editor.Side" : "Editor." + approach),
                    () => SetTarget(Draft.HitZone, approach, Draft.PelletHitPercent));
                if (legacy && (i == 2 ? isSide : approach == Draft.Approach)) button.image.color = GraphUi.Selected;
            }
            if (isSide)
            {
                var side = flow.Row(29);
                Button(side, 0, .5f, T("Editor.Left"), () => SetTarget(Draft.HitZone, ImpactApproach.Left, Draft.PelletHitPercent))
                    .image.color = legacy && Draft.Approach == ImpactApproach.Left ? GraphUi.Selected : GraphUi.Field;
                Button(side, .5f, 1, T("Editor.Right"), () => SetTarget(Draft.HitZone, ImpactApproach.Right, Draft.PelletHitPercent))
                    .image.color = legacy && Draft.Approach == ImpactApproach.Right ? GraphUi.Selected : GraphUi.Field;
            }
            var view = flow.Row(35, GraphUi.Background);
            Button(view, 0, .33f, T("Editor.TorsoView"), () => SetHeadDetail(false))
                .image.color = HeadDetail ? GraphUi.Field : GraphUi.Selected;
            Button(view, .33f, .66f, T("Editor.HeadDetail"), () => SetHeadDetail(true))
                .image.color = HeadDetail ? GraphUi.Selected : GraphUi.Field;
            Button(view, .66f, 1, T("Editor.ZoneList"), () => OpenZonePicker(null));
            var active = legacy ? selectedZone() : null;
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
                    active?.Id, id => SetTarget(id, Draft.Approach, Draft.PelletHitPercent), describe);
            }
        }

        void DrawTargetOptions(EditorFlow flow, HitZoneDescriptor active)
        {
            var pellets = flow.Row(42, GraphUi.Background);
            bool selectable = native.HasMultipleProjectiles(Draft.FiringOrder);
            string hint = selectable ? T("Editor.PelletRule") : T("Editor.PelletsInactive");
            RowLabel(pellets, .011f, .37f, T("Editor.Pellets"), 18, selectable ? GraphUi.Ink : GraphUi.Muted);
            var field = Number(pellets, .375f, .52f, Draft.PelletHitPercent,
                SetPelletPercent, "Editor.PelletInvalid");
            field.interactable = selectable;
            field.gameObject.AddComponent<GraphHover>().Changed = over => { if (over) ShowTip(hint); else ClearTip(); };
            Button(pellets, .54f, .69f, "0%", () => SetPelletPercent(0), hint).interactable = selectable;
            Button(pellets, .70f, .84f, "50%", () => SetPelletPercent(50), hint).interactable = selectable;
            Button(pellets, .85f, 1, "100%", () => SetPelletPercent(100), hint).interactable = selectable;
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
            if (Draft.TargetKind == TargetSelectionKind.Legacy && zone == Draft.HitZone && approach == Draft.Approach &&
                percent == Draft.PelletHitPercent) return;
            Commit(EditorDraft.WithTarget(Draft, zone, approach, percent));
        }

        void SetPelletPercent(double percent)
        {
            if (!(percent >= 0 && percent <= 100))
            {
                Error(new EditorIssue("Editor.PelletInvalid"), 2);
                return;
            }
            if (percent != Draft.PelletHitPercent) Commit(EditorDraft.WithPelletPercent(Draft, percent));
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
