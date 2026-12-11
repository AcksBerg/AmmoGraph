using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using Unity.Profiling;

namespace AmmoGraph.Client
{
    internal interface IDiagnosticJob : IDisposable
    {
        bool HasFiredLiveShot { get; }
        bool Advance(double budgetMilliseconds, double frameDelta);
    }

    internal sealed class TrajectoryDiagnostic : IDiagnosticJob
    {
        const string Ap = "5e023d48186a883be655e551";
        const string Pso = "58864a4f2459770fcc257101";
        const string Buckshot = "560d5e524bdc2d25448b4571";
        const string Hp = "59e4d3d286f774176a36250a";
        const string Plate = "656f603f94b480b8a500c0d6";
        const string FrontInsert = "654a8b0b0337d53f9102c2ae";
        const string Shield = "5aa7e373e5b5b000137b76f0";
        const string ArmoredBuckshot = "buckshot into soft armor";

        readonly NativeTrajectoryAdapter adapter;
        readonly NativeBallisticsAdapter contact;
        readonly Action<AsyncOperation> trackUnload;
        readonly Action<object> info, error;
        readonly Scenario[] scenarios;
        readonly List<double> frames = new List<double>();
        readonly List<double> opens = new List<double>(), spawns = new List<double>(), updates = new List<double>(), closes = new List<double>();
        readonly Stopwatch wall = Stopwatch.StartNew();
        readonly List<FlightCartridge> observedCartridges = new List<FlightCartridge>();
        readonly long heapBefore = GC.GetTotalMemory(false);
        ProfilerRecorder gcRecorder;
        Stopwatch benchmarkWall;

        FlightHooks hooks;
        bool prefabScanPending = true;
        FlightMagazine run;
        UnityEngine.Random.State runRandom;
        int scenarioIndex, runIndex, cartridgeIndex, passed, unsupported, failures, peakProjectiles, allocatedProjectiles, releasedProjectiles;
        int localQueries, suppressedEvents, leakedEvents;
        long allocatedBytes, maxFrameAllocation;
        double maxSlice;

        internal TrajectoryDiagnostic(NativeBallisticsAdapter contact, Action<AsyncOperation> trackUnload,
            Action<object> info, Action<object> error)
        {
            adapter = new NativeTrajectoryAdapter(contact);
            this.contact = contact;
            this.trackUnload = trackUnload;
            this.info = info;
            this.error = error;
            var carrier = new EquipmentSpec("ArmorVest", "5c0e51be86f774598e797894", children: new[]
            {
                new EquipmentSpec("Soft_armor_front", FrontInsert),
                new EquipmentSpec("Soft_armor_back", "654a8976f414fcea4004d78b"),
                new EquipmentSpec("Soft_armor_left", "654a8b3df414fcea4004d78f"),
                new EquipmentSpec("soft_armor_right", "654a8b80f414fcea4004d797"),
                new EquipmentSpec("Collar", "654a8ae00337d53f9102c2aa"),
                new EquipmentSpec("Groin", "654a8bc5f414fcea4004d79b"),
                new EquipmentSpec("Front_plate", Plate)
            });
            var softCarrier = new EquipmentSpec(carrier.Slot, carrier.Template,
                children: carrier.Children.Where(component => component.Slot != "Front_plate").ToArray());
            var helmet = new EquipmentSpec("Headwear", "5aa7e276e5b5b000171d0647", children: new[]
            {
                new EquipmentSpec("Helmet_top", "657bc06daab96fccee08be9b"),
                new EquipmentSpec("Helmet_back", "657bc0d8a1c61ee0c303632f"),
                new EquipmentSpec("Helmet_ears", "657bc107aab96fccee08be9f"),
                new EquipmentSpec("mod_equipment", Shield, 25, 30, true)
            });

            scenarios = new[]
            {
                new Scenario("stopped plate", FlightFixture.PlateAndChest, new[] { Pso, Pso }, result =>
                    result.Roots == 1 && result.Contacts.Count(hit => hit.Plate != 0 && hit.Applied) == 1 &&
                    result.Contacts.All(hit => hit.Plate != 0 || !hit.Applied) && result.After < result.Before &&
                    result.Contacts.Count(hit => Wore(hit, Plate)) == 1, carrier),
                new Scenario("plate to soft armor", FlightFixture.PlateAndChest, new[] { Ap }, VerifyContinuation, carrier),
                new Scenario("buckshot cartridge", FlightFixture.Chest, new[] { Buckshot, Buckshot }, result =>
                    result.Roots == 8 && result.Contacts.Count(hit => hit.Applied && hit.HealthLoss > 0) > 1 &&
                    result.After < result.Before),
                new Scenario(ArmoredBuckshot, FlightFixture.Chest, new[] { Buckshot, Buckshot }, result =>
                    result.Roots == 8 && result.Contacts.Count(hit => Wore(hit, FrontInsert)) > 1 &&
                    result.After < result.Before, softCarrier),
                new Scenario("native fragmentation", FlightFixture.FragmentSurface, new[] { Hp, Hp }, result =>
                    result.Roots == 1 && result.FragmentedChildren >= 2 && result.Contacts.Any(hit =>
                        hit.Parent > 0 && hit.Applied && hit.HealthLoss > 0) && result.After < result.Before),
                new Scenario("prefab plate to soft armor", FlightFixture.PrefabPlateAndChest, new[] { Ap }, VerifyContinuation, carrier),
                new Scenario("prefab exposed eyes", FlightFixture.PrefabExposedEyes, new[] { Pso }, result =>
                    result.Contacts.Count(hit => hit.Applied && hit.Zone == EBodyPartColliderType.Eyes) == 1 &&
                    result.Contacts.All(hit => !hit.Applied || hit.Plate == 0) && !result.Alive, carrier),
                new Scenario("prefab shielded eyes", FlightFixture.PrefabExposedEyes, new[] { Pso, Pso }, result =>
                    result.Contacts.Count(hit => hit.Applied && hit.Zone == EBodyPartColliderType.Eyes &&
                        hit.Stopped && Wore(hit, Shield)) == 1 && result.After < result.Before && result.Alive, helmet),
                new Scenario("30-round magazine", FlightFixture.StopSurface, Enumerable.Repeat(Pso, 30).ToArray(), result =>
                    result.Roots == 1 && result.Contacts.Length == 1 && !result.Contacts[0].Applied && result.After == result.Before)
            };
        }

