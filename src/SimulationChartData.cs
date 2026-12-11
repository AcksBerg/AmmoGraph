using System;
using System.Collections.Generic;
using System.Linq;

namespace AmmoGraph.Client
{
    public sealed class SimulationChartPreferences
    {
        public bool DefaultVisible { get; set; } = true;
        public Dictionary<string, bool> Series { get; set; } = new Dictionary<string, bool>(StringComparer.Ordinal);

        internal bool Visible(string id) => Series.TryGetValue(id, out bool visible) ? visible : DefaultVisible;
        internal void Set(string id, bool visible)
        {
            if (visible == DefaultVisible) Series.Remove(id);
            else Series[id] = visible;
        }

        internal void SetAll(IEnumerable<string> ids, bool visible)
        {
            foreach (string id in ids) Set(id, visible);
        }

        internal SimulationChartPreferences Copy()
        {
            var copy = new SimulationChartPreferences
            {
                DefaultVisible = DefaultVisible, Series = new Dictionary<string, bool>(Series, StringComparer.Ordinal)
            };
            if (copy.Series.TryGetValue("death", out bool visible))
            {
                foreach (string id in SimulationChartData.LethalSeries)
                    if (!copy.Series.ContainsKey(id)) copy.Set(id, visible);
                copy.Series.Remove("death");
            }
            return copy;
        }
    }

    internal sealed class SimulationArmorSample
    {
        internal readonly int Samples;
        internal readonly double Durability, RepairMax, OriginalMax, Percent;
        internal SimulationArmorSample(IReadOnlyList<ArmorObservation> observations, bool initial)
        {
            Samples = observations.Count;
            Durability = observations.Average(part => (double)(initial ? part.Before : part.After));
            RepairMax = observations.Average(part => (double)part.Max);
            OriginalMax = observations.Average(part => (double)part.OriginalMax);
            Percent = observations.Average(part => 100d * (initial ? part.Before : part.After) / part.OriginalMax);
        }
    }

    internal sealed class SimulationArmorSeries
    {
        internal readonly string Id, Path, Template;
        internal SimulationArmorSample Initial;
        internal SimulationArmorSeries(ArmorObservation first)
        {
            Id = Key(first);
            Path = first.SlotPath;
            Template = first.Template;
        }
        internal static string Key(ArmorObservation part) => "armor/" + part.SlotPath + "/" + part.Template;
    }

    internal sealed class SimulationChartShot
    {
        internal readonly int Index, Fired, Cohort, Penetrations, PenetrationSamples, Roots, Selected, Misses, Fragments, Contacts;
        internal readonly string Template;
        internal readonly double? Damage, Blunt, Impact, Penetration;
        internal readonly double Cumulative;
        internal readonly IReadOnlyDictionary<string, SimulationArmorSample> Armor;

        internal SimulationChartShot(int index, string template, IReadOnlyList<CartridgeResult> shots,
            double cumulative, int cohort, bool measured, HashSet<string> relevant)
        {
            Index = index;
            Template = template;
            Fired = shots.Count;
            Cohort = cohort;
            Cumulative = cumulative;
            if (Fired > 0)
            {
                Damage = shots.Average(shot => (double)shot.ImmediateDamage);
                if (measured && shots.All(VerifiedBreakdown))
                {
                    Blunt = shots.Average(shot => (double)shot.BluntDamage);
                    Impact = shots.Average(shot => shot.Impacts.Where(hit => !hit.Blunt).Sum(hit => (double)hit.AppliedHealthLoss));
                }
                var applicable = shots.Select(shot => shot.Penetrated).Where(value => value.HasValue).ToArray();
                Penetrations = applicable.Count(value => value == true);
                PenetrationSamples = applicable.Length;
                if (PenetrationSamples > 0) Penetration = 100d * Penetrations / PenetrationSamples;
                Roots = shots.Sum(shot => shot.Roots.Count);
                Selected = shots.Sum(shot => shot.Roots.Count(root => root.Disposition != ProjectileDisposition.Unselected));
                Misses = shots.Sum(shot => shot.Roots.Count(root => root.Disposition == ProjectileDisposition.Miss));
                Fragments = shots.Sum(shot => shot.FragmentChildren);
                Contacts = shots.Sum(shot => shot.Impacts.Count);
            }
            Armor = ArmorSamples(shots, false, relevant);
        }

        static bool VerifiedBreakdown(CartridgeResult shot) => shot.ImmediateDamage >= 0 &&
            shot.Impacts.All(hit => hit.AppliedHealthLoss >= 0 && (hit.Applied || hit.AppliedHealthLoss == 0)) &&
            Math.Abs(shot.Impacts.Sum(hit => (double)hit.AppliedHealthLoss) - shot.ImmediateDamage) <= .001;

        internal static Dictionary<string, SimulationArmorSample> ArmorSamples(IEnumerable<CartridgeResult> shots, bool initial,
            HashSet<string> relevant)
        {
            var groups = shots.SelectMany(shot => shot.Armor.GroupBy(SimulationArmorSeries.Key).Where(group => group.Count() == 1)
                    .Select(group => group.First())).Where(part => relevant.Contains(SimulationArmorSeries.Key(part)))
                .GroupBy(SimulationArmorSeries.Key);
            return groups.Where(group => group.All(ValidArmor)).ToDictionary(group => group.Key,
                group => new SimulationArmorSample(group.ToArray(), initial), StringComparer.Ordinal);
        }

