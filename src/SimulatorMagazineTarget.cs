using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed partial class SimulatorEditorView
    {
        static readonly string[] PatternNames = { "Editor.Start", "Editor.Middle", "Editor.End" };

        void DrawMagazine(EditorFlow flow)
        {
            var item = native.Describe(Draft.MagazineTemplate);
            flow.Text(T("Editor.Magazine"), 42, 23, GraphUi.Accent);
            var heading = flow.Row(65, GraphUi.Field);
            if (item != null) Icon(heading, item.Id, 48);
            RowLabel(heading, .10f, .97f, item?.Name ?? T("Editor.Loose"), 20, GraphUi.Ink);
            flow.Text(MagazineCount(), 38, 17);
            var actions = flow.Row(44, GraphUi.Background);
            Button(actions, 0, .54f, T("Editor.EditMagazine"), OpenMagazinePopup);
            Button(actions, .55f, 1, T("Graph.ExcludedMagazines"), openMagazineSettings);
            if (MagazineExcluded()) flow.Text(T("Editor.MagazineExcluded"), 48, 16, GraphUi.Negative);
            if (reference == null) flow.Text(T("Editor.MagazineReferenceMissing"), 50, 16, GraphUi.Muted);
        }

        string MagazineCount()
        {
            int capacity = native.Describe(Draft.MagazineTemplate)?.Supported == true ? native.Capacity(Draft.MagazineTemplate) : 0;
            string loaded = T("Editor.Loaded") + " " + Draft.FiringOrder.Count;
            if (capacity > 0) loaded += "  ·  " + T("Editor.Capacity") + " " + capacity +
                "  ·  " + T("Editor.Remaining") + " " + Math.Max(0, capacity - Draft.FiringOrder.Count);
            return loaded;
        }

        bool MagazineExcluded() => application.State.Graph.ExcludedMagazines.Contains(Draft.MagazineTemplate);

        internal void OpenMagazinePopup()
        {
            if (magazinePopup != null) return;
            magazineOffset = orderOffset = 0;
            magazinePopup = OpenNativeWindow(PassiveEftVisuals.WindowKind.Magazine, out magazineVisuals, out magazineArt);
            if (magazinePopup != null) RenderMagazinePopup();
        }

        void RenderMagazinePopup()
        {
            if (magazineList != null) magazineOffset = magazineList.Offset;
            if (orderList != null) orderOffset = orderList.Offset;
            PrepareWindow(magazinePopup, T("Editor.MagazinePreset"), magazineVisuals, magazineArt);
            var controls = GraphUi.Rect("Preset editor header", magazinePopup);
            EditorFlow.Place(controls, 0, 1, 49, 48);
            Button(controls, 0, .23f, T("Editor.GamePresets"), OpenGamePresets);
            Button(controls, .235f, .49f, T(Draft.EditorPattern == null ? "Editor.Pattern" : "Editor.Explicit"), ChangeMode);
            Button(controls, .495f, .76f, T("Graph.ExcludedMagazines"), openMagazineSettings);
            Button(controls, .765f, 1, T("Editor.Clear"), () =>
            {
                Commit(EditorDraft.WithMagazine(Draft, Array.Empty<string>(), Draft.MagazineTemplate));
                magazineOffset = orderOffset = 0;
            });
            var widths = GraphUi.Rect("Magazine editors", magazinePopup);
            GraphUi.Anchor(widths, 0, 0, 1, 1, 5, 96, -5, -103);
            var left = GraphUi.Rect("Preset composition", widths);
            GraphUi.Anchor(left, 0, 0, .62f, 1, 0, 0, -4, 0);
            var right = GraphUi.Rect("Firing sequence", widths);
            GraphUi.Anchor(right, .62f, 0, 1, 1, 3, 0, 0, 0);
            var groupsTitle = GraphUi.Rect("Loading pattern", left);
            EditorFlow.Place(groupsTitle, 0, 1, 0, 40);
            RowLabel(groupsTitle, 0, Draft.EditorPattern == null ? .60f : .45f,
                T(Draft.EditorPattern == null ? "Editor.Explicit" : "Editor.Pattern"), 18, GraphUi.Accent);
            if (Draft.EditorPattern is MagazinePattern pattern)
            {
                RowLabel(groupsTitle, .47f, .73f, T("Editor.Loaded"), 16, GraphUi.Ink);
                Number(groupsTitle, .74f, 1, pattern.Loaded, SetPatternCount, "Editor.CountInvalid");
            }
            else Button(groupsTitle, .59f, 1, T("Editor.AddRound"), () => ChooseCartridge(id => AddCartridge(id)));
            var leftScroll = GraphUi.Scroll(left, "Magazine composition scroll", false, true);
            GraphUi.Anchor(EditorFlow.Rect(leftScroll), 0, 0, 1, 1, 0, 0, 0, -44);
            magazineList = ContinuousRows.Attach(leftScroll, 55);
            magazineList.Set(MagazineRows(), false, magazineOffset);
            var caption = GraphUi.Rect("Exact firing order caption", right);
            EditorFlow.Place(caption, 0, 1, 0, 40);
            RowLabel(caption, 0, 1, T("Editor.Order"), 18, GraphUi.Accent);
            var rightScroll = GraphUi.Scroll(right, "Exact firing order scroll", false, true);
            GraphUi.Anchor(EditorFlow.Rect(rightScroll), 0, 0, 1, 1, 0, 0, 0, -44);
            orderList = ContinuousRows.Attach(rightScroll, 39);
            orderList.Set(FiringRows(), false, orderOffset);

            var footer = GraphUi.Rect("Native magazine preview and capacity", magazinePopup);
            GraphUi.Anchor(footer, 0, 0, 1, 0, 5, 3, -5, 89);
            GraphUi.Paint(footer, GraphUi.Field);
            var current = native.Describe(Draft.MagazineTemplate);
            if (current?.Supported == true) Icon(footer, current.Id, 52);
            RowLabel(footer, .072f, .66f, (current?.Name ?? (Draft.MagazineTemplate == null ? T("Editor.Loose") :
                T("Editor.Missing") + " " + Draft.MagazineTemplate)) + "\n" + MagazineCount() +
                (MagazineExcluded() ? " · " + T("Editor.MagazineExcluded") : "") +
                (magazineIssue == null ? "" : "\n" + magazineIssue.Text(text)), 16,
                MagazineExcluded() || magazineIssue != null ? GraphUi.Negative : GraphUi.Ink);
            Button(footer, .66f, .84f, T("Editor.Choose"), ChooseMagazine,
                reference == null ? T("Editor.MagazineReferenceMissing") : T("Editor.MagazineCatalog")).interactable = reference != null;
            Button(footer, .845f, 1, T("Editor.Loose"), () => SetMagazine(null));
        }

        IEnumerable<ContinuousRows.Entry> FiringRows()
        {
            long shot = 1;
            foreach (var group in EditorDraft.Groups(Draft.FiringOrder))
            {
                long first = shot;
                shot += group.Count;
                yield return new ContinuousRows.Entry("shot" + first, row =>
                {
                    RowLabel(row, 0, 1, Prefix(first, group.Count) + "   " +
                        (native.Describe(group.Template)?.Name ?? group.Template) +
                        (first == 1 ? "  ·  " + T("Editor.First") : ""), 16, first == 1 ? GraphUi.Accent : GraphUi.Ink);
                });
            }
            if (shot == 1)
                yield return new ContinuousRows.Entry("empty", row => RowLabel(row, 0, 1,
                    T(Draft.EditorPattern == null ? "Editor.EmptyMagazine" : "Editor.PatternInvalid"), 16, GraphUi.Muted));
        }

        IEnumerable<ContinuousRows.Entry> MagazineRows()
        {
            var pattern = Draft.EditorPattern;
            if (pattern == null)
            {
                int index = 0;
                foreach (var group in EditorDraft.Groups(Draft.FiringOrder))
                    yield return MagazineRow(group, index++, -1);
                yield break;
            }
            var parts = new[] { pattern.Start, pattern.Middle, pattern.End };
            for (int part = 0; part < parts.Length; part++)
            {
                int section = part;
                yield return new ContinuousRows.Entry("part" + section, row =>
                {
                    var iconRect = GraphUi.Rect("Native composition icon", row);
                    GraphUi.Anchor(iconRect, 0, .5f, 0, .5f, 6, -13, 32, 13);
                    var icon = GraphUi.Paint(iconRect, GraphUi.Accent);
                    icon.sprite = magazineArt.Pattern[section];
                    icon.enabled = icon.sprite != null;
                    icon.preserveAspect = true;
                    RowLabel(row, .085f, .57f, T(PatternNames[section]), 18, GraphUi.Accent);
                    Button(row, .57f, 1, T("Editor.AddRound"), () =>
                        ChooseCartridge(id => { patternPart = section; AddCartridge(id); }));
                });
                for (int i = 0; i < parts[section].Count; i++)
                    yield return MagazineRow(parts[section][i], i, section);
            }
        }

        ContinuousRows.Entry MagazineRow(CartridgeGroup group, int index, int part)
        {
            return new ContinuousRows.Entry(part + "/" + index, row =>
            {
                var background = GraphUi.Rect("Native cartridge silhouette", row);
                GraphUi.Anchor(background, .13f, 0, 1, 1, 0, 2, 0, -2);
                magazineVisuals.Place(magazineArt.Row, background, "Native selected cartridge artwork");
                var cell = GraphUi.Rect("Native selector cell", row);
                GraphUi.Anchor(cell, .14f, 0, .56f, 1, 0, 3, 0, -3);
                magazineVisuals.Place(magazineArt.Selector, cell, "Native selector artwork");
                var ammo = native.Describe(group.Template);
                var display = ammo?.ShortName ?? group.Template;
                if (ammo != null) Icon(cell, ammo.Id, 34);
                Button(row, .22f, .56f, display + " ▾", () => ChooseCartridge(id =>
                {
                    if (part >= 0) patternPart = part;
                    ChangeGroup(index, group.Count, id);
                }), ammo?.Name ?? display);
                Number(row, .59f, .72f, group.Count, value =>
                {
                    if (part >= 0) patternPart = part;
                    ChangeGroup(index, value);
                }, "Editor.CountInvalid");
                var up = Button(row, .015f, .12f, "↑", () => { if (part >= 0) patternPart = part; Reorder(index, -1); }, T("Editor.Up"));
                GraphUi.Anchor(EditorFlow.Rect(up), .015f, .5f, .12f, 1, 0, 1, 0, -1);
                var down = Button(row, .015f, .12f, "↓", () => { if (part >= 0) patternPart = part; Reorder(index, 1); }, T("Editor.Down"));
                GraphUi.Anchor(EditorFlow.Rect(down), .015f, 0, .12f, .5f, 0, 1, 0, -1);
                Button(row, .84f, 1, "×", () => { if (part >= 0) patternPart = part; ChangeGroup(index, 0); }, T("Editor.Remove"));
            });
        }

        void OpenGamePresets()
        {
            if (Draft.MagazineTemplate == null) { Error(new EditorIssue("Editor.MustSelectMagazine")); return; }
            var source = application.ReadGameMagazinePresets();
            OpenChoices(T("Editor.GamePresets"), source.Select(preset => new EditorChoice(preset.Name, preset.Id, () =>
            {
                try
                {
                    var imported = preset.Import(native, Draft.MagazineTemplate);
                    var before = Draft;
                    var replacement = EditorDraft.Import(before, imported);
                    var issue = native.MagazineIssue(replacement);
                    if (issue != null) { Error(issue); return; }
                    CloseModal();
                    Confirm(T("Editor.GamePresets"), string.Format(textCulture(), T("Editor.ImportPresetConfirm"), preset.Name,
                        imported.FiringOrder.Count), () =>
                    {
                        if (ReferenceEquals(Draft, before)) Commit(replacement);
                        else Error(new EditorIssue("Editor.ConflictChanged"));
                    });
                }
                catch (Exception error) { Error(NativeEditorData.Issue(error)); }
            })).ToArray());
        }

        void ChooseMagazine()
        {
            if (reference == null) { Error(new EditorIssue("Editor.MagazineReferenceMissing")); return; }
            var graph = application.State.Graph;
            var filter = (reference, graph.ExcludedCalibers, graph.ExcludedTemplates, graph.IncludedDefaultCalibers,
                graph.IncludedDefaultTemplates, graph.ExcludedMagazines);
            if (!magazineFilter.Equals(filter))
            {
                availableMagazines = native.AvailableMagazines(reference, graph);
                magazineFilter = filter;
            }
            OpenItems(T("Editor.MagazineCatalog"), availableMagazines, item => { CloseModal(); SetMagazine(item.Id); });
        }

        static string Prefix(long first, int count) => count == 1 ? first.ToString(CultureInfo.InvariantCulture) :
            first.ToString(CultureInfo.InvariantCulture) + "–" + (first + count - 1).ToString(CultureInfo.InvariantCulture);

        internal void SetMagazine(string template)
        {
            var draft = Draft;
            Commit(EditorDraft.WithMagazine(draft, draft.FiringOrder, template, draft.EditorPattern));
        }

        void ChangeMode()
        {
            var draft = Draft;
            if (draft.EditorPattern == null)
            {
                if (draft.FiringOrder.Count > EditorDraft.MaximumGeneratedRounds)
                {
                    Error(new EditorIssue("Editor.CapacityInvalid", EditorDraft.MaximumGeneratedRounds.ToString()));
                    return;
                }
                patternPart = 1;
                Commit(EditorDraft.ApplyPattern(draft, new MagazinePattern(null, EditorDraft.Groups(draft.FiringOrder),
                    null, draft.FiringOrder.Count)));
            }
            else
            {
                var explicitOrder = EditorDraft.WithMagazine(draft, draft.FiringOrder, draft.MagazineTemplate);
                if (draft.EditorPattern.Loaded > 0 && draft.FiringOrder.Count == 0)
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
            if (!(number >= 0 && number <= EditorDraft.MaximumGeneratedRounds) || number != Math.Floor(number))
            {
                Error(new EditorIssue("Editor.CountInvalid"));
                return;
            }
            var pattern = Draft.EditorPattern;
            if (pattern != null)
                Commit(EditorDraft.ApplyPattern(Draft, new MagazinePattern(pattern.Start, pattern.Middle, pattern.End, (int)number)));
        }

        internal void ApplyPattern(MagazinePattern pattern) => Commit(EditorDraft.ApplyPattern(Draft, pattern));

        void ChooseCartridge(Action<string> choose)
        {
            var selected = native.Cartridges(Draft.MagazineTemplate);
            OpenItems(T("Editor.AmmoCatalog"), selected, item => { CloseModal(); choose(item.Id); });
        }

#if AMMOGRAPH_DIAGNOSTICS
        internal void OpenCartridgePickerForProbe() => ChooseCartridge(_ => { });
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
                Error(new EditorIssue("Editor.CountInvalid"));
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
                Error(new EditorIssue("Editor.CapacityInvalid", EditorDraft.MaximumGeneratedRounds.ToString()));
                return;
            }
            if (draft.EditorPattern is MagazinePattern pattern)
                Commit(EditorDraft.ApplyPattern(draft, new MagazinePattern(patternPart == 0 ? groups : pattern.Start,
                    patternPart == 1 ? groups : pattern.Middle, patternPart == 2 ? groups : pattern.End, pattern.Loaded)));
            else Commit(EditorDraft.WithMagazine(draft, groups.SelectMany(group => Enumerable.Repeat(group.Template, group.Count)),
                draft.MagazineTemplate, capacity: draft.ImportedMagazineCapacity));
        }

        bool headDetail;

        HitZoneDescriptor selectedZone() => zones.FirstOrDefault(zone => zone.Id == Draft.HitZone);
        string RegionName(string part) => T("Editor." + part);
        static readonly Regex WordBoundary = new Regex("(?<=[a-z])(?=[A-Z])", RegexOptions.CultureInvariant);

        string ZoneName(HitZoneDescriptor zone)
        {
            string key = "Editor.Zone." + zone.Id;
            string translated = T(key);
            return (translated == key ? WordBoundary.Replace(zone.Id, " ") : translated) + "  [" + zone.Id + "]";
        }

        void DrawTarget(EditorFlow flow)
        {
            flow.Text(T("Editor.Target"), 42, 23, GraphUi.Accent);
            flow.Text(T("Editor.Pose") + " · " + NativeHitZoneCatalog.Pose, 37, 16, GraphUi.Muted);
            var direction = flow.Row(45, GraphUi.Background);
            var approaches = (ImpactApproach[])Enum.GetValues(typeof(ImpactApproach));
            for (int i = 0; i < approaches.Length; i++)
            {
                var approach = approaches[i];
                var button = Button(direction, (float)i / approaches.Length, (float)(i + 1) / approaches.Length,
                    T("Editor." + approach), () => SetTarget(Draft.HitZone, approach, Draft.PelletHitPercent));
                if (approach == Draft.Approach) button.GetComponent<UnityEngine.UI.Image>().color = GraphUi.Selected;
            }
            var view = flow.Row(44, GraphUi.Background);
            Button(view, 0, .28f, T("Editor.FullBody"), () => { headDetail = false; dirty = true; })
                .GetComponent<UnityEngine.UI.Image>().color = headDetail ? GraphUi.Field : GraphUi.Selected;
            Button(view, .285f, .56f, T("Editor.HeadDetail"), () => { headDetail = true; dirty = true; })
                .GetComponent<UnityEngine.UI.Image>().color = headDetail ? GraphUi.Selected : GraphUi.Field;
            Button(view, .565f, 1, T("Editor.ZoneList"), () => OpenZonePicker(null));
            var active = selectedZone();
            if (zones.Count != 0)
            {
                var body = flow.Row(headDetail ? 365 : 425, GraphUi.Background);
                var graphic = GraphUi.Rect("Native hit-zone projection", body);
                GraphUi.Anchor(graphic, 0, 0, .65f, 1, 4, 4, -4, -4);
                var information = RowLabel(body, .65f, .99f, "", 17, GraphUi.Ink);
                information.enableWordWrapping = true;
                Action<string> describe = id =>
                {
                    var pointing = id == null ? active : zones.FirstOrDefault(zone => zone.Id == id);
                    if (pointing == null) { information.text = T("Editor.ChooseZone"); return; }
                    string maximum = health.TryGetValue(pointing.BodyPart, out float value)
                        ? " · " + value.ToString("0.#", CultureInfo.InvariantCulture) + " HP" : "";
                    information.text = ZoneName(pointing) + "\n" + RegionName(pointing.BodyPart) + maximum;
                };
                describe(null);
                graphic.gameObject.AddComponent<HitZoneProjection>().Bind(native.Adapter().GetCatalog(), Draft.Approach, headDetail,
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
            flow.Text(hint, 43, 16, GraphUi.Muted);
            if (active == null) return;

            flow.Text(T("Editor.Candidate"), 34, 18);
            flow.Text(active.PlateCollidersForBodyPart.Count == 0 ? "—" : string.Join(", ", active.PlateCollidersForBodyPart), 75, 15, GraphUi.Muted);
            var row = flow.Row(43);
            var check = Button(row, 0, .61f, T("Editor.Coverage"), CheckCoverage, equipmentIssue?.Text(text));
            check.interactable = equipmentIssue == null && application.NativeAvailabilityIssue == null;
            flow.Text(T("Editor.CoverageLimit"), 43, 16, GraphUi.Muted);
            if (coverageIssue != null) flow.Text(coverageIssue.Text(text), 76, 17, GraphUi.Negative);
            if (coverage == null) return;
            flow.Text(T("Editor.CoverageRay"), 39, 19, GraphUi.Accent);
            foreach (var contact in coverage.Contacts)
                flow.Text((contact.Plate ?? contact.Collider) + "  ·  " +
                    (contact.MatchingSlots.Length == 0 ? T("Editor.Uncovered") : string.Join(", ", contact.MatchingSlots)), 47, 16);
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
                Error(new EditorIssue("Editor.PelletInvalid"));
                return;
            }
            Commit(EditorDraft.WithTarget(Draft, zone, approach, percent));
        }

        internal void CheckCoverage()
        {
            coverage = null;
            coverageIssue = null;
            var watch = Stopwatch.StartNew();
            try { coverage = NativeProtectionPreview.Inspect(native.Adapter(), Draft); }
            catch (Exception error) { coverageIssue = new EditorIssue("Editor.Unresolved", error.Message); }
            log?.Invoke(FormattableString.Invariant($"Phase 4 coverage in {watch.Elapsed.TotalMilliseconds:F1} ms, contacts {coverage?.Contacts.Count ?? 0}"));
            dirty = true;
        }

        internal EditorIssue CoverageIssue => coverageIssue;
    }
}