        public bool HasFiredLiveShot => run?.Alive == true && run.InFlight;

        public bool Advance(double budgetMilliseconds, double frameDelta)
        {
            long startAllocation = GC.GetAllocatedBytesForCurrentThread();
            var stopwatch = Stopwatch.StartNew();
            frames.Add(frameDelta);
            if (hooks == null)
            {
                info("Phase 1.1 diagnostic initialises scoped flight hook leases.");
                hooks = new FlightHooks();
                EFT.InventoryLogic.ArmorComponent.OnDurabilityChanged += ObserveDurability;
                gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                info("Phase 1.1 native flight fixture capabilities " + NativeTrajectoryAdapter.FixtureCapabilities);
            }
            else if (prefabScanPending)
            {
                prefabScanPending = false;
                foreach (var mapping in NativeColliderPrefab.InspectAll())
                    info(mapping);
                foreach (string template in new[] { Plate, FrontInsert, "5c0e51be86f774598e797894",
                    "5aa7e373e5b5b000137b76f0", "5b432b2f5acfc4771e1c6622" })
                    info(NativeColliderPrefab.InspectEquipment(contact.Create(template)));
            }
            else
            {
                do { AdvanceOne(); }
                while (scenarioIndex < scenarios.Length && stopwatch.Elapsed.TotalMilliseconds < budgetMilliseconds);
            }
            maxSlice = Math.Max(maxSlice, stopwatch.Elapsed.TotalMilliseconds);
            allocatedBytes += GC.GetAllocatedBytesForCurrentThread() - startAllocation;
            if (gcRecorder.Valid && gcRecorder.Count > 0)
                maxFrameAllocation = Math.Max(maxFrameAllocation, gcRecorder.LastValue);
            if (scenarioIndex < scenarios.Length)
                return false;

            var sorted = frames.OrderBy(delta => delta).ToArray();
            info(FormattableString.Invariant($"Phase 1.1 finished supported {passed} unsupported {unsupported} failed {failures} | wall {wall.Elapsed.TotalMilliseconds:F1} ms frames {frames.Count} max slice {maxSlice:F2} ms p95 frame {sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1]:F2} ms"));
            info($"Phase 1.1 memory thread allocation counter {allocatedBytes} B, Unity session frame allocation maximum {maxFrameAllocation} B (recorder valid {gcRecorder.Valid}), managed heap delta {GC.GetTotalMemory(false) - heapBefore} B");
            info(FormattableString.Invariant($"Phase 1.1 operation maxima open {opens.DefaultIfEmpty().Max():F2} ms spawn {spawns.DefaultIfEmpty().Max():F2} ms tick {updates.DefaultIfEmpty().Max():F2} ms close {closes.DefaultIfEmpty().Max():F2} ms"));
            ReportResources();
            if (leakedEvents != 0)
                throw new InvalidOperationException("An owned armor notification reached a native subscriber");
            return true;
        }

