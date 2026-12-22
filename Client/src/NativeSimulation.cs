using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Screens;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AmmoGraph.Client
{
    public sealed partial class NativeBallisticsAdapter
    {
        const string AdapterVersion = "native-eft/0.1.5";
        static NativeHitZoneCatalog catalog;
        NativeSimulation execution;
        bool disposed;

        public NativeBallisticsAdapter() : this(ResolveBindings()) { }

        static EftBindings ResolveBindings()
        {
            NativeMenuContext.RequireMainThread();
            return new EftBindings();
        }
        public string Identity => AdapterVersion;

        public EquipmentSpec CaptureEquipment(string slot, Item item) => VirtualEquipmentBuilder.Capture(slot, item);

        public IReadOnlyList<HitZoneDescriptor> GetHitZones()
        {
            NativeMenuContext.RequireMainThread();
            if (disposed)
                throw new ObjectDisposedException(nameof(NativeBallisticsAdapter));
            if (catalog == null)
                _ = new NativeMenuContext(allowHideoutPresentation: true);
            return GetCatalog().Zones;
        }

        internal NativeHitZoneCatalog GetCatalog()
        {
            var layout = PlateOverhaulLayout.Read();
            if (catalog == null || catalog.EffectiveRevision != layout?.Revision)
                catalog = new NativeHitZoneCatalog(layout);
            return catalog;
        }
        internal int FragmentableShapes => GetCatalog().FragmentableShapes;

        public ISimulationExecution Start(SimulationRequest request, CancellationToken cancellation = default)
        {
            NativeMenuContext.RequireMainThread();
            if (disposed)
                throw new ObjectDisposedException(nameof(NativeBallisticsAdapter));
            if (execution != null && !execution.CleanupComplete)
                throw new InvalidOperationException("The previous native execution still owns resources");
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var context = new NativeMenuContext(allowHideoutPresentation: true);
            execution = new NativeSimulation(this, context, request, GetCatalog,
                "Effective EFT client templates and GlobalConfiguration; Assembly-CSharp " + EftBindings.VerifiedModule, cancellation);
            return execution;
        }

        public void Dispose()
        {
            NativeMenuContext.RequireMainThread();
            if (disposed)
                return;
            disposed = true;
            execution?.Dispose();
        }
    }

    internal sealed class NativeMenuContext
    {
        static int mainThread;
        static bool enabled;
        readonly IEftSession session;
        readonly EftScreenManager manager;
        readonly EEftScreenType screen;
        readonly InventoryScreen.InventoryScreenController hideoutCharacter;
        readonly GameWorld hideoutWorld;
        internal bool IsHideout => hideoutCharacter != null;

        internal static void RegisterMainThread() => mainThread = Thread.CurrentThread.ManagedThreadId;

        internal static void CaptureMainThread()
        {
            RegisterMainThread();
            enabled = true;
        }

        internal static void Disable()
        {
            enabled = false;
            NativeSimulation.CancelAll();
        }

        internal static void RequireMainThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != mainThread)
                throw new InvalidOperationException("The EFT adapter must be used on the registered Unity main thread");
        }

        internal NativeMenuContext(bool allowHideoutPresentation = false)
        {
            manager = EftScreenManager.Instance;
            session = ItemUiContext.Instance?.Session;
            if (!((manager as IScreenManager)?.CurrentScreenType is EEftScreenType activeScreen) || session == null)
                throw new InvalidOperationException("The native simulation requires a logged-in EFT menu");
            screen = activeScreen;
            if (allowHideoutPresentation && !CharacterAdmission.WorldFree)
            {
                hideoutCharacter = CharacterAdmission.CurrentCharacter(manager, session);
                if (hideoutCharacter != null) hideoutWorld = Singleton<GameWorld>.Instance;
            }
            if (!Valid)
                throw new InvalidOperationException(UnavailableReason);
        }

        internal string UnavailableReason => Singleton<AbstractGame>.Instantiated && Singleton<AbstractGame>.Instance is HideoutGame ||
            Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance is HideoutGameWorld
            ? "Native execution requires the same authorized Character controller and owned local Hideout context."
            : "The native simulation requires its starting out-of-raid menu and session.";

        internal bool Valid => enabled && ReferenceEquals(manager, EftScreenManager.Instance) &&
            ReferenceEquals(session, ItemUiContext.Instance?.Session) &&
            (manager as IScreenManager)?.CurrentScreenType is EEftScreenType current && current == screen && IsMenuScreen(current) &&
            (hideoutCharacter == null ? CharacterAdmission.WorldFree :
                ReferenceEquals(hideoutWorld, Singleton<GameWorld>.Instance) &&
                ReferenceEquals(hideoutCharacter, CharacterAdmission.CurrentCharacter(manager, session)));

        internal void Listen(Action<EEftScreenType> handler) => manager.OnScreenChanged += handler;
        internal void Unlisten(Action<EEftScreenType> handler) => manager.OnScreenChanged -= handler;
        internal bool OnStartingScreen(EEftScreenType candidate) => screen == candidate;

        static bool IsMenuScreen(EEftScreenType screen)
        {
            switch (screen)
            {
                case EEftScreenType.MainMenu:
                case EEftScreenType.Inventory:
                case EEftScreenType.Traders:
                case EEftScreenType.Trader:
                case EEftScreenType.FleaMarket:
                    return true;
                default:
                    return false;
            }
        }
    }

    internal sealed class NativeSimulation : ISimulationExecution
    {
        static readonly HashSet<NativeSimulation> Live = new HashSet<NativeSimulation>();
        static readonly string[] Assumptions =
        {
            "Static superior-player reference pose with enabled authored body shapes and native equipment plate masks",
            "Fixed selected zone and approach, close range, native loaded ammunition speed, no weapon or shooter",
            "Pellet count targets the configured mean with a one-root minimum. Where possible one root is selected by a straight-ray geometry precheck. Native dispersion and continuation determine actual contacts. Unselected roots are released before flight.",
            "Only immediate native damage and virtual target death are included"
        };

        readonly NativeBallisticsAdapter adapter;
        readonly NativeMenuContext context;
        readonly SimulationRequest request;
        readonly Func<NativeHitZoneCatalog> loadCatalog;
        readonly string provenance;
        string loadedInputs, inputFingerprint;
        readonly CancellationToken cancellation;
        readonly List<MagazineResult> results = new List<MagazineResult>();
        readonly List<CartridgeResult> shots = new List<CartridgeResult>();
        readonly List<AsyncOperation> sceneUnloads = new List<AsyncOperation>();
        readonly System.Random seeds;
        NativeHitZoneCatalog catalog;
        FlightHooks hooks;
        FlightMagazine run;
        AimLine? aim;
        UnityEngine.Random.State runRandom;
        int runSeed;
        bool runAttempted, advancing, screenChanged;
        SimulationStatus? terminal;
        string detail;

        public int FinishedRuns => results.Count(run => run.Status == SimulationStatus.Completed);
        public SimulationResult Result { get; private set; }
        internal bool HasLiveProjectile => run?.InFlight == true;
        internal int Leased { get; private set; }
        internal int Released { get; private set; }
        internal int DamageMaskRefreshes { get; private set; }
        internal int PeakOutstanding { get; private set; }
        internal int SceneCount { get; private set; }
        internal int SuppressedDurabilityEvents { get; private set; }
        internal Exception DiagnosticFailure { get; private set; }

        internal bool CleanupComplete
        {
            get
            {
                sceneUnloads.RemoveAll(operation => operation.isDone);
                return terminal.HasValue && sceneUnloads.Count == 0;
            }
        }

        internal NativeSimulation(NativeBallisticsAdapter adapter, NativeMenuContext context, SimulationRequest request,
            Func<NativeHitZoneCatalog> loadCatalog, string provenance, CancellationToken cancellation)
        {
            this.adapter = adapter;
            this.context = context;
            this.request = request;
            this.loadCatalog = loadCatalog;
            this.provenance = provenance;
            this.cancellation = cancellation;
            seeds = new System.Random(request.Seed);
            context.Listen(OnScreenChanged);
            Live.Add(this);
        }

        internal static void CancelAll()
        {
            foreach (var execution in Live.ToArray())
            {
                execution.screenChanged = true;
                if (!execution.advancing)
                    execution.Finish(SimulationStatus.ContextLost, "AmmoGraph.Client disabled");
            }
        }

        void OnScreenChanged(EEftScreenType screen)
        {
            if (context.OnStartingScreen(screen) && context.Valid)
                return;
            screenChanged = true;
            if (!advancing)
                Finish(SimulationStatus.ContextLost, context.UnavailableReason);
        }

        public bool Advance(double budgetMilliseconds = 2)
        {
            NativeMenuContext.RequireMainThread();
            if (double.IsNaN(budgetMilliseconds) || double.IsInfinity(budgetMilliseconds) || budgetMilliseconds < 0)
                throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
            try
            {
                advancing = true;
                var watch = Stopwatch.StartNew();
                do
                {
                    if (terminal.HasValue)
                        break;
                    if (cancellation.IsCancellationRequested || screenChanged || !context.Valid)
                    {
                        Finish(cancellation.IsCancellationRequested ? SimulationStatus.Cancelled : SimulationStatus.ContextLost,
                            cancellation.IsCancellationRequested ? "Cancellation requested" : context.UnavailableReason);
                        break;
                    }
                    sceneUnloads.RemoveAll(operation => operation.isDone);
                    if (sceneUnloads.Count != 0)
                        break;

                    var ambient = UnityEngine.Random.state;
                    try { using (RuntimeDiagnostics.Measure(DiagnosticWork.NativeFlightOperation)) Step(); }
                    finally { UnityEngine.Random.state = ambient; }
                } while (watch.Elapsed.TotalMilliseconds < budgetMilliseconds);
            }
            catch (NotSupportedException error)
            {
                Finish(SimulationStatus.Unsupported, error.Message);
            }
            catch (Exception error)
            {
                DiagnosticFailure = error;
                string detail = error.GetBaseException().Message;
                Finish(SimulationStatus.Failed, detail == error.Message ? detail : error.Message + " · " + detail);
            }
            finally { advancing = false; }

            if (!CleanupComplete)
                return false;
            PublishResult();
            return true;
        }

        void Step()
        {
            if (catalog == null)
            {
                loadedInputs = SimulationValidation.Validate(request, adapter);
                catalog = loadCatalog();
                if (request.TargetKind == TargetSelectionKind.Precise)
                    catalog.RequirePreciseTarget(request);
                else if (!catalog.Zones.Any(zone => zone.Id == request.HitZone))
                    throw new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, "Unknown native hit zone " + request.HitZone);
                return;
            }
            if (hooks == null)
            {
                hooks = new FlightHooks();
                return;
            }
            if (run == null)
            {
                runSeed = seeds.Next();
                runAttempted = true;
                UnityEngine.Random.InitState(runSeed);
                run = new FlightMagazine(adapter, request.Equipment, runSeed, TrackScene, catalog.Build,
                    AimAtTarget, true, true, pelletPercent: request.PelletHitPercent, requireCompleteEquipment: true);
                if (inputFingerprint == null)
                {
                    using (var sha = SHA256.Create())
                        inputFingerprint = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(
                            loadedInputs + JsonConvert.SerializeObject(run.InitialProtection))));
                }
                runRandom = UnityEngine.Random.state;
                return;
            }

            UnityEngine.Random.state = runRandom;
            string template = request.FiringOrder[shots.Count];
            if (!run.InFlight)
            {
                run.BeginCartridge(template);
                runRandom = UnityEngine.Random.state;
                return;
            }

            var cartridge = run.Advance();
            runRandom = UnityEngine.Random.state;
            if (cartridge == null)
                return;
            var snapshot = run.Snapshot(template, cartridge);
            if (snapshot.Roots.Count > 1 && !snapshot.Roots.Any(root => root.Disposition == ProjectileDisposition.Contact))
                throw new UnsupportedBallisticsException(BallisticCapability.MultipleProjectiles,
                    "No selected native pellet contacted the reference geometry from this aim line");
            shots.Add(snapshot);
            if (!run.Alive || shots.Count == request.FiringOrder.Count)
            {
                CloseRun();
                results.Add(new MagazineResult(results.Count + 1, runSeed, SimulationStatus.Completed, null, shots));
                runAttempted = false;
                shots.Clear();
                if (results.Count == request.RunCount)
                    Finish(SimulationStatus.Completed, null);
            }
        }

        void AimAtTarget(FlightMagazine flight)
        {
            if (request.TargetKind == TargetSelectionKind.Precise)
            {
                flight.AimPrecise(catalog, request);
                return;
            }
            if (!aim.HasValue)
                aim = catalog.Resolve(flight.PhysicsScene, flight.Colliders, request.HitZone, request.Approach);
            flight.Aim(aim.Value.Origin, aim.Value.Direction);
        }

        void TrackScene(AsyncOperation operation)
        {
            if (operation != null) sceneUnloads.Add(operation);
            SceneCount++;
        }

        void CloseRun()
        {
            var owned = run;
            run = null;
            if (owned == null)
                return;
            try { owned.Dispose(); }
            finally
            {
                Leased += owned.Leased;
                Released += owned.Released;
                DamageMaskRefreshes += owned.DamageMaskRefreshes;
                PeakOutstanding = Math.Max(PeakOutstanding, owned.ProjectileHighWater);
                SuppressedDurabilityEvents += owned.SuppressedEvents;
            }
            if (owned.Active != 0 || owned.Leased != owned.Released)
                throw new InvalidOperationException("Native projectile leases did not balance");
        }

        void Finish(SimulationStatus status, string message)
        {
            if (terminal.HasValue)
                return;
            bool incompleteRun = runAttempted;
            try { CloseRun(); }
            catch (Exception cleanup)
            {
                status = SimulationStatus.Failed;
                message = (message == null ? "" : message + " | ") + cleanup.Message;
            }
            finally
            {
                try { hooks?.Dispose(); }
                catch (Exception cleanup)
                {
                    status = SimulationStatus.Failed;
                    message = (message == null ? "" : message + " | ") + cleanup.Message;
                }
                hooks = null;
                context.Unlisten(OnScreenChanged);
                Live.Remove(this);
            }
            if (incompleteRun)
                results.Add(new MagazineResult(results.Count + 1, runSeed, status, message, shots));
            terminal = status;
            detail = message;
        }

        void PublishResult()
        {
            if (Result == null)
                Result = new SimulationResult(adapter.Identity, inputFingerprint == null ? provenance :
                    provenance + "; geometry SHA-256 " + catalog.GeometryDigest +
                    "; sampled ballistic inputs SHA-256 " + inputFingerprint, NativeHitZoneCatalog.Pose, Assumptions,
                    request, terminal.Value, detail, results, measuredImpactHealthLoss: true, measuredArmorContacts: true);
        }

        public void Dispose()
        {
            NativeMenuContext.RequireMainThread();
            Finish(SimulationStatus.Cancelled, "Execution disposed");
            if (CleanupComplete)
                PublishResult();
        }
    }

    internal static class SimulationValidation
    {
        internal static string Validate(SimulationRequest request, NativeBallisticsAdapter adapter)
        {
            if (request.FiringOrder.Count == 0 || string.IsNullOrWhiteSpace(request.HitZone) ||
                !Enum.IsDefined(typeof(ImpactApproach), request.Approach) ||
                double.IsNaN(request.PelletHitPercent) || request.PelletHitPercent < 0 || request.PelletHitPercent > 100)
                throw new NotSupportedException("A simulation needs an explicit nonempty firing order, valid zone and approach, and pellet percentage in [0,100]");
            ValidateEquipment(request.Equipment, "");
            if (!request.TargetWellFormed || !request.TargetMatchesEquipment)
                throw new NotSupportedException("The selected target no longer matches the simulation configuration");
            Magazine magazine = null;
            if (request.MagazineTemplate != null)
            {
                magazine = adapter.Create(request.MagazineTemplate) as Magazine;
                if (magazine == null || request.FiringOrder.Count > magazine.MaxCount)
                    throw new NotSupportedException("The firing order exceeds the loaded magazine capacity or has an invalid magazine template");
            }
            var rounds = new List<object>();
            foreach (string template in request.FiringOrder.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(template))
                    throw new NotSupportedException("An ammunition template ID is missing");
                var ammo = adapter.Create(template) as Ammo;
                if (ammo == null || ammo.ProjectileCount < 1 || ammo.ProjectileCount > 32 ||
                    ammo.GetItemComponent<ExplosiveAmmoComponent>() != null)
                    throw new UnsupportedBallisticsException(BallisticCapability.NativeTrajectory,
                        "Unsupported loaded ammunition template " + template);
                if (magazine != null && !magazine.CheckCompatibility(ammo))
                    throw new NotSupportedException("Loaded magazine rejects ammunition " + template);
                rounds.Add(new { template, ammo.Damage, ammo.PenetrationPower, ammo.PenetrationPowerDiviation,
                    ammo.FragmentationChance, ammo.ProjectileCount, ammo.ArmorDamagePortion, ammo.InitialSpeed });
            }
            var globals = Singleton<GlobalConfiguration>.Instance;
            return JsonConvert.SerializeObject(new
            {
                rounds,
                materials = globals.ArmorMaterials.OrderBy(entry => entry.Key).ToArray(),
                resistance = globals.Armor,
                redistribution = globals.OverDamageFactor.OrderBy(entry => entry.Key).ToArray(),
                body = globals.Health.ProfileHealthSettings.BodyPartsSettings.OrderBy(entry => entry.Key)
                    .Select(entry => new { part = entry.Key, entry.Value.ValueInfo.Maximum }).ToArray()
            });
        }

        static void ValidateEquipment(IReadOnlyList<EquipmentSpec> equipment, string parent)
        {
            var slots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var spec in equipment)
            {
                if (spec == null || string.IsNullOrWhiteSpace(spec.Template) ||
                    string.IsNullOrWhiteSpace(spec.Slot) || !slots.Add(spec.Slot))
                    throw new NotSupportedException("Equipment slots and template IDs must be present and sibling slots unique at " + parent);
                ValidateEquipment(spec.Children, parent + "/" + spec.Slot);
            }
        }
    }
}
