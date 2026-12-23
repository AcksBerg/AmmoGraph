using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Diz.DependencyManager;
using Diz.Resources;
using EFT;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceModelLoad
    {
        const string PatchId = "com.acksberg.ammograph.reference-target-lease";
        static readonly Type BundleToken = typeof(DependencyGraph<IEasyBundle>.Token);
        static readonly MethodInfo RetainBundles = AccessTools.Method(typeof(EasyAssetsExtensions), "Retain",
            new[] { typeof(IEasyAssets), typeof(IEnumerable<string>), typeof(IProgress<float>), typeof(CancellationToken) });
        static readonly MethodInfo LoadBundles = AccessTools.Method(typeof(EasyAssetsExtensions), "LoadBundles",
            new[] { typeof(DependencyGraph<IEasyBundle>.Token) });
        static readonly FieldInfo AssignedToken = AccessTools.Field(typeof(PlayerModelLoader), "_bundles");
        [ThreadStatic] static ReferenceModelLoad starting;

        readonly PlayerVisualRepresentation visual;
        DependencyGraph<IEasyBundle>.Token retained;
        readonly PlayerModelLoader loader;
        readonly bool measure;
        readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        TaskCompletionSource<bool> bundleHandoff;
        Task nativeBundles, loading, closing;
        bool cleared, quitting;
        ReferenceSlotOwnership slotsOwned;
        ReferencePoseRegistration registration;

        internal int Acquired { get; private set; }
        internal int ReleasedBeforeTransfer { get; private set; }
        internal int NativeReleasesBeforeTransfer { get; private set; }
        internal bool Transferred { get; private set; }
        internal int RecoveredSlotCheckouts => slotsOwned?.UnpublishedReturns ?? 0;
        internal int RecoveredSlotReturns => slotsOwned?.CompletedReturns ?? 0;

        internal int SlotCheckouts => slotsOwned?.Checkouts ?? 0;
        internal int SlotReturns => slotsOwned?.Returns ?? 0;
        internal int DependencyLeases => !cleared && (retained != null || Transferred) ? 1 : 0;

        internal ReferenceModelLoad(PlayerModelLoader loader, PlayerVisualRepresentation visual, bool measure = false)
        {
            this.loader = loader;
            this.visual = visual;
            this.measure = measure;
        }

        internal Task Load(Transform host, int layer)
        {
            if (loading != null || closing != null || quitting)
                throw new InvalidOperationException("This reference model load has already started or closed");
            loading = LoadCore(host, layer);
            return loading;
        }

        async Task LoadCore(Transform host, int layer)
        {
            NativeMenuContext.RequireMainThread();
            if (starting != null || Acquired != 0 || loader.ModelPlayerPoser != null || AssignedToken?.GetValue(loader) != null)
                throw new InvalidOperationException("Reference model load requires a fresh native loader");
            var moveNext = VerifyBoundary();
            slotsOwned = new ReferenceSlotOwnership(loader, measure);
            registration = new ReferencePoseRegistration(loader);
            var harmony = new Harmony(PatchId);
            try
            {
                Task pending;
                try
                {
                    harmony.Patch(moveNext, transpiler: new HarmonyMethod(AccessTools.Method(typeof(ReferenceModelLoad), nameof(TrackBoundary))));
                    starting = this;
                    pending = loader.Load(visual, null, 0, ThirdPersonCustomizationFilter.Default, null,
                        shutdown.Token, Vector3.zero, host, layer, false, enableBottomShadow: false);
                }
                finally
                {
                    starting = null;
                    harmony.UnpatchSelf();
                }
                if (bundleHandoff != null) _ = ForwardBundleResult(nativeBundles, bundleHandoff);
                await pending;
                if (shutdown.IsCancellationRequested || quitting) return;
                slotsOwned.RequireHealthy();
                if (retained == null || !ReferenceEquals(AssignedToken.GetValue(loader), retained))
                    throw new InvalidOperationException("The native loader did not accept the tracked reference-model lease");
            }
            finally
            {
                if (retained != null)
                {
                    var token = retained;
                    retained = null;
                    Transferred = ReferenceEquals(AssignedToken.GetValue(loader), token);
                    if (!Transferred) ReleaseUnassigned(token);
                }
            }
        }

        internal void RequireEquipment(IEnumerable<EquipmentSpec> expected) => slotsOwned.RequireEquipment(expected);

        internal void Show(GameObject host)
        {
            slotsOwned.RequireHealthy();
            registration.Show(host);
        }

        static async Task ForwardBundleResult(Task native, TaskCompletionSource<bool> handoff)
        {
            try { await native; handoff.TrySetResult(true); }
            catch (Exception failure) { handoff.TrySetException(failure); }
        }

        internal void RequestCancellation()
        {
            NativeMenuContext.RequireMainThread();
            if (!cleared && !quitting && !shutdown.IsCancellationRequested)
                shutdown.Cancel();
        }

        internal bool RetireBeforeModelCreation()
        {
            NativeMenuContext.RequireMainThread();
            // The exact native Load checks the owner token after awaiting this handoff,
            // before assigning the lease or reading the host to create the body.
            if (cleared || !shutdown.IsCancellationRequested || bundleHandoff?.Task.IsCompleted != false ||
                retained == null || loader.ModelPlayerPoser != null || loader.PlayerBody != null ||
                AssignedToken.GetValue(loader) != null)
                return false;

            slotsOwned?.Dispose();
            registration?.Dispose();
            return true;
        }

        internal Task Close()
        {
            NativeMenuContext.RequireMainThread();
            return closing ?? (closing = DrainAndClear());
        }

        async Task DrainAndClear()
        {
            try { if (loading != null) await loading; }
            catch (Exception) when (loading.IsFaulted || loading.IsCanceled) { }
            var body = loader.PlayerBody;
            if (body != null)
            {
                var pending = new List<Task>();
                foreach (var slot in body.SlotViews.GetValuesEnumerator())
                    if (slot.LoadingJob != null) pending.Add(slot.LoadingJob);
                var jobs = Task.WhenAll(pending);
                try { await jobs; }
                catch (Exception) when (jobs.IsFaulted || jobs.IsCanceled) { }
            }
            ClearOwned();
        }

        internal void Quit()
        {
            NativeMenuContext.RequireMainThread();
            if (quitting || cleared) return;
            quitting = true;
            shutdown.Cancel();
            if (retained != null)
            {
                var token = retained;
                retained = null;
                Transferred = ReferenceEquals(AssignedToken.GetValue(loader), token);
                if (!Transferred) ReleaseUnassigned(token);
            }
            ClearOwned();
        }

        void ReleaseUnassigned(DependencyGraph<IEasyBundle>.Token token)
        {
            if (NativeBundleLease.ReleaseIfRetained(token))
                ReleasedBeforeTransfer++;
            else
                NativeReleasesBeforeTransfer++;
        }

        void ClearOwned()
        {
            if (cleared) return;
            try
            {
                slotsOwned?.BeginCleanup();
                var assigned = (DependencyGraph<IEasyBundle>.Token)AssignedToken?.GetValue(loader);
                try { loader.Clear(); }
                finally { if (assigned != null) NativeBundleLease.ReleaseIfRetained(assigned); }
                if (AssignedToken?.GetValue(loader) != null || loader.PlayerBody != null || loader.ModelPlayerPoser != null)
                    throw new InvalidOperationException("The native reference loader did not clear its owned model and token references");
                cleared = true;
                slotsOwned?.RequireRetired();
            }
            finally
            {
                slotsOwned?.Dispose();
                registration?.Dispose();
                shutdown.Dispose();
            }
        }

        static MethodInfo VerifyBoundary()
        {
            var method = AccessTools.Method(AccessTools.Inner(typeof(PlayerModelLoader), "CG_LoadBundles"), "MoveNext");
            var il = method?.GetMethodBody()?.GetILAsByteArray();
            if (method?.Module.ModuleVersionId != EftBindings.VerifiedModule || AssignedToken?.FieldType != BundleToken ||
                !NativeBundleLease.CanVerify ||
                il == null || il.Length <= 0x018a || il[0x0176] != OpCodes.Call.Value || il[0x0186] != OpCodes.Call.Value ||
                !Equals(method.Module.ResolveMethod(BitConverter.ToInt32(il, 0x0177)), RetainBundles) ||
                !Equals(method.Module.ResolveMethod(BitConverter.ToInt32(il, 0x0187)), LoadBundles) ||
                !NativePatchBoundary.AllowsObservers(method, PatchId))
                throw new NotSupportedException("The native reference-model lease boundary could not be verified");
            return method;
        }

        static IEnumerable<CodeInstruction> TrackBoundary(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var codes = instructions.ToList();
            var load = codes.FindIndex(code => code.Calls(LoadBundles));
            var retain = codes.FindIndex(code => code.Calls(RetainBundles));
            var visualField = AccessTools.Field(original.DeclaringType, "playerVisual");
            if (retain < 0 || load <= retain || codes.Count(code => code.Calls(LoadBundles)) != 1 ||
                codes.Count(code => code.Calls(RetainBundles)) != 1 || visualField?.FieldType != typeof(PlayerVisualRepresentation))
                throw new NotSupportedException("Unexpected native reference-model load call sites");
            RouteOwnedCall(codes, load, visualField, nameof(LoadTracked));
            RouteOwnedCall(codes, retain, visualField, nameof(RetainTracked));
            return codes;
        }

        static void RouteOwnedCall(List<CodeInstruction> codes, int index, FieldInfo visualField, string method)
        {
            var call = codes[index];
            var first = new CodeInstruction(OpCodes.Ldarg_0);
            first.labels.AddRange(call.labels);
            first.blocks.AddRange(call.blocks);
            call.labels.Clear();
            call.blocks.Clear();
            codes.InsertRange(index, new[] { first, new CodeInstruction(OpCodes.Ldfld, visualField) });
            call.operand = AccessTools.Method(typeof(ReferenceModelLoad), method);
        }

        static DependencyGraph<IEasyBundle>.Token RetainTracked(IEasyAssets assets, IEnumerable<string> paths,
            IProgress<float> progress, CancellationToken originalToken, PlayerVisualRepresentation visual)
        {
            var owner = starting;
            var token = owner != null && ReferenceEquals(owner.visual, visual) ? owner.shutdown.Token : originalToken;
            return EasyAssetsExtensions.Retain(assets, paths, progress, token);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static Task LoadTracked(DependencyGraph<IEasyBundle>.Token token, PlayerVisualRepresentation visual)
        {
            var owner = starting;
            if (owner == null || !ReferenceEquals(owner.visual, visual)) return EasyAssetsExtensions.LoadBundles(token);
            if (owner.retained != null)
                throw new InvalidOperationException("A reference model retained multiple dependency tokens");
            owner.retained = token ?? throw new InvalidOperationException("The native dependency graph returned no token");
            owner.Acquired++;
            // Resume the native state machine only after its temporary call-site patch is removed.
            owner.bundleHandoff = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try { owner.nativeBundles = EasyAssetsExtensions.LoadBundles(token); }
            catch (Exception failure) { owner.nativeBundles = Task.FromException(failure); }
            return owner.bundleHandoff.Task;
        }
    }
}