        static bool ValidArmor(ArmorObservation part) => part.OriginalMax > 0 && !float.IsInfinity(part.OriginalMax) &&
            part.Max >= 0 && part.Max <= part.OriginalMax && part.Before >= 0 && part.Before <= part.Max &&
            part.After >= 0 && part.After <= part.Max;
    }

    internal readonly struct SimulationLethalMarker
    {
        internal readonly string Id;
        internal readonly double Shot;
        internal SimulationLethalMarker(string id, double shot) { Id = id; Shot = shot; }
    }

    internal sealed class SimulationChartData
    {
        internal const string Blunt = "blunt", Impact = "impact", Cumulative = "cumulative", Penetration = "penetration",
            EarliestDeath = "death/earliest", MeanDeath = "death/mean", LatestDeath = "death/latest",
            TrialDeath = "death/trial", Names = "names";
        internal static readonly string[] LethalSeries = { EarliestDeath, MeanDeath, LatestDeath, TrialDeath };
        internal readonly SimulationChartShot[] Shots;
        internal readonly SimulationArmorSeries[] Armor;
        internal readonly SimulationLethalMarker[] LethalMarkers;
        internal readonly bool MeasuredArmorContacts;
        internal readonly MagazineResult Trial;

        internal SimulationChartData(SimulationResult result, MagazineResult trial = null)
        {
            if (!WorkspaceStore.IsCompleted(result) || trial != null && !result.Runs.Contains(trial))
                throw new ArgumentException("Chart requires a complete native run cohort or a trial from that cohort");
            Trial = trial;
            var runs = trial == null ? result.Runs : new[] { trial };
            var markers = new List<SimulationLethalMarker>(3);
            if (trial != null)
            {
                if (trial.DeathShot.HasValue) markers.Add(new SimulationLethalMarker(TrialDeath, trial.DeathShot.Value));
            }
            else if (result.MeanDeathShot.HasValue)
            {
                markers.Add(new SimulationLethalMarker(EarliestDeath, result.MinimumDeathShot.Value));
                markers.Add(new SimulationLethalMarker(MeanDeath, result.MeanDeathShot.Value));
                markers.Add(new SimulationLethalMarker(LatestDeath, result.MaximumDeathShot.Value));
            }
            LethalMarkers = markers.ToArray();
            MeasuredArmorContacts = result.MeasuredArmorContacts;
            var relevant = new HashSet<string>(StringComparer.Ordinal);
            if (MeasuredArmorContacts)
                foreach (var hit in runs.SelectMany(run => run.Cartridges).SelectMany(shot => shot.Impacts).Where(hit => hit.Applied))
                    foreach (var part in hit.Armor.Where(part => part.ContactOrder > 0))
                        relevant.Add(SimulationArmorSeries.Key(part));
            var initial = SimulationChartShot.ArmorSamples(runs.Select(run => run.Cartridges[0]), true, relevant);
            Armor = runs.SelectMany(run => run.Cartridges).SelectMany(shot => shot.Armor)
                .Where(part => relevant.Contains(SimulationArmorSeries.Key(part)))
                .GroupBy(SimulationArmorSeries.Key).Select(group =>
                {
                    var series = new SimulationArmorSeries(group.First());
                    if (initial.TryGetValue(group.Key, out var sample)) series.Initial = sample;
                    return series;
                }).ToArray();
            var finalLoss = new double[runs.Count];
            Shots = new SimulationChartShot[runs.Max(run => run.Cartridges.Count)];
            for (int index = 0; index < Shots.Length; index++)
            {
                var fired = new List<CartridgeResult>(runs.Count);
                for (int run = 0; run < runs.Count; run++)
                {
                    var cartridges = runs[run].Cartridges;
                    if (index >= cartridges.Count) continue;
                    var shot = cartridges[index];
                    fired.Add(shot);
                    finalLoss[run] = cartridges[0].HealthBefore - shot.HealthAfter;
                }
                Shots[index] = new SimulationChartShot(index + 1, result.Request.FiringOrder[index], fired,
                    finalLoss.Average(), runs.Count, result.MeasuredImpactHealthLoss, relevant);
            }
        }

        internal double HpMaximum(SimulationChartPreferences preferences)
        {
            double max = 0;
            bool blunt = preferences.Visible(Blunt), impact = preferences.Visible(Impact), cumulative = preferences.Visible(Cumulative);
            foreach (var shot in Shots)
            {
                max = Math.Max(max, (blunt ? shot.Blunt ?? 0 : 0) + (impact ? shot.Impact ?? 0 : 0));
                if (cumulative) max = Math.Max(max, shot.Cumulative);
            }
            if (max <= 0) return 4;
            double step = Math.Pow(10, Math.Floor(Math.Log10(max / 4)));
            double scaled = max / (4 * step);
            return 4 * step * (scaled <= 1 ? 1 : scaled <= 2 ? 2 : scaled <= 5 ? 5 : 10);
        }
    }
}
