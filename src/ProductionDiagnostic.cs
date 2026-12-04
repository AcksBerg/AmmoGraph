using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class ProductionDiagnostic : IDiagnosticJob
    {
        const string Pso = "58864a4f2459770fcc257101";
        const string Ap = "5e023d48186a883be655e551";
        const string Hp = "59e4d3d286f774176a36250a";
        const string Buckshot = "560d5e524bdc2d25448b4571";
        const string Shield = "5aa7e373e5b5b000137b76f0";
        const string FrontPlate = "656f603f94b480b8a500c0d6";
        const string BackPlate = "656efaf54772930db4031ff5";
        const string SidePlate = "6557458f83942d705f0c4962";
        const string Luger = "5a3c16fe86f77452b62de32a";
        const string Mp5Magazine = "5926c3b286f774640d189b6b";
        const string M855 = "54527a984bdc2d4e668b4567";
        const string M855A1 = "54527ac44bdc2d36668b4567";
        const string ForeignOwner = "com.acksberg.ammograph.client.test.patch-conflict";
        static readonly MethodInfo PatchedShot = typeof(BallisticsCalculator).GetMethod(nameof(BallisticsCalculator.CreateShot));
        readonly NativeBallisticsAdapter adapter;
        readonly Action<NativeSimulation> trackCleanup;
        readonly Action<object> info, error;
        readonly List<double> frames = new List<double>();
        readonly Scenario[] scenarios;
        readonly Stopwatch wall = Stopwatch.StartNew();
        readonly long heapStart = GC.GetTotalMemory(false);
        NativeSimulation execution;
        Stopwatch scenarioTime;
        Harmony foreignPatch;
        int leakedNotifications;
        int index, passed, unexpected;
        double maxSlice;

        internal ProductionDiagnostic(NativeBallisticsAdapter adapter, Action<NativeSimulation> trackCleanup,
            Action<object> info, Action<object> error, bool transition)
        {
            this.adapter = adapter;
            this.trackCleanup = trackCleanup;
            this.info = info;
            this.error = error;
            var carrier = new EquipmentSpec("ArmorVest", "5c0e51be86f774598e797894", children: new[]
            {
                new EquipmentSpec("Front_plate", FrontPlate),
                new EquipmentSpec("Back_plate", BackPlate),
                new EquipmentSpec("Soft_armor_front", "654a8b0b0337d53f9102c2ae"),
                new EquipmentSpec("Soft_armor_back", "654a8976f414fcea4004d78b"),
                new EquipmentSpec("Soft_armor_left", "654a8b3df414fcea4004d78f"),
                new EquipmentSpec("soft_armor_right", "654a8b80f414fcea4004d797"),
                new EquipmentSpec("Collar", "654a8ae00337d53f9102c2aa"),
                new EquipmentSpec("Groin", "654a8bc5f414fcea4004d79b")
            });
            var rig = new EquipmentSpec("TacticalVest", "5ab8dced86f774646209ec87", children: new[]
            {
                new EquipmentSpec("Left_side_plate", SidePlate),
                new EquipmentSpec("Right_side_plate", SidePlate),
                new EquipmentSpec("Soft_armor_front", "6570f6e774d84423df065f21"),
                new EquipmentSpec("Soft_armor_back", "6570f71dd67d0309980a7af8"),
                new EquipmentSpec("Soft_armor_left", "6570f74774d84423df065f25"),
                new EquipmentSpec("soft_armor_right", "6570f79c4c65ab77a6015121")
            });
            var mask = new EquipmentSpec("FaceCover", "5b432b2f5acfc4771e1c6622");
            float[] standardShieldLoss = null;
            scenarios = new[]
            {
                Case("front plate and mixed order", "RibcageUp", new[] { Ap, Pso }, result =>
                    All(result, run => run.Cartridges[0].Template == Ap && run.Cartridges[0].HealthAfter < 440 &&
                        run.Cartridges[0].Impacts.Any(hit => hit.PlateCollider != null) &&
                        run.Cartridges[0].Impacts.Any(hit => hit.PlateCollider == null && hit.Applied) &&
                        run.Cartridges[0].Armor.Count(item => item.After < item.Before) >= 2 &&
                        run.Cartridges.Skip(1).All(shot => shot.Template == Pso)), gear: carrier),
                Case("rear plate", "SpineTop", new[] { Pso }, result =>
                    All(result, run => Wore(run.Cartridges[0], BackPlate)), approach: ImpactApproach.Rear, gear: carrier),
                Case("side plate on armored rig", "RibcageLow", new[] { Pso }, result =>
                    All(result, run => Wore(run.Cartridges[0], SidePlate)), approach: ImpactApproach.Left, gear: rig),
                Case("eyes shield down", "Eyes", new[] { Pso, Pso }, result =>
                {
                    if (!All(result, run => run.Cartridges.Count == 2 && !run.DeathShot.HasValue && run.Cartridges.All(shot =>
                        Wore(shot, Shield) && shot.Armor.Any(piece => piece.Template == Shield && piece.Max == 30 && piece.OriginalMax == 50))))
                        return false;
                    standardShieldLoss = result.Runs.Select(run => run.Cartridges[0].ImmediateDamage).ToArray();
                    return true;
                },
                    gear: Helmet(true)),
                Case("repair buff and native magazine", "Eyes", new[] { Pso, Luger }, result =>
                    standardShieldLoss != null && All(result, run => run.Cartridges.Count == 2 && run.Cartridges[0].Template == Pso &&
                        run.Cartridges[1].Template == Luger &&
                        Math.Abs(run.Cartridges[0].ImmediateDamage - standardShieldLoss[run.Index - 1] * 0.75f) < 0.01f),
                    gear: Helmet(true, true), magazine: Mp5Magazine),
                Case("eyes shield up", "Eyes", new[] { Pso }, result =>
                    All(result, run => run.DeathShot == 1 && !Wore(run.Cartridges[0], Shield)), gear: Helmet(false)),
                Case("armored mask", "Eyes", new[] { Pso }, result => All(result, run => Wore(run.Cartridges[0], mask.Template)), gear: mask),
                Case("unarmored arm redistribution", "LeftUpperArm", new[] { Hp, Hp }, result =>
                    All(result, run => run.Cartridges.Count == 2 && run.Cartridges.All(shot =>
                        shot.Body.Any(part => part.Part == "LeftArm" && part.Destroyed)) && run.Cartridges[0].ImmediateDamage > 60),
                    approach: ImpactApproach.Left),
                Case("pellets 0 percent", "RibcageUp", new[] { Buckshot, Buckshot }, result =>
                    All(result, run => run.Cartridges.All(shot => Selected(shot) == 1))),
                Case("pellets 50 percent", "RibcageUp", new[] { Buckshot }, result =>
                    result.Runs.Any(run => Selected(run.Cartridges[0]) > 1 && Selected(run.Cartridges[0]) < 8), percent: 50),
                Case("pellets 100 percent", "RibcageUp", new[] { Buckshot }, result =>
                    All(result, run => Selected(run.Cartridges[0]) == 8), percent: 100),
                Case("30-round plated magazine", "RibcageUp", Enumerable.Repeat(Pso, 30).ToArray(), result =>
                    All(result, CheckPlatedMagazine), gear: carrier, magazine: Mp5Magazine),
                Case("native fragment probe on arm", "LeftUpperArm", new[] { M855, M855A1 }, CheckLineage,
                    approach: ImpactApproach.Left),
                Case("native fragment probe on plate", "RibcageUp", new[] { M855A1, M855 }, CheckLineage, gear: carrier),
                Case("unsupported zone", "UnknownZone", new[] { Pso }, result => result.Status == SimulationStatus.Unsupported,
                    expected: SimulationStatus.Unsupported),
                Case("incompatible magazine", "Eyes", new[] { Ap }, result => result.Runs.Count == 0,
                    magazine: Mp5Magazine, expected: SimulationStatus.Unsupported),
                Case("missing required attachment", "Eyes", new[] { Pso },
                    result => result.Detail.Contains("Required loaded attachment slot"),
                    gear: new EquipmentSpec("Headwear", "5aa7e276e5b5b000171d0647"), expected: SimulationStatus.Unsupported),
                Case("foreign patch conflict", "Eyes", new[] { Pso }, result => result.Runs.Count == 0,
                    expected: SimulationStatus.Unsupported, patchConflict: true)
            };
            if (transition)
                scenarios = new[] { Case("inventory transition", "RibcageUp", new[] { Pso }, result => result.KillPercent == null,
                    expected: SimulationStatus.ContextLost) };
            ArmorComponent.OnDurabilityChanged += ObserveDurability;
        }

        void ObserveDurability(string id, float value, List<ArmorComponent> components)
        {
            if (FlightScope.Current?.ArmorIds.Contains(id) == true)
                leakedNotifications++;
        }

        static EquipmentSpec Helmet(bool shieldDown, bool buff = false) => new EquipmentSpec("Headwear", "5aa7e276e5b5b000171d0647", children: new[]
        {
            new EquipmentSpec("Helmet_top", "657bc06daab96fccee08be9b"),
            new EquipmentSpec("Helmet_back", "657bc0d8a1c61ee0c303632f"),
            new EquipmentSpec("Helmet_ears", "657bc107aab96fccee08be9f"),
            new EquipmentSpec("mod_equipment", Shield, 25, 30, shieldDown, 50,
                buff ? new RepairBuffSpec("Common", 0.75, 0.5) : null, null)
        });

        static bool CheckLineage(SimulationResult result) => All(result, run => run.Cartridges.All(shot =>
            shot.Projectiles.Count == shot.ReleasedProjectiles && shot.Projectiles.All(projectile =>
                projectile.Parent == 0 || shot.Projectiles.Any(parent => parent.Id == projectile.Parent && parent.Root == projectile.Root)) &&
            shot.Impacts.Where(hit => !hit.Forward).All(hit => !hit.Applied && hit.AppliedHealthLoss == 0)));

        static bool CheckPlatedMagazine(MagazineResult run)
        {
            if (run.Cartridges[0].LoadedDamage == 59)
                return run.Cartridges.Count == 30 && !run.DeathShot.HasValue;
            // The test server doubles steel destructibility and changes PSO damage from 59 to 63.
            // In that fixture the plate must actually deplete before early native chest death.
            var last = run.Cartridges.Last();
            return run.Cartridges[0].LoadedDamage == 63 && run.DeathShot == run.Cartridges.Count &&
                run.Cartridges.Count <= 30 && last.Armor.Any(piece => piece.Template == FrontPlate && piece.After == 0) &&
                last.Impacts.Any(hit => hit.BodyCollider == "RibcageUp" && hit.PlateCollider == null && hit.Applied) &&
                last.Body.Any(part => part.Part == "Chest" && part.Destroyed);
        }

        static int Selected(CartridgeResult shot) => shot.Roots.Count(root => root.Disposition != ProjectileDisposition.Unselected);

        static bool Wore(CartridgeResult cartridge, string template) =>
            cartridge.Armor.Any(armor => armor.Template == template && armor.After < armor.Before);

        static bool All(SimulationResult result, Func<MagazineResult, bool> condition) => result.Runs.All(condition);

        static Scenario Case(string name, string zone, IEnumerable<string> firingOrder, Func<SimulationResult, bool> verify,
            ImpactApproach approach = ImpactApproach.Front, double percent = 0, EquipmentSpec gear = null,
            string magazine = null, SimulationStatus expected = SimulationStatus.Completed, bool patchConflict = false)
        {
            return new Scenario(name, new SimulationRequest(firingOrder,
                gear == null ? Array.Empty<EquipmentSpec>() : new[] { gear }, zone, approach, percent, magazineTemplate: magazine),
                verify, expected, patchConflict);
        }

        public bool HasFiredLiveShot => execution?.HasLiveProjectile == true;

        public bool Advance(double budgetMilliseconds, double frameDelta)
        {
            var watch = Stopwatch.StartNew();
            frames.Add(frameDelta);
            var scenario = scenarios[index];
            if (execution == null)
            {
                scenarioTime = Stopwatch.StartNew();
                if (scenario.PatchConflict)
                {
                    foreignPatch = new Harmony(ForeignOwner);
                    foreignPatch.Patch(PatchedShot, prefix: new HarmonyMethod(typeof(ProductionDiagnostic), nameof(PreserveShot)));
                }
                execution = (NativeSimulation)adapter.Start(scenario.Request);
            }
            else if (execution.Advance(budgetMilliseconds))
            {
                var result = execution.Result;
                if (index == 0)
                    info("Phase 1.2 loaded inputs " + result.LoadedDataProvenance);
                var runs = result.Runs;
                var shots = runs.SelectMany(run => run.Cartridges).ToArray();
                var sample = shots.FirstOrDefault();
                bool balanced = execution.Leased == execution.Released && shots.All(shot =>
                    shot.Roots.Count + shot.ChildProjectiles == shot.ReleasedProjectiles);
                bool patchesRemoved = !Harmony.GetAllPatchedMethods().Any(method => Harmony.GetPatchInfo(method).Owners.Contains(FlightHooks.Id));
                bool foreignPreserved = !scenario.PatchConflict || Harmony.GetPatchInfo(PatchedShot)?.Owners.Contains(ForeignOwner) == true;
                bool valid = result.Status == scenario.Expected && balanced && patchesRemoved && foreignPreserved &&
                    leakedNotifications == 0 && scenario.Verify(result);
                if (valid)
                    passed++;
                else
                    unexpected++;
                var firstHits = sample == null ? "" : string.Join(",", sample.Impacts.Select(hit =>
                    hit.BodyCollider + "/" + (hit.PlateCollider ?? "-") + "/" + hit.Applied));
                var wear = sample == null ? "" : string.Join(",", sample.Armor.Where(piece => piece.After < piece.Before)
                    .Select(piece => FormattableString.Invariant($"{piece.SlotPath}/{piece.ArmorClass}:{piece.Before:F2}->{piece.After:F2}")));
                var message = FormattableString.Invariant($"Phase 1.2 {scenario.Name}: {result.Status}, check {valid}, runs {runs.Count}, cartridges {shots.Length}, kills {result.SuccessfulKills}, fragments {shots.Sum(shot => shot.FragmentChildren)}, leases {execution.Leased}/{execution.Released}, peak {execution.PeakOutstanding}, scenes {execution.SceneCount}, scoped durability {execution.SuppressedDurabilityEvents}, wall {scenarioTime.Elapsed.TotalMilliseconds:F1} ms, first loaded damage {sample?.LoadedDamage}, first HP loss {sample?.ImmediateDamage:F2}, hits [{firstHits}], wear [{wear}], detail {result.Detail}");
                if (valid) info(message); else error(message);
                if (execution.DiagnosticFailure != null)
                    error(execution.DiagnosticFailure);
                execution.Dispose();
                execution = null;
                foreignPatch?.UnpatchSelf();
                foreignPatch = null;
                index++;
            }
            maxSlice = Math.Max(maxSlice, watch.Elapsed.TotalMilliseconds);
            if (index != scenarios.Length)
                return false;

            var sorted = frames.OrderBy(delta => delta).ToArray();
            info(FormattableString.Invariant($"Phase 1.2 finished checks {passed} unexpected {unexpected} wall {wall.Elapsed.TotalMilliseconds:F1} ms frames {frames.Count} max slice {maxSlice:F2} ms p95 frame {sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1]:F2} ms heap delta {GC.GetTotalMemory(false) - heapStart} B owned event leaks {leakedNotifications} fragmentable shapes {adapter.FragmentableShapes}"));
            return true;
        }

        public void Dispose()
        {
            try { adapter.Dispose(); }
            finally
            {
                ArmorComponent.OnDurabilityChanged -= ObserveDurability;
                foreignPatch?.UnpatchSelf();
            }
            if (execution != null)
            {
                trackCleanup(execution);
                info($"Phase 1.2 disposal leases {execution.Leased}/{execution.Released} scenes {execution.SceneCount}");
            }
        }

        static bool PreserveShot() => true;

        sealed class Scenario
        {
            internal readonly string Name;
            internal readonly SimulationRequest Request;
            internal readonly Func<SimulationResult, bool> Verify;
            internal readonly SimulationStatus Expected;
            internal readonly bool PatchConflict;

            internal Scenario(string name, SimulationRequest request, Func<SimulationResult, bool> verify,
                SimulationStatus expected, bool patchConflict)
            {
                Name = name;
                Request = request;
                Verify = verify;
                Expected = expected;
                PatchConflict = patchConflict;
            }
        }
    }
}
