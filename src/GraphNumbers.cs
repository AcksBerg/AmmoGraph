using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AmmoGraph.Client
{
    internal sealed class GraphAxis
    {
        internal readonly double Min, Max;
        internal readonly IReadOnlyList<double> Ticks;

        GraphAxis(double min, double max, IReadOnlyList<double> ticks)
        {
            Min = min;
            Max = max;
            Ticks = ticks;
        }

        // Port of AmmoGraph.Core.ChartAxis. Keep the plot bounds independent of tick rounding.
        internal static GraphAxis Create(IEnumerable<double> input)
        {
            var values = input.Where(Finite).ToArray();
            if (values.Length == 0)
                return new GraphAxis(0, 1, new[] { 0d, 0.2, 0.4, 0.6, 0.8, 1d });
            double min = values.Min(), max = values.Max();
            double lower = min - Math.Min(Math.Abs(min) * 0.1, 10);
            if (min >= 0)
                lower = Math.Max(0, lower);
            double upper = max + Math.Min(Math.Abs(max) * 0.1, 10);
            return Range(lower, upper > lower ? upper : lower + 1);
        }

        internal static GraphAxis Range(double lower, double upper)
        {
            if (!Finite(lower) || !Finite(upper) || !Finite(upper - lower) || upper <= lower)
            {
                lower = 0;
                upper = 1;
            }
            double rawStep = (upper - lower) / 5;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
            double fraction = rawStep / magnitude;
            double step = (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10) * magnitude;
            if (!(step > 0) || !Finite(step))
                return new GraphAxis(lower, upper, new[] { lower, upper });
            var ticks = new List<double>();
            double first = Math.Ceiling(lower / step) * step;
            for (int i = 0; i < 10; i++)
            {
                double tick = first + i * step;
                if (tick > upper + step * 1e-9)
                    break;
                ticks.Add(Math.Abs(tick) < step * 1e-9 ? 0 : tick);
            }
            if (ticks.Count == 0 || ticks[0] - lower > step * 0.55)
                ticks.Insert(0, lower);
            if (upper - ticks[ticks.Count - 1] > step * 0.55)
                ticks.Add(upper);
            return new GraphAxis(lower, upper, ticks.AsReadOnly());
        }

        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static class GraphNumbers
    {
        internal static string Normalize(string value) => (value ?? "").Replace('×', 'x').Replace(".", "").Replace("/", "").Trim();

        internal static bool Matches(string query, params string[] values)
        {
            string normalized = Normalize(query);
            return values.Any(value => Normalize(value).IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static string Format(double value, CultureInfo culture) =>
            value.ToString(value != 0 && Math.Abs(value) < 0.001 ? "G3" : "0.###", culture);

        internal static int CompareStk(string left, int? leftShots, string right, int? rightShots)
        {
            int rank = Rank(left).CompareTo(Rank(right));
            return rank == 0 && left == "success" ? Nullable.Compare(leftShots, rightShots) : rank;
        }

        static int Rank(string state) => state == "success" ? 0 : state == "capped" ? 1 : 2;
    }
}
