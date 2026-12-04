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
        const int OrdersPerPage = 20;
        static readonly string[] PatternNames = { "Editor.Start", "Editor.Middle", "Editor.End" };

        void DrawMagazine(EditorFlow flow)
        {
            var draft = Draft;
            string template = draft.MagazineTemplate;
            var model = native.Describe(template);
            int capacity = model == null ? 0 : native.Capacity(template);
            flow.Text(T("Editor.Magazine"), 40, 23, GraphUi.Accent);
            var head = flow.Row(64, GraphUi.Background);
            if (model != null) Icon(head, template, 48);
            RowLabel(head, model == null ? .012f : .07f, .56f, model?.Name ??
                (template == null ? T("Editor.Loose") : T("Editor.Missing") + " · " + template), 19, GraphUi.Ink);
            Button(head, .57f, .80f, T("Editor.Choose"), () =>
                OpenItems(T("Editor.MagazineCatalog"), native.Magazines(), item => { CloseModal(); SetMagazine(item.Id); }));
            Button(head, .81f, 1, T("Editor.Loose"), () => SetMagazine(null));
            string count = T("Editor.Loaded") + " " + draft.FiringOrder.Count;
            if (capacity > 0) count += "  ·  " + T("Editor.Capacity") + " " + capacity +
                "  ·  " + T("Editor.Remaining") + " " + Math.Max(0, capacity - draft.FiringOrder.Count);
            if (draft.ImportedMagazineCapacity.HasValue) count += "  ·  " + T("Editor.ImportedCapacity") + " " + draft.ImportedMagazineCapacity;
            flow.Text(count, 36, 18);
            if (capacity > 0)
            {
                var calibers = native.Cartridges(template).Select(item => item.Caliber)
                    .Where(caliber => !string.IsNullOrWhiteSpace(caliber)).Distinct(StringComparer.Ordinal)
                    .Select(caliber => NativeEditorData.Localize(caliber, caliber));
                flow.Text(T("Editor.Compatible") + "  " + string.Join(", ", calibers), 28, 16, GraphUi.Muted);
            }
            var actions = flow.Row(44, GraphUi.Background);
            Button(actions, 0, .34f, T("Editor.AddRound"), () => ChooseCartridge(id => AddCartridge(id)));
            Button(actions, .35f, .68f, T(draft.EditorPattern == null ? "Editor.Pattern" : "Editor.Explicit"), ChangeMode);
            Button(actions, .69f, 1, T("Editor.Clear"), () =>
            {
                orderPage = previewPage = 0;
                Commit(EditorDraft.WithMagazine(Draft, Array.Empty<string>(), Draft.MagazineTemplate));
            });

            if (draft.EditorPattern != null)
            {
                var mode = flow.Row(43, GraphUi.Background);
                for (int i = 0; i < PatternNames.Length; i++)
                {
                    int part = i;
                    var button = Button(mode, i * .218f, (i + 1) * .218f, T(PatternNames[i]), () =>
                    {
                        patternPart = part;
                        orderPage = 0;
                        dirty = true;
                    });
                    if (i == patternPart) button.GetComponent<UnityEngine.UI.Image>().color = GraphUi.Selected;
                }
                RowLabel(mode, .67f, .86f, T("Editor.Loaded"), 16, GraphUi.Ink);
                Number(mode, .865f, 1, draft.EditorPattern.Loaded, value => SetPatternCount(value), "Editor.CountInvalid");
            }

            var groups = EditableGroups();
            int maxPage = Math.Max(0, (groups.Count - 1) / OrdersPerPage);
            orderPage = Mathf.Clamp(orderPage, 0, maxPage);
            if (groups.Count == 0) flow.Text(T("Editor.EmptyMagazine"), 34, 16, GraphUi.Muted);
            if (groups.Count > OrdersPerPage)
            {
                var page = flow.Row(36);
                Button(page, 0, .15f, "‹", () => { orderPage = Math.Max(0, orderPage - 1); dirty = true; });
                RowLabel(page, .16f, .81f, (orderPage + 1) + " / " + (maxPage + 1), 16, GraphUi.Muted);
                Button(page, .84f, 1, "›", () => { orderPage = Math.Min(maxPage, orderPage + 1); dirty = true; });
            }
            long start = 1 + groups.Take(orderPage * OrdersPerPage).Sum(group => (long)group.Count);
            for (int i = orderPage * OrdersPerPage; i < groups.Count && i < (orderPage + 1) * OrdersPerPage; i++)
            {
                int index = i;
                var group = groups[i];
                var row = flow.Row(41, GraphUi.Background);
                var ammo = native.Describe(group.Template);
                var display = ammo?.Name ?? T("Editor.Missing") + " · " + group.Template;
                string prefix = draft.EditorPattern == null ? Prefix(start, group.Count) : (i + 1).ToString(CultureInfo.InvariantCulture);
                RowLabel(row, .012f, .45f, prefix + "  " + display, 16, ammo == null ? GraphUi.Negative : GraphUi.Ink);
                Number(row, .455f, .54f, group.Count, value => ChangeGroup(index, value), "Editor.CountInvalid");
                Button(row, .55f, .64f, "↑", () => Reorder(index, -1), T("Editor.Up")).interactable = index > 0;
                Button(row, .645f, .735f, "↓", () => Reorder(index, 1), T("Editor.Down")).interactable = index + 1 < groups.Count;
                Button(row, .74f, .87f, T("Editor.Replace"), () => ChooseCartridge(id => ChangeGroup(index, group.Count, id)), display);
                Button(row, .875f, 1, T("Editor.Remove"), () => ChangeGroup(index, 0));
                start += group.Count;
            }

            flow.Text(T("Editor.Order"), 43, 21, GraphUi.Accent);
            var order = EditorDraft.Groups(draft.FiringOrder);
            if (order.Count == 0) flow.Text(T(draft.EditorPattern == null ? "Editor.EmptyMagazine" : "Editor.PatternInvalid"), 45, 17);
            else
            {
                int lastPage = (order.Count - 1) / OrdersPerPage;
                previewPage = Mathf.Clamp(previewPage, 0, lastPage);
                int pageStart = previewPage * OrdersPerPage;
                if (lastPage > 0)
                {
                    var page = flow.Row(36);
                    Button(page, 0, .15f, "‹", () => { previewPage = Math.Max(0, previewPage - 1); dirty = true; });
                    RowLabel(page, .16f, .81f, (previewPage + 1) + " / " + (lastPage + 1), 16, GraphUi.Muted);
                    Button(page, .84f, 1, "›", () => { previewPage = Math.Min(lastPage, previewPage + 1); dirty = true; });
                }
                long first = 1 + order.Take(pageStart).Sum(group => (long)group.Count);
                foreach (var group in order.Skip(pageStart).Take(OrdersPerPage))
                {
                    string name = native.Describe(group.Template)?.Name ?? group.Template;
                    flow.Text(Prefix(first, group.Count) + "  " + name + (first == 1 ? "  ·  " + T("Editor.First") : ""), 30, 16,
                        first == 1 ? GraphUi.Accent : GraphUi.Ink);
                    first += group.Count;
                }
            }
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
            else Commit(EditorDraft.WithMagazine(draft, draft.FiringOrder, draft.MagazineTemplate));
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
            flow.Text(T("Editor.PoseHealth"), 34, 18);
            var allRegions = zones.Select(zone => zone.BodyPart).Distinct().ToArray();
            if (region == null || !allRegions.Contains(region)) region = allRegions.FirstOrDefault();
            var group = flow.Row(48, GraphUi.Background);
            for (int i = 0; i < allRegions.Length; i++)
            {
                string key = allRegions[i];
                int count = allRegions.Length;
                string maximum = health.TryGetValue(key, out float value) ? value.ToString("0.#", CultureInfo.InvariantCulture) : "—";
                var button = Button(group, (float)i / count, (float)(i + 1) / count, RegionName(key) + " " + maximum, () =>
                {
                    region = key;
                    Commit(EditorDraft.WithTarget(Draft, null, Draft.Approach, Draft.PelletHitPercent));
                });
                if (region == key) button.GetComponent<UnityEngine.UI.Image>().color = GraphUi.Selected;
            }
            var control = flow.Row(44, GraphUi.Background);
            var active = selectedZone();
            RowLabel(control, .01f, .34f, T("Editor.Zone"), 18, GraphUi.Ink);
            Button(control, .34f, 1, active == null ? T("Editor.ChooseZone") : ZoneName(active), () => OpenZonePicker(region));
            var direction = flow.Row(45, GraphUi.Background);
            RowLabel(direction, .011f, .27f, T("Editor.Approach"), 18, GraphUi.Ink);
            var approaches = (ImpactApproach[])Enum.GetValues(typeof(ImpactApproach));
            for (int i = 0; i < approaches.Length; i++)
            {
                var approach = approaches[i];
                var button = Button(direction, .27f + i * .146f, .27f + (i + 1) * .146f, T("Editor." + approach),
                    () => SetTarget(Draft.HitZone, approach, Draft.PelletHitPercent));
                if (approach == Draft.Approach) button.GetComponent<UnityEngine.UI.Image>().color = GraphUi.Selected;
            }
            var pellets = flow.Row(42, GraphUi.Background);
            RowLabel(pellets, .011f, .37f, T("Editor.Pellets"), 18, GraphUi.Ink);
            Number(pellets, .375f, .52f, Draft.PelletHitPercent,
                value => SetTarget(Draft.HitZone, Draft.Approach, value), "Editor.PelletInvalid");
            Button(pellets, .54f, .69f, "0%", () => SetTarget(Draft.HitZone, Draft.Approach, 0));
            Button(pellets, .70f, .84f, "50%", () => SetTarget(Draft.HitZone, Draft.Approach, 50));
            Button(pellets, .85f, 1, "100%", () => SetTarget(Draft.HitZone, Draft.Approach, 100));
            flow.Text(T("Editor.PelletRule"), 43, 16, GraphUi.Muted);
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
            OpenChoices(T("Editor.Zone"), zones.Where(zone => zone.BodyPart == healthPart).Select(zone => new EditorChoice(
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
