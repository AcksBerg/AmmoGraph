using System.Globalization;
using AmmoGraph.Client;
using AmmoGraph.Core;

int checks = 0;
foreach (var values in new double[][] { [], [0], [20, 89], [1, 400], [-20, -3], [-5, 400], [0.0001, 0.0004], [double.NaN, 0, 100, double.PositiveInfinity] })
{
    var expected = ChartAxis.Create(values);
    var actual = GraphAxis.Create(values);
    Check(expected.Min == actual.Min && expected.Max == actual.Max && expected.Ticks.SequenceEqual(actual.Ticks), "axis parity");
}

foreach (var query in new[] { "9x18", " 12/70 ", "7.62x39", " × ", "сНб", "日本", ".", "", "missing" })
{
    string[] text = ["9×18 mm", "12/70", "7.62×39", "СНБ", "日本語"];
    Check(AmmoSearch.Normalize(query) == GraphNumbers.Normalize(query) &&
        AmmoSearch.Matches(query, text) == GraphNumbers.Matches(query, text), "search parity for " + query);
}

foreach (var name in new[] { "en", "de", "fr", "ar" })
{
    var culture = CultureInfo.GetCultureInfo(name);
    foreach (var value in new[] { 0, -0.0001234, 0.0001234, -1.23456, 100d, 451.5624 })
    {
        // AmmoGraphPage.razor Format(double) uses this reference presentation rule.
        var expected = value.ToString(value != 0 && Math.Abs(value) < 0.001 ? "G3" : "0.###", culture);
        Check(GraphNumbers.Format(value, culture) == expected, "number formatting for " + name);
    }
}
Console.WriteLine($"{checks} graph parity checks passed");

void Check(bool expected, string name)
{
    if (!expected)
        throw new InvalidOperationException(name);
    checks++;
}
