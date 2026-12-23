using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using EFT.AssetsManager;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class ReferenceSlotOwnership : IDisposable
    {
        const string PatchId = "com.acksberg.ammograph.reference-target-slot";
        static readonly HashSet<ReferenceSlotOwnership> Active = new HashSet<ReferenceSlotOwnership>();
        static readonly FieldInfo BodyField = AccessTools.Field(typeof(PlayerBody.SlotView), "_playerBody");
        static readonly FieldInfo ModelField = AccessTools.Field(typeof(PlayerBody.SlotView), "_model");
        static readonly MethodInfo Create = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.CreateAndParent), new[] { typeof(PlayerBody), typeof(GameObject) });
        static readonly MethodInfo LoadSlot = AccessTools.Method(typeof(PlayerBody.SlotView), "CreateItemAsync", new[] { typeof(Item) });
        static readonly MethodInfo Destroy = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.DestroyCurrentModel), Type.EmptyTypes);
        readonly Dictionary<PlayerBody.SlotView, GameObject> checkedOut = new Dictionary<PlayerBody.SlotView, GameObject>();
        readonly PlayerModelLoader loader;
        readonly bool measure;
        Exception failure;
        bool retiring;
        static bool recoveryReady;

        internal int UnpublishedReturns { get; private set; }
        internal int CompletedReturns { get; private set; }
        internal int Checkouts { get; private set; }
        internal int Returns { get; private set; }

        internal ReferenceSlotOwnership(PlayerModelLoader loader, bool measure = false)
        {
            this.loader = loader;
            this.measure = measure;
            if (BodyField?.FieldType != typeof(PlayerBody) || ModelField?.FieldType != typeof(GameObject) ||
                !Verified(Create) || !Verified(Destroy) || LoadSlot?.Module.ModuleVersionId != EftBindings.VerifiedModule)
                throw new NotSupportedException("The native reference slot signatures are unavailable");
            if (Active.Count == 0)
            {
                var harmony = new Harmony(PatchId);
                try
                {
                    harmony.Patch(Create, prefix: Boundary(Create, nameof(BeginHandoff), true),
                        finalizer: Boundary(Create, nameof(EndHandoff), false));
                    harmony.Patch(Destroy, prefix: Boundary(Destroy, nameof(BeginReturn), true),
                        finalizer: Boundary(Destroy, nameof(EndReturn), false));
                }
                catch
                {
                    harmony.UnpatchSelf();
                    throw;
                }
            }
            Active.Add(this);
        }

        static bool Verified(MethodInfo method) => method?.Module.ModuleVersionId == EftBindings.VerifiedModule &&
            method.ReturnType == typeof(void);

        static HarmonyMethod Boundary(MethodInfo original, string name, bool before)
        {
            var owners = Harmony.GetPatchInfo(original)?.Owners.Where(owner => owner != PatchId).ToArray() ?? Array.Empty<string>();
            var method = new HarmonyMethod(AccessTools.Method(typeof(ReferenceSlotOwnership), name));
            method.priority = before ? Priority.First : Priority.Last;
            if (before) method.before = owners;
            else method.after = owners;
            return method;
        }

        static ReferenceSlotOwnership FindOwner(PlayerBody body)
        {
            if (body != null)
                foreach (var owner in Active)
                    if (ReferenceEquals(owner.loader.PlayerBody, body)) return owner;
            return null;
        }

        static bool Returned(GameObject model) => model == null || model.GetComponent<AssetPoolObject>()?.IsInPool == true;

        sealed class Observation
        {
            internal readonly ReferenceSlotOwnership Owner;
            internal readonly GameObject Model;
            internal readonly bool Pooled;
            internal Observation(ReferenceSlotOwnership owner, GameObject model)
            {
                Owner = owner;
                Model = model;
                Pooled = model != null && model.GetComponent<AssetPoolObject>() != null;
            }
        }

        static void BeginHandoff(PlayerBody.SlotView __instance, PlayerBody __0, GameObject __1, out Observation __state)
        {
            __state = null;
            var owner = FindOwner(__0);
            if (owner == null || !ReferenceEquals(BodyField.GetValue(__instance), __0)) return;
            if (__1 == null || Returned(__1))
                throw owner.Failed("CreateAndParent received no checked-out model", Create);
            var previousBody = __1.GetComponentInParent<PlayerBody>(true);
            if (previousBody != null && !ReferenceEquals(previousBody, __0) ||
                owner.checkedOut.Any(pair => pair.Key != __instance && ReferenceEquals(pair.Value, __1)))
                throw owner.Failed("CreateAndParent received a model attached to another body or slot", Create);
            if (owner.checkedOut.TryGetValue(__instance, out var previous))
            {
                if (!ReferenceEquals(previous, __1))
                    throw owner.Failed("CreateAndParent attempted to replace an outstanding checkout", Create);
            }
            else
            {
                owner.checkedOut.Add(__instance, __1);
                if (owner.measure && __1.GetComponent<AssetPoolObject>() != null) owner.Checkouts++;
            }
            __state = new Observation(owner, __1);
        }

        static Exception EndHandoff(PlayerBody.SlotView __instance, Observation __state, Exception __exception)
        {
            if (__state == null) return __exception;
            var owner = __state.Owner;
            var model = __state.Model;
            bool published = ReferenceEquals(__instance.Model, model);
            if (__exception == null && published && !Returned(model) &&
                model.transform.IsChildOf(owner.loader.PlayerBody.transform)) return null;
            var error = owner.Failed("CreateAndParent did not publish the owned model under its reference body", Create, __exception);
            // An unpublished checkout is still ours. A foreign replacement is never returned here.
            if (!published)
            {
                try
                {
                    owner.ReturnUnpublished(__instance, model, __state.Pooled);
                }
                catch (Exception cleanup) { return new AggregateException(error, cleanup); }
            }
            return error;
        }

        void ReturnUnpublished(PlayerBody.SlotView slot, GameObject model, bool pooled)
        {
            if (!Returned(model)) AssetPoolObject.ReturnToPool(model, true);
            if (!Returned(model)) throw Failed("The unpublished checkout did not return to its pool", Destroy);
            checkedOut.Remove(slot);
            UnpublishedReturns++;
            if (measure && pooled) Returns++;
        }

        static void BeginReturn(PlayerBody.SlotView __instance, out Observation __state)
        {
            __state = null;
            var owner = FindOwner((PlayerBody)BodyField.GetValue(__instance));
            if (owner == null) return;
            owner.checkedOut.TryGetValue(__instance, out var model);
            if (!ReferenceEquals(__instance.Model, model) && !ReferenceEquals(__instance.Model, null))
                throw owner.Failed("DestroyCurrentModel received a model outside its checkout ledger", Destroy);
            __state = new Observation(owner, model);
        }

        static Exception EndReturn(PlayerBody.SlotView __instance, Observation __state, Exception __exception)
        {
            if (__state == null) return __exception;
            var owner = __state.Owner;
            var model = __state.Model;
            bool pooled = __state.Pooled;
            if (__exception == null && Returned(model) && ReferenceEquals(__instance.Model, null))
            {
                owner.RecordReturn(__instance, pooled);
                return null;
            }
            var error = owner.Failed("DestroyCurrentModel did not complete the owned model return", Destroy, __exception);
            try
            {
                // Recover the native teardown only for this owned slot. In particular,
                // never return an object twice when a foreign postfix threw after the return.
                if (!ReferenceEquals(__instance.Model, null) && !ReferenceEquals(__instance.Model, model))
                    return error;
                if (Returned(model)) ModelField.SetValue(__instance, null);
                else if (ReferenceEquals(__instance.Model, null)) ModelField.SetValue(__instance, model);
                RecoverNativeReturn(__instance);
                if (!Returned(model) || !ReferenceEquals(__instance.Model, null)) return error;
                owner.CompletedReturns++;
                owner.RecordReturn(__instance, pooled);
                // A failed operation is reported even when teardown was recovered. During
                // retirement allow native Dispose to finish its subscriptions and other slots.
                return owner.retiring ? null : error;
            }
            catch (Exception cleanup) { return new AggregateException(error, cleanup); }
        }

        static void RecoverNativeReturn(PlayerBody.SlotView slot)
        {
            if (!recoveryReady)
            {
                new Harmony(PatchId).CreateReversePatcher(Destroy,
                    new HarmonyMethod(AccessTools.Method(typeof(ReferenceSlotOwnership), nameof(OriginalReturn))))
                    .Patch(HarmonyReversePatchType.Original);
                recoveryReady = true;
            }
            OriginalReturn(slot);
        }

        // The reverse patch targets this addon-owned recovery stub only. It never removes
        // or replaces a foreign patch on the actual native method.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void OriginalReturn(PlayerBody.SlotView slot) => throw new InvalidOperationException("Native recovery is unavailable");

        void RecordReturn(PlayerBody.SlotView slot, bool pooled)
        {
            if (checkedOut.Remove(slot) && measure && pooled) Returns++;
        }

        Exception Failed(string message, MethodInfo native, Exception inner = null)
        {
            var patches = Harmony.GetPatchInfo(native);
            NativePatchDiagnostics.Rejected("reference-slot", native, patches);
            string owners = string.Join(", ", patches?.Owners.Where(owner => owner != PatchId).Take(8) ?? Array.Empty<string>());
            var error = new InvalidOperationException("Reference equipment · " + message +
                (inner == null ? "" : " · " + inner.Message) +
                (owners.Length == 0 ? "" : " · Installed patches: " + owners), inner);
            if (failure == null) failure = error;
            return error;
        }

        internal void RequireHealthy()
        {
            if (failure != null) throw failure;
        }

        internal void RequireEquipment(IEnumerable<EquipmentSpec> expected)
        {
            RequireHealthy();
            // Some factory patches replace the entire asynchronous slot load. A task
            // completing without a handoff must not silently omit configured protection.
            var requested = expected.ToArray();
            if (loader.PlayerBody == null)
                throw Failed("The detached body is unavailable after equipment loading", Create);
            foreach (var spec in requested)
            {
                var slot = loader.PlayerBody.SlotViews.GetByKey((EquipmentSlot)Enum.Parse(typeof(EquipmentSlot), spec.Slot));
                if (slot == null || !checkedOut.TryGetValue(slot, out var model) || Returned(model) ||
                    !ReferenceEquals(slot.Model, model) || !model.transform.IsChildOf(loader.PlayerBody.transform))
                    throw Failed("CreateItemAsync completed without an owned model for " + spec.Slot, LoadSlot);
            }
            if (checkedOut.Count != requested.Length)
                throw Failed("The model checkout ledger differs from the configured equipment", Create);
        }

        internal void BeginCleanup() => retiring = true;

        internal void RequireRetired()
        {
            if (checkedOut.Count != 0) throw new InvalidOperationException("Reference equipment still owns checked-out models");
            RequireHealthy();
        }

        public void Dispose()
        {
            if (Active.Remove(this) && Active.Count == 0) new Harmony(PatchId).UnpatchSelf();
        }
    }
}
