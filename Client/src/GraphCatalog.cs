using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AmmoGraph.Client
{
    internal sealed class GraphCaliber
    {
        internal string Id { get; }
        internal string Name { get; }
        internal ReferenceAmmo[] Ammunition { get; }
        internal int ColorIndex { get; }

        internal GraphCaliber(string id, ReferenceAmmo[] ammunition, int colorIndex)
        {
            Id = id;
            Ammunition = ammunition;
            Name = ammunition[0].Caliber;
            ColorIndex = colorIndex;
        }
    }

    internal sealed class GraphCatalog
    {
        internal static readonly string[] DefaultDetails = { "Damage", "PenetrationPower", "ArmorDamage", "InitialSpeed", "ProjectileCount" };
        static readonly string[] DefaultCalibers = { "Caliber545x39", "Caliber556x45NATO" };
        readonly Dictionary<string, ReferenceMetric> metrics;
        readonly Dictionary<string, GraphCaliber> byCaliber;
        internal ReferenceCatalog Reference { get; }
        internal GraphCaliber[] Calibers { get; }
        internal CultureInfo Culture { get; }
        internal IEnumerable<ReferenceMetric> Axes => Reference.Data.Metrics.Where(metric => metric.GraphAxis);
        internal IEnumerable<string> Columns => new[] { "Name", "Caliber" }.Concat(Reference.Data.Metrics.Select(metric => metric.Id));

        internal GraphCatalog(ReferenceCatalog reference)
        {
            Reference = reference;
            metrics = reference.Data.Metrics.ToDictionary(metric => metric.Id);
            var calibers = reference.Data.Ammunition.GroupBy(ammo => ammo.CaliberId).OrderBy(group => group.Key, StringComparer.Ordinal);
            Calibers = calibers.Select((group, index) => new GraphCaliber(group.Key, group.ToArray(), index)).ToArray();
            byCaliber = Calibers.ToDictionary(caliber => caliber.Id);
            try { Culture = CultureInfo.GetCultureInfo(reference.Data.Language); }
            catch (CultureNotFoundException) { Culture = CultureInfo.GetCultureInfo("en"); }
        }

        internal ReferenceMetric Metric(string key) => key != null && metrics.TryGetValue(key, out var metric) ? metric : null;
        internal GraphCaliber Caliber(string id) => byCaliber[id];
        internal static string RawCaliber(string id) => id.Split(':')[0];
        internal static string NameKey(string id)
        {
            var key = RawCaliber(id);
            return (key.StartsWith("Caliber", StringComparison.OrdinalIgnoreCase) ? key.Substring(7) : key).Replace('×', 'x');
        }

        internal string CaliberName(GraphCaliber caliber, GraphPreferences preferences, ClientText text)
        {
            return preferences.PersonalCaliberNames.TryGetValue(NameKey(caliber.Id), out var custom)
                ? custom + (caliber.Ammunition[0].Variant == "pellet" ? " · " + text["Pellet"] :
                    caliber.Ammunition[0].Variant == "load" ? " · " + text["Load"] : "")
                : caliber.Name;
        }

        internal string CaliberName(ReferenceAmmo ammo, GraphPreferences preferences, ClientText text) =>
            CaliberName(Caliber(ammo.CaliberId), preferences, text);

        internal IEnumerable<string> TooltipKeys(GraphPreferences preferences)
        {
            var attributes = preferences.TooltipAttributes;
            if (attributes.Length == 0)
            {
                var choices = AxisChoices(preferences);
                attributes = new[] { FirstAxis(preferences.XAxis, choices), FirstAxis(preferences.YAxis, choices) };
            }
            return attributes.Where(key => key != null && Metric(key) != null).Distinct();
        }

        internal static string AmmoPickerStat(GraphCatalog catalog, ReferenceAmmo ammo, string metric, string abbreviation,
            GraphPreferences preferences, ClientText text) =>
            text[abbreviation] + " " + (ammo == null || catalog == null ? "—" : catalog.Display(ammo, metric, preferences, text));

        internal string DeltaText(GraphDelta delta)
        {
            if (delta == null) return "";
            string arrow = delta.Arrow > 0 ? "↑" : delta.Arrow < 0 ? "↓" : "=";
            string value = delta.Delta.HasValue ? (delta.Delta.Value > 0 ? "+" : "") + GraphNumbers.Format(delta.Delta.Value, Culture) : "";
            return "  " + arrow + value;
        }

        internal string MetricLabel(string key, ClientText text)
        {
            var metric = Metric(key);
            if (metric == null)
                return key == null ? "—" : text[key];
            return string.IsNullOrEmpty(metric.Unit) || metric.Representation == "referenceStk" ? metric.Label : metric.Label + " (" + metric.Unit + ")";
        }

        internal static ReferenceStk Stk(ReferenceAmmo ammo, string metric) =>
            ammo != null && metric != null && ammo.ReferenceShotsToKill.TryGetValue(metric, out var result) ? result : null;

        internal static double? Value(ReferenceAmmo ammo, string metric)
        {
            if (ammo == null || metric == null)
                return null;
            var stk = Stk(ammo, metric);
            return stk != null ? stk.State == "success" ? stk.Shots : null
                : ammo.Values.TryGetValue(metric, out var value) ? value : null;
        }

        internal string Display(ReferenceAmmo ammo, string key, GraphPreferences preferences, ClientText text, bool unit = false)
        {
            if (key == "Name") return ammo.Name;
            if (key == "Caliber") return CaliberName(ammo, preferences, text);
            var stk = Stk(ammo, key);
            if (stk != null)
            {
                switch (stk.State)
                {
                    case "success": return stk.Shots.Value.ToString("0", Culture);
                    case "capped": return "100+";
                    case "failed": return text["Graph.FailedStk"];
                    default: return "—";
                }
            }
            var value = Value(ammo, key);
            var suffix = unit ? Metric(key)?.Unit : null;
            return value.HasValue ? GraphNumbers.Format(value.Value, Culture) + (string.IsNullOrEmpty(suffix) ? "" : " " + suffix) : "—";
        }

        internal GraphDelta Compare(ReferenceAmmo baseline, ReferenceAmmo candidate, string key)
        {
            if (baseline == null || candidate == null)
                return null;
            var before = Value(baseline, key);
            var after = Value(candidate, key);
            var left = Stk(baseline, key);
            var right = Stk(candidate, key);
            if (left != null || right != null)
            {
                if (!Comparable(left) || !Comparable(right))
                    return null;
                int order = GraphNumbers.CompareStk(right.State, right.Shots, left.State, left.Shots);
                return new GraphDelta(after - before, Math.Sign(order), -Math.Sign(order));
            }
            if (!before.HasValue || !after.HasValue)
                return null;
            double delta = after.Value - before.Value;
            int sign = Math.Sign(delta);
            return new GraphDelta(delta, sign, sign * (Metric(key)?.BetterDirection ?? 0));
        }

        static bool Comparable(ReferenceStk value) => value != null && (value.State == "success" || value.State == "capped");

        internal string[] AxisChoices(GraphPreferences preferences)
        {
            var choices = Axes.Select(metric => metric.Id).ToArray();
            var allowed = preferences.AxisAttributes.Intersect(choices).ToArray();
            return allowed.Length == 0 ? choices : allowed;
        }

        internal string FirstAxis(string fallback, IEnumerable<string> enabled)
        {
            var options = Axes.Where(metric => enabled == null || enabled.Contains(metric.Id)).Select(metric => metric.Id).ToArray();
            return options.Contains(fallback) ? fallback : options.FirstOrDefault();
        }

        internal void Initialize(GraphPreferences preferences)
        {
            if (preferences.Calibers.Length > 0)
                preferences.CaliberSelectionInitialized = true;
            if (preferences.CaliberSelectionInitialized)
                return;
            preferences.Calibers = DefaultCalibers.Where(byCaliber.ContainsKey).ToArray();
            if (preferences.Calibers.Length == 0)
                preferences.Calibers = Selector(preferences).AvailableCalibers().Take(2).Select(caliber => caliber.Id).ToArray();
            preferences.CaliberSelectionInitialized = true;
        }

        internal GraphSelection Selector(GraphPreferences preferences) => new GraphSelection(this, preferences);
    }

    internal sealed class GraphDelta
    {
        internal readonly double? Delta;
        internal readonly int Arrow, Quality;

        internal GraphDelta(double? delta, int arrow, int quality)
        {
            Delta = delta;
            Arrow = arrow;
            Quality = quality;
        }
    }

    internal sealed class GraphSelection
    {
        readonly GraphCatalog catalog;
        readonly GraphPreferences preferences;
        readonly HashSet<string> selected, excludedCalibers, excludedAmmo, includedCalibers, includedAmmo;

        internal GraphSelection(GraphCatalog catalog, GraphPreferences preferences)
        {
            this.catalog = catalog;
            this.preferences = preferences;
            selected = new HashSet<string>(preferences.Calibers, StringComparer.Ordinal);
            excludedCalibers = new HashSet<string>(preferences.ExcludedCalibers, StringComparer.Ordinal);
            excludedAmmo = new HashSet<string>(preferences.ExcludedTemplates, StringComparer.Ordinal);
            includedCalibers = new HashSet<string>(preferences.IncludedDefaultCalibers, StringComparer.Ordinal);
            includedAmmo = new HashSet<string>(preferences.IncludedDefaultTemplates, StringComparer.Ordinal);
        }

        internal bool CaliberExcluded(ReferenceAmmo ammo) => excludedCalibers.Contains(ammo.CaliberId) ||
            ammo.DefaultCaliberExcluded && !includedCalibers.Contains(ammo.CaliberId);

        internal bool AmmoExcluded(ReferenceAmmo ammo) => excludedAmmo.Contains(ammo.TemplateId) ||
            ammo.DefaultExclusionReason != null && !includedAmmo.Contains(ammo.TemplateId);

        internal bool Allowed(ReferenceAmmo ammo) => !CaliberExcluded(ammo) && !AmmoExcluded(ammo);

        internal bool VariantVisible(ReferenceAmmo ammo) => preferences.ShowPellets || ammo.Variant != "pellet";
        internal bool Selected(string caliber) => selected.Contains(caliber);
        internal IEnumerable<GraphCaliber> AvailableCalibers() =>
            catalog.Calibers.Where(caliber => caliber.Ammunition.Any(ammo => Allowed(ammo) && VariantVisible(ammo)));

        internal ReferenceAmmo[] Visible(ClientText text, string reveal)
        {
            return catalog.Reference.Data.Ammunition.Where(ammo => ammo.VariantId == reveal ||
                Allowed(ammo) && VariantVisible(ammo) && Selected(ammo.CaliberId) &&
                GraphNumbers.Matches(preferences.Search, ammo.Name, ammo.Caliber, catalog.CaliberName(ammo, preferences, text), GraphCatalog.NameKey(ammo.CaliberId))).ToArray();
        }

        internal ReferenceAmmo[] Sort(IEnumerable<ReferenceAmmo> items, ClientText text, string sortKey)
        {
            var comparer = Comparer<ReferenceAmmo>.Create((a, b) =>
            {
                if (sortKey == "Name") return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                if (sortKey == "Caliber") return StringComparer.OrdinalIgnoreCase.Compare(
                    catalog.CaliberName(a, preferences, text), catalog.CaliberName(b, preferences, text));
                var left = GraphCatalog.Stk(a, sortKey);
                var right = GraphCatalog.Stk(b, sortKey);
                return left != null || right != null
                    ? GraphNumbers.CompareStk(left?.State, left?.Shots, right?.State, right?.Shots)
                    : Nullable.Compare(GraphCatalog.Value(a, sortKey), GraphCatalog.Value(b, sortKey));
            });
            return (preferences.Descending ? items.OrderByDescending(ammo => ammo, comparer) : items.OrderBy(ammo => ammo, comparer))
                .ThenBy(ammo => ammo.VariantId, StringComparer.Ordinal).ToArray();
        }

        internal bool NavigateCalibers(IEnumerable<string> rawCalibers)
        {
            var compatible = new HashSet<string>(rawCalibers, StringComparer.Ordinal);
            preferences.Calibers = AvailableCalibers().Where(caliber => compatible.Contains(GraphCatalog.RawCaliber(caliber.Id)))
                .Select(caliber => caliber.Id).ToArray();
            preferences.CaliberSelectionInitialized = true;
            preferences.SelectedVariant = null;
            preferences.Search = "";
            preferences.CaliberSearch = "";
            preferences.Viewport = new GraphViewport();
            return preferences.Calibers.Length != 0;
        }

        internal ReferenceAmmo Navigate(string id)
        {
            var ammo = catalog.Reference.FindVariant(id) ?? catalog.Reference.FindCartridge(id);
            if (ammo == null)
                return null;
            preferences.Calibers = new[] { ammo.CaliberId };
            preferences.CaliberSelectionInitialized = true;
            preferences.SelectedVariant = ammo.VariantId;
            preferences.Search = "";
            preferences.CaliberSearch = "";
            preferences.Viewport = new GraphViewport();
            if (ammo.Variant == "pellet") preferences.ShowPellets = true;
            return ammo;
        }
    }
}
