using System.Collections.Frozen;
using System.Text.Json;
using AmmoGraph.ClientApi;
using AmmoGraph.Core;
using Microsoft.AspNetCore.Http;
using SPTarkov.Server.Core.Models.Common;

internal static class ReferenceInterfaceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var page = typeof(AmmoGraph.Web.AmmoGraphPage);
        check(page.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), inherit: false),
            "Read-only AmmoGraph page explicitly permits anonymous visitors");
        var readiness = new ReferenceDatasetService(new AmmoCatalog(null!, null!, null!, null!, null!));
        check(readiness.Get("en") == null, "Reference catalog reports not ready before prepared data publication");

        var listener = new ReferenceHttpListener(readiness, null!);
        var context = new DefaultHttpContext();
        context.Request.Path = ReferenceHttpListener.Route;
        context.Request.Method = HttpMethods.Post;
        check(listener.CanHandle(context), "SPT listener claims only the reference endpoint family");
        listener.HandleAsync(MongoId.Empty(), context, default).GetAwaiter().GetResult();
        check(context.Response.StatusCode == 405 && context.Response.Headers.Allow == "GET", "Reference listener exposes GET only");
        context.Response.StatusCode = 200;
        context.Request.Method = HttpMethods.Get;
        listener.HandleAsync(MongoId.Empty(), context, default).GetAwaiter().GetResult();
        check(context.Response.StatusCode == 401, "Reference listener requires the SPT session");
        foreach (var path in new[] { "/AmmoGraph", "/client/items/moving", "/ammograph/client/reference", "/ammograph/client/v1/private/reference" })
        {
            context.Request.Path = path;
            check(!listener.CanHandle(context), "Reference listener leaves unrelated path alone " + path);
        }

        const string id = "bbbbbbbbbbbbbbbbbbbbbbbb";
        const string success = "ShotsToKillClass1", capped = "ShotsToKillClass2", failed = "ShotsToKillClass3", missing = "ShotsToKillClass4";
        var snapshot = new AmmoSnapshot("de", [
            new AmmoEntry(id, "Testschrot", "Caliber12g:shot", "12/70 · Schrot", true,
                new Dictionary<string,double?> { ["Damage"] = 312 }.ToFrozenDictionary(), DefaultHiddenReason: "Configured")
            {
                ShotsToKill = new Dictionary<string,ShotsToKillResult>
                {
                    [success] = ShotsToKillResult.Aggregate(Enumerable.Repeat<int?>(100, 10).ToArray()),
                    [capped] = ShotsToKillResult.Aggregate(Enumerable.Repeat<int?>(null, 10).ToArray()),
                    [failed] = ShotsToKillResult.Failed
                }
            },
            new AmmoEntry(id + ":pellet", "Testschrot · Kugel", "Caliber12g:pellet", "12/70 · Kugel", true,
                new Dictionary<string,double?> { ["Damage"] = 39 }.ToFrozenDictionary(), true)
        ], [new("Damage","Schaden"), new(success,"Schüsse 1"), new(capped,"Schüsse 2"), new(failed,"Schüsse 3"), new(missing,"Schüsse 4")]);
        var projected = ReferenceDatasetService.Project(snapshot, new SimulationCatalog(),
            [new("de","Deutsch"), new("en","English")], CaliberNameMap.Defaults, new ExclusionRules { Calibers = ["Caliber12g"] });
        var load = projected.Ammunition[0];
        var pellet = projected.Ammunition[1];
        check(load.TemplateId == pellet.TemplateId && load.VariantId == id && pellet.VariantId == id + ":pellet" &&
            load.Values["Damage"] == 312 && pellet.Values["Damage"] == 39, "Reference transport separates stable template and variant identity");
        check(projected.Language == "de" && projected.Languages.Length == 2 && projected.Metrics[0].Label == "Schaden" &&
            projected.Metrics[0].BetterDirection == 1 && projected.Metrics[1].BetterDirection == -1, "Reference metric localization and comparison metadata");
        check(load.DefaultCaliberExcluded && load.DefaultExclusionReason == "Configured", "Projection carries effective reversible exclusions");
        check(load.ReferenceShotsToKill[success] == new ReferenceStk("success", 100, 10) &&
            load.ReferenceShotsToKill[capped] == new ReferenceStk("capped", null, 0) &&
            load.ReferenceShotsToKill[failed] == new ReferenceStk("failed", null, 0) &&
            load.ReferenceShotsToKill[missing] == new ReferenceStk("missing", null, null), "Reference STK states preserve numeric 100, capped, failed and missing");
        var wire = ReferenceDatasetService.Encode(projected);
        var repeat = ReferenceDatasetService.Encode(projected);
        var another = ReferenceDatasetService.Encode(projected with { Language = "en" });
        check(wire.Revision == repeat.Revision && wire.Revision != another.Revision &&
            wire.Body.Span.SequenceEqual(repeat.Body.Span), "Dataset revision is deterministic and covers effective language");
        using var json = JsonDocument.Parse(wire.Body);
        string[] fields = ["interfaceMajor", "interfaceMinor", "serverVersion", "revision", "language", "minimumSptVersion", "languages",
            "metrics", "ammunition", "armor", "carriers", "defaults", "text"];
        check(json.RootElement.EnumerateObject().Select(property => property.Name).Order().SequenceEqual(fields.Order()) &&
            json.RootElement.GetProperty("revision").GetString() == wire.Revision, "Wire payload contains only the whitelisted reference fields, with no profile data");
    }
}
