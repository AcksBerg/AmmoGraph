using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.AssetsManager;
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
        readonly PlayerModelLoader loader;
        readonly bool measure;
        Exception retryableReturn;

        internal int UnpublishedReturns { get; private set; }
        internal int CompletedReturns { get; private set; }
        internal int Checkouts { get; private set; }
        internal int Returns { get; private set; }

        internal ReferenceSlotOwnership(PlayerModelLoader loader, bool measure = false)
        {
            this.loader = loader;
            this.measure = measure;
            var create = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.CreateAndParent));
            var destroy = AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.DestroyCurrentModel));
            Verify(create, destroy);
            if (Active.Count == 0)
            {
                var harmony = new Harmony(PatchId);
                try
                {
                    harmony.Patch(create, finalizer: new HarmonyMethod(AccessTools.Method(typeof(ReferenceSlotOwnership), nameof(EndHandoff))));
                    harmony.Patch(destroy, prefix: new HarmonyMethod(AccessTools.Method(typeof(ReferenceSlotOwnership), nameof(BeginReturn))),
                        finalizer: new HarmonyMethod(AccessTools.Method(typeof(ReferenceSlotOwnership), nameof(EndReturn))));
                }
                catch
                {
                    harmony.UnpatchSelf();
                    throw;
                }
            }
            Active.Add(this);
        }

        static void Verify(MethodInfo create, MethodInfo destroy)
        {
            if (BodyField?.FieldType != typeof(PlayerBody) || ModelField?.FieldType != typeof(GameObject) ||
                !OwnOnly(create) || !OwnOnly(destroy))
                throw new NotSupportedException("The native reference slot checkout and return boundaries could not be verified");
        }

        static bool OwnOnly(MethodInfo method)
        {
            if (method?.Module.ModuleVersionId != EftBindings.VerifiedModule) return false;
            var owners = Harmony.GetPatchInfo(method)?.Owners;
            if (owners == null) return true;
            foreach (string owner in owners) if (owner != PatchId) return false;
            return true;
        }

        static ReferenceSlotOwnership FindOwner(PlayerBody body)
        {
            if (body != null)
                foreach (var owner in Active)
                    if (ReferenceEquals(owner.loader.PlayerBody, body)) return owner;
            return null;
        }

        static void EndHandoff(PlayerBody.SlotView __instance, PlayerBody __0, GameObject __1, Exception __exception)
        {
            if (__1 == null) return;
            var owner = FindOwner(__0);
            if (owner == null || !ReferenceEquals(BodyField.GetValue(__instance), __0)) return;
            bool measured = owner.measure && __1.GetComponent<AssetPoolObject>() != null;
            if (measured) owner.Checkouts++;
            if (__exception == null || ReferenceEquals(__instance.Model, __1)) return;
            AssetPoolObject.ReturnToPool(__1, true);
            owner.UnpublishedReturns++;
            if (measured) owner.Returns++;
        }

        static void BeginReturn(PlayerBody.SlotView __instance, out GameObject __state)
        {
            __state = null;
            var owner = FindOwner((PlayerBody)BodyField.GetValue(__instance));
            if (owner?.measure != true) return;
            var model = __instance.Model;
            if (model != null && model.GetComponent<AssetPoolObject>() != null) __state = model;
        }

        static void EndReturn(PlayerBody.SlotView __instance, GameObject __state, Exception __exception)
        {
            if (__exception == null && ReferenceEquals(__state, null)) return;
            var owner = FindOwner((PlayerBody)BodyField.GetValue(__instance));
            if (owner == null) return;
            if (__exception == null)
            {
                if (!ReferenceEquals(__instance.Model, __state)) owner.Returns++;
                return;
            }
            var model = __instance.Model;
            if (ReferenceEquals(model, null)) return;
            if (model != null && model.GetComponent<AssetPoolObject>()?.IsInPool != true) return;
            // Return completed, but the native slot did not reach its reference clearing and unsubscribe steps.
            ModelField.SetValue(__instance, null);
            owner.retryableReturn = __exception;
            owner.CompletedReturns++;
            if (ReferenceEquals(model, __state)) owner.Returns++;
        }

        internal bool TakeRetry(Exception failure)
        {
            if (!ReferenceEquals(failure, retryableReturn)) return false;
            retryableReturn = null;
            return true;
        }

        public void Dispose()
        {
            if (Active.Remove(this) && Active.Count == 0) new Harmony(PatchId).UnpatchSelf();
        }
    }
}