        void AdvanceOne()
        {
            var scenario = scenarios[scenarioIndex];
            var ambient = UnityEngine.Random.state;
            var elapsed = Stopwatch.StartNew();
            try
            {
                if (run == null)
                {
                    if (scenario.Fixture == FlightFixture.StopSurface && benchmarkWall == null)
                        benchmarkWall = Stopwatch.StartNew();
                    int seed = 113357 + scenarioIndex * 317 + runIndex;
                    UnityEngine.Random.InitState(seed);
                    run = adapter.Open(scenario.Fixture, scenario.Equipment, seed, trackUnload);
                    opens.Add(elapsed.Elapsed.TotalMilliseconds);
                    return;
                }

                UnityEngine.Random.state = runRandom;
                if (!run.InFlight)
                {
                    run.BeginCartridge(scenario.Cartridges[cartridgeIndex]);
                    spawns.Add(elapsed.Elapsed.TotalMilliseconds);
                    return;
                }

                FlightCartridge cartridge = run.Advance();
                updates.Add(elapsed.Elapsed.TotalMilliseconds);
                if (cartridge == null)
                    return;
                if (!scenario.Verify(cartridge))
                {
                    info(Format("Failed", scenario, cartridge, cartridgeIndex));
                    throw new InvalidOperationException("Native cartridge failed scenario assertions");
                }
                observedCartridges.Add(cartridge);
                if (++cartridgeIndex == scenario.Cartridges.Length || !run.Alive)
                {
                    if (scenario.Name == ArmoredBuckshot)
                        VerifyBuckshotMagazine(observedCartridges);
                    CloseRun();
                    if (scenario.Fixture == FlightFixture.StopSurface)
                    {
                        info($"Phase 1.1 Supported {scenario.Name} run {runIndex + 1} cartridges {observedCartridges.Count} roots {observedCartridges.Sum(result => result.Roots)} released {observedCartridges.Sum(result => result.Released)}");
                        if (runIndex == 9)
                            info(FormattableString.Invariant($"Phase 1.1 benchmark ten 30-round magazines wall {benchmarkWall.Elapsed.TotalMilliseconds:F1} ms"));
                    }
                    else
                        for (int index = 0; index < observedCartridges.Count; index++)
                            info(Format("Supported", scenario, observedCartridges[index], index));
                    passed++;
                    AdvanceRun();
                }
            }
            catch (UnsupportedBallisticsException reason)
            {
                error($"Phase 1.1 unsupported {scenario.Name} run {runIndex + 1} needs {reason.Required}. {reason.Message}");
                unsupported++;
                CloseRun();
                AdvanceRun();
            }
            catch (Exception failure)
            {
                error($"Phase 1.1 failed {scenario.Name} run {runIndex + 1}. {failure}");
                failures++;
                CloseRun();
                // Preserve independent scenario evidence if the same failed dependency would repeat.
                runIndex = 9;
                AdvanceRun();
            }
            finally
            {
                runRandom = UnityEngine.Random.state;
                UnityEngine.Random.state = ambient;
            }
        }

        void AdvanceRun()
        {
            cartridgeIndex = 0;
            observedCartridges.Clear();
            if (++runIndex == 10)
            {
                runIndex = 0;
                scenarioIndex++;
            }
        }

        void CloseRun()
        {
            var owned = run;
            run = null;
            if (owned == null)
                return;
            var watch = Stopwatch.StartNew();
            try
            {
                owned.Dispose();
            }
            finally
            {
                closes.Add(watch.Elapsed.TotalMilliseconds);
                peakProjectiles = Math.Max(peakProjectiles, owned.ProjectileHighWater);
                allocatedProjectiles += owned.Leased;
                releasedProjectiles += owned.Released;
                localQueries += owned.Queries;
                suppressedEvents += owned.SuppressedEvents;
            }
            if (owned.Active != 0 || owned.Leased != owned.Released)
                throw new InvalidOperationException("Scoped native projectiles were not balanced on disposal");
        }

        void ObserveDurability(string id, float value, List<EFT.InventoryLogic.ArmorComponent> components)
        {
            if (FlightScope.Current?.ArmorIds.Contains(id) == true)
                leakedEvents++;
        }

        void ReportResources() => info($"Phase 1.1 projectile leases {allocatedProjectiles} released {releasedProjectiles} peak outstanding {peakProjectiles} local rays {localQueries} suppressed durability events {suppressedEvents} leaked {leakedEvents}");

