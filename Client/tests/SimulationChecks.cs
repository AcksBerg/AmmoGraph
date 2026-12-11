using System;
using System.Collections.Generic;
using System.Linq;
using AmmoGraph.Client;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class SimulationChecks
{
    static int checks;

    static void Main()
    {
        var cartridges = new[] { "first", "second", "third" };
        var accessories = new[] { new EquipmentSpec("Front_plate", "plate-template", 25, 30) };
        var equipment = new[] { new EquipmentSpec("ArmorVest", "carrier-template", children: accessories) };
        var request = new SimulationRequest(cartridges, equipment, "RibcageUp", seed: 1, magazineTemplate: "magazine-template");
        cartridges[0] = "changed";
        accessories[0] = null;
        equipment[0] = null;
        Require(request.RunCount == 10 && request.PelletHitPercent == 100, "ten runs and default pellet percentage");
        Require(request.FiringOrder.SequenceEqual(new[] { "first", "second", "third" }), "ordered and immutable firing order");
        Require(request.Equipment[0].Children[0].Durability == 25, "nested equipment snapshot isolation");
        var copy = JsonConvert.DeserializeObject<SimulationRequest>(JsonConvert.SerializeObject(request));
        Require(copy.FiringOrder.SequenceEqual(request.FiringOrder) && copy.MagazineTemplate == request.MagazineTemplate &&
            copy.Equipment[0].Children[0].MaxDurability == 30, "request JSON round-trip preserves mixed order and repair condition");
        CheckPreciseTarget(request);

        var random = new Random(12);
        Require(PelletHitPolicy.Count(8, 0, random) == 1, "minimum one selected pellet");
        Require(PelletHitPolicy.Count(8, 100, random) == 8, "all pellets selected at 100 percent");
        Require(PelletHitPolicy.Count(1, 0, random) == 1, "single-projectile cartridge unaffected");
        var trials = Enumerable.Range(0, 10000).Select(_ => PelletHitPolicy.Count(8, 50, random)).ToArray();
        Require(trials.All(value => value >= 1 && value <= 8) &&
            Math.Abs(trials.Average() - 4) < 0.06, "intermediate percentage preserves requested mean");

        var runs = Enumerable.Range(1, 10).Select(index => index < 6
            ? new MagazineResult(index, index, SimulationStatus.Completed, null, new[] { Shot(1, 440, 355, false) })
            : new MagazineResult(index, index, SimulationStatus.Completed, null,
                new[] { Shot(1, 440, 436, true), Shot(2, 436, 433, true) })).ToArray();
        var result = Result(request, SimulationStatus.Completed, runs);
        Require(result.KillPercent == 50 && result.SuccessfulKills == 5 && result.SurvivingTargets == 5 &&
            result.MeanDeathShot == 1 && result.MinimumDeathShot == 1 && result.MaximumDeathShot == 1,
            "death probabilities use ten runs and only death shots contribute to STK");
        Require(result.Runs[9].DeathShot == null, "survival has no numeric death shot");
        Require(result.Cartridges[0].Samples == 10 && result.Cartridges[1].Samples == 5 &&
            result.Cartridges[1].MeanDamage == 3 && result.Cartridges[1].MeanCumulativeDamage == 7,
            "early deaths do not become zero samples on later cartridges");
        Require(result.Cartridges[0].PenetrationSamples == 0 && result.Cartridges[0].PenetrationPercent == null,
            "unavailable penetration stays unavailable");
        var partial = Result(request, SimulationStatus.Failed, runs.Take(2).Concat(new[] {
            new MagazineResult(3, 3, SimulationStatus.Failed, "probe", new[] { Shot(1, 440, 431, true) })
        }));
        Require(partial.KillPercent == null && partial.MeanDeathShot == null && partial.Runs.Count == 3 &&
            partial.Cartridges[0].Samples == 3, "incomplete run retains observations and suppresses ten-run metrics");
        var resultCopy = JsonConvert.DeserializeObject<SimulationResult>(JsonConvert.SerializeObject(result));
        Require(resultCopy.KillPercent == result.KillPercent && resultCopy.Cartridges[1].Samples == 5 &&
            resultCopy.Runs[0].DeathShot == 1 && resultCopy.Runs[9].Cartridges[1].HealthAfter == 433 &&
            resultCopy.LoadedDataProvenance == result.LoadedDataProvenance, "result JSON round-trip reconstructs statistics from its observations");
        Console.WriteLine(checks + " simulation contract checks passed");
    }

    static void CheckPreciseTarget(SimulationRequest legacy)
    {
        Require(legacy.TargetKind == TargetSelectionKind.Legacy && !JsonConvert.SerializeObject(legacy).Contains("TargetKind"),
            "legacy requests keep their original serialized target form");
        var target = new PreciseTargetSelection(PreciseTargetSelection.CurrentVersion, "installed pose", new string('a', 64),
            new TargetPoint(1, 2, 3), new TargetPoint(0, 0, -1), "authored collider", new TargetPoint(.02f, .03f, .04f),
            new TargetPoint(1, 2, .5f), PreciseTargetSelection.VisualRevision(legacy.Equipment));
        var draft = new SimulationRequest(legacy.FiringOrder, legacy.Equipment, legacy.HitZone, legacy.Approach, legacy.PelletHitPercent,
            legacy.Seed, legacy.MagazineTemplate, null, null, null, TargetSelectionKind.Precise, target);
        var json = JsonConvert.SerializeObject(draft);
        var copy = JsonConvert.DeserializeObject<SimulationRequest>(json);
        Require(copy.TargetWellFormed && copy.TargetMatchesEquipment && copy.PreciseTarget.RayDirection.Z == -1 &&
            copy.PreciseTarget.MarkerAnchor.Z == .5f, "typed precise request round-trips the native ray and visual marker");
        var tampered = JObject.Parse(json);
        tampered["PreciseTarget"]["RayDirection"]["Z"] = -2f;
        var changed = tampered.ToObject<SimulationRequest>();
        Require(!changed.TargetWellFormed && changed.TargetKind == TargetSelectionKind.Precise,
            "invalid precise directions cannot fall through as legacy targets");
        var reloaded = EditorDraft.WithMagazine(draft, new[] { "other round" }, "other magazine");
        var pellet = EditorDraft.WithPelletPercent(reloaded, 50);
        var unprotected = EditorDraft.WithEquipment(pellet, new[] { new EquipmentSpec("ArmorVest", "carrier-template", children:
            new[] { new EquipmentSpec("Front_plate", "plate-template", 0, 30) }) });
        Require(ReferenceEquals(unprotected.PreciseTarget, target) && unprotected.TargetMatchesEquipment && unprotected.PelletHitPercent == 50,
            "magazine, pellet and pure durability edits preserve the selected ray");
        var unequipped = EditorDraft.WithEquipment(draft, Array.Empty<EquipmentSpec>());
        Require(ReferenceEquals(unequipped.PreciseTarget, target) && unequipped.TargetKind == TargetSelectionKind.Precise &&
            !unequipped.TargetMatchesEquipment, "changed visual equipment leaves the prior precise selection unavailable");
    }

    static SimulationResult Result(SimulationRequest request, SimulationStatus status, IEnumerable<MagazineResult> runs) =>
        new SimulationResult("test", "test", "test", Array.Empty<string>(), request, status, null, runs);

    static CartridgeResult Shot(int index, float before, float after, bool alive) =>
        new CartridgeResult(index, "ammo", 10, before, after, alive, 0, 0, 0,
            Array.Empty<BodyHealth>(), Array.Empty<ArmorObservation>(), Array.Empty<ProjectileObservation>(),
            Array.Empty<ImpactObservation>());

    static void Require(bool expected, string message)
    {
        if (!expected)
            throw new InvalidOperationException("FAIL " + message);
        Console.WriteLine("PASS " + message);
        checks++;
    }
}
