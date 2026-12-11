using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using Newtonsoft.Json;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    [BepInPlugin("com.acksberg.ammograph.client.phase1", "AmmoGraph.Client Phase 1", "0.1.0")]
    public sealed class DiagnosticPlugin : BaseUnityPlugin
    {
        const int RunCount = 10;
        const double FrameBudgetMilliseconds = 2;
        IDiagnosticJob job;
        readonly List<AsyncOperation> pendingScenes = new List<AsyncOperation>();
        readonly List<NativeSimulation> pendingJobs = new List<NativeSimulation>();
        bool autoFlight;
        bool autoProduction;
        bool autoInfrastructure, missingInterface;
        bool autoTransition, transitionTriggered;
        int autoStarts;
        Stopwatch cancellationCleanup;
        MenuTaskBar menu;
        Profile realProfile;
        IHealthController realHealth;
        object session;
        Dictionary<string, string> originalState;
        bool autoRun;
        bool autoCancel;
        bool autoFail;
        bool cleanupPending;
        float nextMenuLookup;
        EftBindings bindings;
        NativeBallisticsAdapter adapter;

        void Awake()
        {
            NativeMenuContext.CaptureMainThread();
            var arguments = Environment.GetCommandLineArgs();
            bool productionRepeat = arguments.Contains("-ammograph-phase12-repeat");
            autoTransition = arguments.Contains("-ammograph-phase12-transition");
            bool repeat = arguments.Contains("-ammograph-phase11-repeat") || productionRepeat;
            autoProduction = autoTransition || productionRepeat || arguments.Contains("-ammograph-phase12") ||
                arguments.Contains("-ammograph-phase12-cancel") || arguments.Contains("-ammograph-phase12-fail");
            autoFail = arguments.Contains("-ammograph-phase11-fail") || arguments.Contains("-ammograph-phase12-fail");
            autoFlight = repeat || autoFail || arguments.Contains("-ammograph-phase11") || arguments.Contains("-ammograph-phase11-cancel");
            autoCancel = arguments.Contains("-ammograph-phase1-cancel") || arguments.Contains("-ammograph-phase11-cancel") || arguments.Contains("-ammograph-phase12-cancel");
            missingInterface = arguments.Contains("-ammograph-phase2-missing");
            autoInfrastructure = missingInterface || arguments.Contains("-ammograph-phase2");
            autoRun = autoInfrastructure || autoProduction || autoFlight || autoCancel || arguments.Contains("-ammograph-phase1");
            autoStarts = repeat ? 2 : autoRun ? 1 : 0;
            try
            {
                bindings = new EftBindings();
            Logger.LogInfo("F8 runs direct-contact checks. F9 runs native trajectory checks. F10 exercises the native service. F11 checks application and server integration.");
            }
            catch (Exception error)
            {
                Logger.LogError(error);
                enabled = false;
            }
        }

        void Update()
        {
            pendingScenes.RemoveAll(operation => operation.isDone);
            pendingJobs.RemoveAll(execution => execution.CleanupComplete);
            if (cleanupPending && pendingScenes.Count == 0 && pendingJobs.Count == 0)
            {
                cleanupPending = false;
                int remaining = Resources.FindObjectsOfTypeAll<DiagnosticTarget>().Length;
                if (remaining == 0)
                    Logger.LogInfo("Unity cleanup confirmed after deferred destruction. No pending owned scenes.");
                else
                    Logger.LogError("Diagnostic target objects left after cleanup " + remaining);
                if (cancellationCleanup != null)
                {
                    Logger.LogInfo(FormattableString.Invariant($"Cancellation detection to deferred cleanup {cancellationCleanup.Elapsed.TotalMilliseconds:F2} ms."));
                    cancellationCleanup = null;
                }
            }

            bool flightPressed = Input.GetKeyDown(KeyCode.F9);
            bool productionPressed = Input.GetKeyDown(KeyCode.F10);
            bool infrastructurePressed = Input.GetKeyDown(KeyCode.F11);
            bool pressed = infrastructurePressed || productionPressed || flightPressed || Input.GetKeyDown(KeyCode.F8);
            if (job != null)
            {
                if (pressed || (autoCancel && job.HasFiredLiveShot) || !TryMenuContext(out var currentSession, out _, out _) || !ReferenceEquals(currentSession, session))
                {
                    EndJob("cancelled");
                    return;
                }
                try
                {
                    if (autoFail && job.HasFiredLiveShot)
                        throw new InvalidOperationException((autoProduction ? "Phase 1.2" : "Phase 1.1") + " injected exception with a live owned projectile");
                    if (autoTransition && !transitionTriggered && job.HasFiredLiveShot)
                    {
                        transitionTriggered = true;
                        Logger.LogInfo("Phase 1.2 opening real inventory with a live virtual projectile.");
                        menu.TranslateCommand(EFT.InputSystem.ECommand.ToggleInventory);
                    }
                    double frameDelta = Time.unscaledDeltaTime * 1000;
                    if (job.Advance(autoCancel || autoFail || autoTransition ? 0 : FrameBudgetMilliseconds, frameDelta))
                        EndJob("completed");
                }
                catch (UnsupportedBallisticsException reason)
                {
                    Logger.LogWarning($"Diagnostic requires {reason.Required}. {reason.Message}");
                    EndJob("unsupported");
                }
                catch (Exception error)
                {
                    Logger.LogError(error);
                    EndJob("failed");
                }
                return;
            }

            if (cleanupPending || (!pressed && !autoRun))
                return;
            if (!TryMenuContext(out var activeSession, out var profile, out var health))
            {
                if (pressed)
                    Logger.LogWarning("Open the logged-in SPT menu before starting the diagnostic.");
                return;
            }
            bool infrastructure = infrastructurePressed || (autoRun && autoInfrastructure);
            bool production = productionPressed || (autoRun && autoProduction);
            bool flight = flightPressed || (autoRun && autoFlight);
            autoRun = --autoStarts > 0;
            try
            {
                adapter = new NativeBallisticsAdapter(bindings);
                session = activeSession;
                realProfile = profile;
                realHealth = health;
                var audit = Stopwatch.StartNew();
                originalState = Fingerprint();
                Logger.LogInfo(FormattableString.Invariant($"Initial isolation audit {audit.Elapsed.TotalMilliseconds:F2} ms."));
                Logger.LogInfo("EFT MVID " + typeof(Player).Module.ModuleVersionId + " loaded Harmony owners " + string.Join(" | ", bindings.PatchedMethods()));
                Logger.LogInfo("Begin out-of-raid checks with " + RunCount + " runs per scenario.");
                job = infrastructure ? (IDiagnosticJob)new InfrastructureDiagnostic(Logger.LogInfo, missingInterface) : production ? (IDiagnosticJob)new ProductionDiagnostic(adapter, pendingJobs.Add, Logger.LogInfo, Logger.LogError, autoTransition) : flight
                    ? (IDiagnosticJob)new TrajectoryDiagnostic(adapter, TrackSceneUnload, Logger.LogInfo, Logger.LogError)
                    : new DiagnosticJob(adapter, RunCount, Logger.LogInfo, Logger.LogError);
            }
            catch (Exception error)
            {
                Logger.LogError(error);
                EndJob("failed to start");
            }
        }

        bool TryMenuContext(out object activeSession, out Profile profile, out IHealthController health)
        {
            activeSession = null;
            profile = null;
            health = null;
            if (Singleton<GameWorld>.Instantiated || Singleton<AbstractGame>.Instantiated)
                return false;

            if ((menu == null || !menu.isActiveAndEnabled) && Time.unscaledTime >= nextMenuLookup)
            {
                menu = Object.FindObjectOfType<MenuTaskBar>();
                nextMenuLookup = Time.unscaledTime + 1;
            }
            var context = ItemUiContext.Instance;
            if (menu == null || !menu.isActiveAndEnabled || context == null)
                return false;
            var backend = context.Session;
            profile = backend?.Profile;
            activeSession = backend;
            health = bindings.MenuHealth.GetValue(context) as IHealthController;
            return profile?.Inventory != null && profile.Health != null;
        }

        Dictionary<string, string> Fingerprint()
        {
            var health = new StringBuilder(JsonConvert.SerializeObject(realProfile.Health));
            if (realHealth != null)
            {
                health.Append('|').Append(realHealth.IsAlive);
                foreach (EBodyPart part in NativeBallisticsAdapter.Parts)
                {
                    ValueStruct hp = realHealth.GetBodyPartHealth(part, false);
                    health.Append('|').Append(JsonConvert.SerializeObject(hp)).Append('|').Append(realHealth.IsBodyPartDestroyed(part));
                }
            }

            var skills = new StringBuilder();
            var inventory = new StringBuilder();
            var durability = new StringBuilder();
            var ammunition = new StringBuilder();
            foreach (var skill in realProfile.Skills.Skills)
                skills.Append('|').Append(skill.Id).Append('|').Append(skill.Current);
            foreach (Item item in realProfile.Inventory.GetPlayerItems().OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                inventory.Append('|').Append(item.Id).Append('|').Append(item.StringTemplateId)
                    .Append('|').Append(item.StackObjectsCount).Append('|').Append(item.SpawnedInSession)
                    .Append('|').Append(item.CurrentAddress?.Container.ParentItem?.Id)
                    .Append('|').Append(item.CurrentAddress?.Container.ID)
                    .Append('|').Append(item.CurrentAddress)
                    .Append('|').Append(JsonConvert.SerializeObject(adapter.ReadItemDiff(item)));
                if (item.GetItemComponent<RepairableComponent>() is RepairableComponent repairable)
                    durability.Append('|').Append(item.Id).Append('|').Append(repairable.Durability).Append('|').Append(repairable.MaxDurability);
                if (item is Ammo)
                    ammunition.Append('|').Append(item.Id).Append('|').Append(item.StackObjectsCount);
            }

            return new Dictionary<string, string>
            {
                ["inventory"] = Digest(inventory),
                ["durability"] = Digest(durability),
                ["ammunition"] = Digest(ammunition),
                ["health"] = Digest(health),
                ["skills"] = Digest(skills)
            };
        }

        static string Digest(StringBuilder builder)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        void TrackSceneUnload(AsyncOperation operation)
        {
            if (operation == null)
                throw new InvalidOperationException("Failed to request unload of an owned physics scene");
            pendingScenes.Add(operation);
        }

        void EndJob(string reason)
        {
            if (job != null && reason.StartsWith("cancelled", StringComparison.Ordinal))
                cancellationCleanup = Stopwatch.StartNew();
            try
            {
                cleanupPending = job != null;
                job?.Dispose();
                if (originalState != null && TryMenuContext(out var activeSession, out var activeProfile, out _) &&
                    ReferenceEquals(activeSession, session) && ReferenceEquals(activeProfile, realProfile))
                {
                    var audit = Stopwatch.StartNew();
                    var finalState = Fingerprint();
                    var changed = originalState.Where(entry => entry.Value != finalState[entry.Key]).Select(entry => entry.Key).ToArray();
                    Logger.LogInfo("Isolation fields " + string.Join(", ", originalState.Keys.Select(key =>
                        key + "=" + (changed.Contains(key) ? "changed" : "unchanged"))));
                    Logger.LogInfo(FormattableString.Invariant($"Final isolation audit {audit.Elapsed.TotalMilliseconds:F2} ms."));
                    if (changed.Length == 0)
                        Logger.LogInfo("Real inventory/profile health observation unchanged. Live health was " +
                            (realHealth == null ? "unavailable." : "observed."));
                    else
                        Logger.LogError("Real inventory/profile health observation changed during the diagnostic.");
                }
                else if (originalState != null)
                {
                    Logger.LogWarning("Real-state comparison unavailable after leaving the starting session or menu.");
                }
                Logger.LogInfo("Diagnostic " + reason + ".");
            }
            catch (Exception error)
            {
                Logger.LogError(error);
            }
            finally
            {
                job = null;
                autoCancel = false;
                autoFail = false;
                originalState = null;
                realProfile = null;
                realHealth = null;
                session = null;
                adapter = null;
            }
        }

        void OnDisable()
        {
            if (job != null)
                EndJob("cancelled on disable");
            NativeMenuContext.Disable();
        }
    }

    internal sealed class DiagnosticJob : IDiagnosticJob
    {
        const string Pso = "58864a4f2459770fcc257101";
        const string Hp = "59e4d3d286f774176a36250a";
        const string Ap = "5fc382a9d724d907e2077dab";

        readonly IContactAdapter adapter;
        readonly int runCount;
        readonly Action<object> info, error;
        readonly Scenario[] scenarios;
        readonly NativeBallisticsAdapter native;
        readonly EquipmentSpec shieldFixture;
        readonly HitZone shieldZone;
        readonly System.Random seeds = new System.Random(764203);
        readonly List<double> frames = new List<double>();
        readonly List<ShotObservation> shots = new List<ShotObservation>();
        readonly Stopwatch wall = Stopwatch.StartNew();

        IBallisticsRun run;
        bool preflightPending = true;
        UnityEngine.Random.State runRandomState;
        int scenarioIndex, runIndex, shotIndex, failures;
        double maxWork;

        public bool HasFiredLiveShot => run?.Alive == true && shotIndex > 0;

        internal DiagnosticJob(NativeBallisticsAdapter adapter, int runCount, Action<object> info, Action<object> error)
        {
            this.adapter = adapter;
            native = adapter;
            this.runCount = runCount;
            this.info = info;
            this.error = error;
            var eyes = new HitZone(EBodyPart.Head, EBodyPartColliderType.Eyes);
            var crown = new HitZone(EBodyPart.Head, EBodyPartColliderType.ParietalHead);
            var chest = new HitZone(EBodyPart.Chest, EBodyPartColliderType.RibcageUp);
            var arm = new HitZone(EBodyPart.LeftArm, EBodyPartColliderType.LeftUpperArm);
            var frontPlate = new HitZone(EBodyPart.Chest, EBodyPartColliderType.RibcageUp, EArmorPlateCollider.Plate_Korund_chest);
            var helmet = new EquipmentSpec("Headwear", "5ea17ca01412a1425304d1c0", children: new[]
            {
                new EquipmentSpec("Helmet_top", "657f9a55c6679fefb3051e19"),
                new EquipmentSpec("Helmet_back", "657f9a94ada5fadd1f07a589"),
                new EquipmentSpec("mod_nvg", "5ea18c84ecf1982c7712d9a2"),
            });
            shieldZone = eyes;
            var helmetShield = new EquipmentSpec("Headwear", "5aa7e276e5b5b000171d0647", children: new[]
            {
                new EquipmentSpec("Helmet_top", "657bc06daab96fccee08be9b"),
                new EquipmentSpec("Helmet_back", "657bc0d8a1c61ee0c303632f"),
                new EquipmentSpec("Helmet_ears", "657bc107aab96fccee08be9f"),
                new EquipmentSpec("mod_equipment", "5aa7e373e5b5b000137b76f0", 25, 30, true),
            });
            shieldFixture = helmetShield;
            var softArmor = new[]
            {
                new EquipmentSpec("Soft_armor_front", "654a8b0b0337d53f9102c2ae"),
                new EquipmentSpec("Soft_armor_back", "654a8976f414fcea4004d78b"),
                new EquipmentSpec("Soft_armor_left", "654a8b3df414fcea4004d78f"),
                new EquipmentSpec("soft_armor_right", "654a8b80f414fcea4004d797"),
                new EquipmentSpec("Collar", "654a8ae00337d53f9102c2aa"),
                new EquipmentSpec("Groin", "654a8bc5f414fcea4004d79b")
            };
            const string carrierTemplate = "5c0e51be86f774598e797894";
            var carrierWithoutPlate = new EquipmentSpec("ArmorVest", carrierTemplate, children: softArmor);
            var carrier = new EquipmentSpec("ArmorVest", carrierTemplate, children: softArmor
                .Concat(new[] { new EquipmentSpec("Front_plate", "656f603f94b480b8a500c0d6") }).ToArray());
            var mask = new EquipmentSpec("FaceCover", "5b432b2f5acfc4771e1c6622");

            scenarios = new[]
            {
                new Scenario("unarmored chest and early death", chest, new[] { Pso, Pso, Pso }, 0, CheckChest),
                new Scenario("destroyed arm and immediate redistribution", arm, new[] { Hp, Hp }, 0, CheckArm),
                new Scenario("uncovered eyes with layered helmet", eyes, new[] { Ap }, 0, CheckLethal, helmet),
                new Scenario("overlapping crown protection, high penetration", crown, new[] { Ap }, 2, CheckBothLayers, helmet),
                new Scenario("overlapping crown protection, stopped projectile", crown, new[] { Pso }, 2, CheckStoppedOuterLayer, helmet),
                new Scenario("shield covers eyes, repair-reduced durability", eyes, new[] { Pso, Pso }, 1, CheckShield, helmetShield),
                new Scenario("integrated soft armor covers chest", chest, new[] { Pso }, 1,
                    shot => DurabilityLossCount(shot[0]) == 1 && shot[0].HealthLoss > 0, carrierWithoutPlate),
                new Scenario("armored mask covers eyes", eyes, new[] { Ap }, 1,
                    shot => DurabilityLossCount(shot[0]) == 1 && !shot[0].Alive, mask),
                new Scenario("replaceable plate stops projectile", frontPlate, new[] { Pso }, 1, CheckPlate, carrier),
                new Scenario("multi-projectile cartridge is rejected explicitly", chest, new[] { "560d5e524bdc2d25448b4571" }, 0,
                    _ => true) { Unsupported = "Contact fixture requires one projectile" },
                new Scenario("penetrated plate requires native continuation", frontPlate, new[] { Ap }, 1,
                    _ => true, carrier) { Unsupported = "Projectile passed the plate" }
            };
        }

        public bool Advance(double budgetMilliseconds, double frameDelta)
        {
            var frame = Stopwatch.StartNew();
            frames.Add(frameDelta);
            if (preflightPending)
            {
                preflightPending = false;
                VerifyEquipmentSnapshot();
                maxWork = frame.Elapsed.TotalMilliseconds;
                return false;
            }
            do
            {
                AdvanceStep();
            }
            while (scenarioIndex < scenarios.Length && frame.Elapsed.TotalMilliseconds < budgetMilliseconds);
            maxWork = Math.Max(maxWork, frame.Elapsed.TotalMilliseconds);
            if (scenarioIndex != scenarios.Length)
                return false;

            var sortedFrames = frames.OrderBy(delta => delta).ToArray();
            info(FormattableString.Invariant($"Phase 1 assertions finished with {failures} failures across {scenarioIndex} scenarios. Wall {wall.Elapsed.TotalMilliseconds:F1} ms, frames {frames.Count}, max synchronous work {maxWork:F2} ms, p95 frame interval {sortedFrames[(int)Math.Ceiling(sortedFrames.Length * 0.95) - 1]:F2} ms."));
            return true;
        }

        void VerifyEquipmentSnapshot()
        {
            var gameRandom = UnityEngine.Random.state;
            try
            {
                using (var source = new NativeRun(native, shieldZone, new[] { shieldFixture }, seeds.Next()))
                {
                    float sourceHeadBefore = source.Health(EBodyPart.Head);
                    EquipmentSpec snapshot = source.CaptureEquipment(EquipmentSlot.Headwear);
                    using (var clone = new NativeRun(native, shieldZone, new[] { snapshot }, seeds.Next()))
                    {
                        Require(source.OwnsArmor && clone.OwnsArmor && !source.SharesEquipmentWith(clone),
                            "Source and copied equipment must have distinct ownership, IDs, and repairable components");
                        ShotObservation shot = clone.Fire(Pso);
                        Require(DurabilityLossCount(shot) == 1, "The reconstructed shield must take native durability damage");
                        EquipmentSpec originalShield = source.CaptureEquipment(EquipmentSlot.Headwear).Children
                            .Single(child => child.Slot == "mod_equipment");
                        Require(originalShield.Durability == 25f && originalShield.MaxDurability == 30f
                            && originalShield.Toggle == true && source.Health(EBodyPart.Head) == sourceHeadBefore,
                            "Firing on the clone must leave the attached shield and source health unchanged");
                    }
                }
                info("Equipment snapshot probe preserved attachments, source durability, maximum durability, toggle, and health.");
            }
            catch (Exception failed)
            {
                failures++;
                error("Equipment snapshot probe failed. " + failed);
            }
            finally
            {
                UnityEngine.Random.state = gameRandom;
            }
        }

        void AdvanceStep()
        {
            Scenario scenario = scenarios[scenarioIndex];
            var gameRandom = UnityEngine.Random.state;
            try
            {
                if (run == null)
                {
                    int seed = seeds.Next();
                    UnityEngine.Random.InitState(seed);
                    run = adapter.Open(scenario.Zone, scenario.Equipment, seed);
                    Require(NativeBallisticsAdapter.Parts.All(part => run.Health(part) > 0 && !run.Destroyed(part)) && run.Alive,
                        "Fresh run must begin alive and undamaged");
                    Require(run.OwnsArmor, "Armor escaped isolated ownership");
                    return;
                }

                UnityEngine.Random.state = runRandomState;
                ShotObservation shot = run.Fire(scenario.Cartridges[shotIndex++]);
                Require(shot.Matching.Length == scenario.ExpectedLayers, "Unexpected number of matching armor components");
                shots.Add(shot);

                if (run.Alive && shotIndex < scenario.Cartridges.Length)
                    return;
                Require(scenario.Unsupported == null, "Expected unsupported path was accepted");
                Require(scenario.Verify(shots), "Native outcome did not satisfy " + scenario.Name);
                foreach (ShotObservation result in shots)
                    info(Format(scenario, result, shots.IndexOf(result) + 1));
                FinishRun();
            }
            catch (NotSupportedException unsupported) when (scenario.Unsupported != null && unsupported.Message.StartsWith(scenario.Unsupported, StringComparison.Ordinal))
            {
                info(scenario.Name + " verified unsupported path on run " + (runIndex + 1));
                FinishRun();
            }
            catch (Exception failed)
            {
                failures++;
                error(scenario.Name + " run " + (runIndex + 1) + " failed. " + failed);
                // Continue with the next scenario to report independent failures.
                runIndex = runCount - 1;
                FinishRun();
            }
            finally
            {
                runRandomState = UnityEngine.Random.state;
                UnityEngine.Random.state = gameRandom;
            }
        }

        string Format(Scenario scenario, ShotObservation shot, int index)
        {
            return FormattableString.Invariant($"{scenario.Name} run {runIndex + 1} shot {index} ammo {scenario.Cartridges[index - 1]} loaded damage {shot.AmmoDamage} pen {shot.Penetration:F2} stopped {shot.Stopped} contact HP {shot.ContactDamage:F2} applied HP {shot.HealthLoss:F2} alive {shot.Alive} destroyed [{string.Join(",", shot.Destroyed)}] health [{Figures(shot.BodyHealth)}] matching [{string.Join(",", shot.Matching)}] armor [{string.Join(",", shot.Armor.Select(FormatArmor))}]");
        }

        static string FormatArmor(ArmorObservation armor)
        {
            return FormattableString.Invariant($"{armor.Template} class {armor.ArmorClass} {armor.Before:F2}->{armor.After:F2} (max {armor.Max:F2}, original {armor.OriginalMax:F2})");
        }

        static string Figures(IEnumerable<float> values)
        {
            return string.Join(",", values.Select(value => value.ToString("F2", CultureInfo.InvariantCulture)));
        }

        void FinishRun()
        {
            Dispose();
            shots.Clear();
            shotIndex = 0;
            if (++runIndex < runCount)
                return;
            scenarioIndex++;
            runIndex = 0;
        }

        public void Dispose()
        {
            run?.Dispose();
            run = null;
        }

        static void Require(bool expected, string message)
        {
            if (!expected)
                throw new InvalidOperationException(message);
        }

        static int DurabilityLossCount(ShotObservation shot)
        {
            return shot.Armor.Count(component => component.Before > component.After);
        }

        static bool CheckChest(IReadOnlyList<ShotObservation> shots)
        {
            return shots.Count == 2 && shots[0].Alive && CheckLethal(shots) &&
                shots.All(shot => shot.AmmoDamage == shot.ContactDamage);
        }

        static bool CheckLethal(IReadOnlyList<ShotObservation> shots)
        {
            return !shots[shots.Count - 1].Alive && shots[0].HealthLoss > 0 && DurabilityLossCount(shots[0]) == 0;
        }

        static bool CheckArm(IReadOnlyList<ShotObservation> shots)
        {
            return shots.Count == 2 && shots.All(shot => shot.Alive && shot.Destroyed.Contains(EBodyPart.LeftArm)) &&
                shots[0].HealthLoss > 60 && shots[1].HealthLoss > 0 &&
                shots[1].BodyHealth[Array.IndexOf(NativeBallisticsAdapter.Parts, EBodyPart.Chest)] <
                shots[0].BodyHealth[Array.IndexOf(NativeBallisticsAdapter.Parts, EBodyPart.Chest)];
        }

        static bool CheckBothLayers(IReadOnlyList<ShotObservation> shots)
        {
            return !shots[0].Stopped && DurabilityLossCount(shots[0]) == 2 && shots[0].HealthLoss > 0;
        }

        static bool CheckStoppedOuterLayer(IReadOnlyList<ShotObservation> shots)
        {
            return shots[0].Stopped && DurabilityLossCount(shots[0]) == 1 && shots[0].Alive;
        }

        static bool CheckShield(IReadOnlyList<ShotObservation> shots)
        {
            return shots.Count == 2 && shots[0].Armor.Any(component => component.Before == 25f && component.Max == 30f
                && component.OriginalMax >= component.Max)
                && shots[0].Armor.Select(component => component.After).SequenceEqual(shots[1].Armor.Select(component => component.Before))
                && shots.All(shot => shot.Stopped && DurabilityLossCount(shot) == 1 && shot.HealthLoss > 0 && shot.Alive);
        }

        static bool CheckPlate(IReadOnlyList<ShotObservation> shots)
        {
            return shots[0].Stopped && DurabilityLossCount(shots[0]) == 1 && shots[0].HealthLoss > 0 && shots[0].Alive;
        }

        sealed class Scenario
        {
            internal readonly string Name;
            internal readonly HitZone Zone;
            internal readonly string[] Cartridges;
            internal readonly int ExpectedLayers;
            internal readonly Func<IReadOnlyList<ShotObservation>, bool> Verify;
            internal readonly EquipmentSpec[] Equipment;
            internal string Unsupported;

            internal Scenario(string name, HitZone zone, string[] cartridges, int expectedLayers,
                Func<IReadOnlyList<ShotObservation>, bool> verify, params EquipmentSpec[] equipment)
            {
                Name = name;
                Zone = zone;
                Cartridges = cartridges;
                ExpectedLayers = expectedLayers;
                Verify = verify;
                Equipment = equipment;
            }
        }
    }
}