        string Format(string status, Scenario scenario, FlightCartridge cartridge, int index)
        {
            var impacts = string.Join(";", cartridge.Contacts.Select(hit => FormattableString.Invariant(
                $"{hit.Projectile}<-{hit.Parent} root {hit.Root} {hit.Part}/{hit.Zone}/{hit.Plate} pen {hit.Penetration:F2} incoming {hit.IncomingDamage:F2} HP {hit.HealthLoss:F2} applied {hit.Applied} forward {hit.Forward} avoid {hit.AvoidAdditionalDamage} stopped {hit.Stopped} wear {string.Join(",", hit.Armor.Where(piece => piece.Before > piece.After).Select(piece => FormattableString.Invariant($"{piece.Template} class {piece.ArmorClass}:{piece.Before:F2}->{piece.After:F2}")))}")));
            return FormattableString.Invariant($"Phase 1.1 {status} {scenario.Name} run {runIndex + 1} cartridge {index + 1} roots {cartridge.Roots} children {cartridge.Children} fragments {cartridge.FragmentedChildren} released {cartridge.Released} HP {cartridge.Before:F2}->{cartridge.After:F2} alive {cartridge.Alive} loaded damage {cartridge.LoadedDamage} needs [{cartridge.Required}] hits [{impacts}]");
        }

        static bool Wore(FlightContact hit, string template)
        {
            return hit.Armor.Any(piece => piece.Template == template && piece.Before > piece.After);
        }

        static void VerifyBuckshotMagazine(IReadOnlyList<FlightCartridge> cartridges)
        {
            if (cartridges.Count != 2 || !cartridges[0].Alive || cartridges[0].After != cartridges[1].Before)
                throw new InvalidOperationException("Buckshot magazine did not preserve health across both cartridges");
            var first = cartridges[0].Contacts.Last().Armor.Single(piece => piece.Template == FrontInsert);
            var second = cartridges[1].Contacts.First().Armor.Single(piece => piece.Template == FrontInsert);
            if (first.After != second.Before)
                throw new InvalidOperationException("Buckshot magazine did not preserve armor durability across both cartridges");
        }

        static bool VerifyContinuation(FlightCartridge result)
        {
            var hits = result.Contacts.Where(hit => hit.Applied).ToArray();
            return result.Roots == 1 && hits.Length == 2 && hits[0].Plate != 0 && !hits[0].Stopped &&
                hits[0].HealthLoss == 0 && Wore(hits[0], Plate) && !Wore(hits[0], FrontInsert) &&
                hits[1].Plate == 0 && DescendsFrom(result.Contacts, hits[1], hits[0]) && hits[1].HealthLoss > 0 &&
                hits[1].Penetration > 0 && hits[1].IncomingDamage <= hits[0].IncomingDamage &&
                !Wore(hits[1], Plate) && Wore(hits[1], FrontInsert) &&
                result.Contacts.Where(hit => !hit.Applied).All(hit => hit.HealthLoss == 0 &&
                    !Wore(hit, Plate) && !Wore(hit, FrontInsert));
        }

        static bool DescendsFrom(FlightContact[] contacts, FlightContact hit, FlightContact ancestor)
        {
            int parent = hit.Parent;
            while (parent > 0)
            {
                if (parent == ancestor.Projectile)
                    return true;
                var contact = contacts.FirstOrDefault(candidate => candidate.Projectile == parent);
                if (contact == null || contact.Parent >= parent)
                    return false;
                parent = contact.Parent;
            }
            return false;
        }

        public void Dispose()
        {
            try { CloseRun(); }
            finally
            {
                if (scenarioIndex < scenarios.Length && hooks != null)
                    ReportResources();
                try { adapter.Dispose(); }
                finally
                {
                    if (hooks != null)
                        EFT.InventoryLogic.ArmorComponent.OnDurabilityChanged -= ObserveDurability;
                    if (gcRecorder.Valid)
                        gcRecorder.Dispose();
                    hooks?.Dispose();
                }
            }
        }

        sealed class Scenario
        {
            internal readonly string Name;
            internal readonly FlightFixture Fixture;
            internal readonly string[] Cartridges;
            internal readonly Func<FlightCartridge, bool> Verify;
            internal readonly EquipmentSpec[] Equipment;

            internal Scenario(string name, FlightFixture fixture, string[] cartridges, Func<FlightCartridge, bool> verify,
                params EquipmentSpec[] equipment)
            {
                Name = name;
                Fixture = fixture;
                Cartridges = cartridges;
                Verify = verify;
                Equipment = equipment;
            }
        }
    }
}
