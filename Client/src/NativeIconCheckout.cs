using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using Diz.Jobs;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    // The verified factory yields with a null JobYield and checks its token after every yield.
    // Only the owning artwork entry advances this awaiter or releases it after cancellation.
    internal sealed class NativeIconCheckout : IJobAwaitable, IJobAwaiter
    {
        static readonly MethodInfo Factory = AccessTools.DeclaredMethod(typeof(ObjectsFactory), "CreateItemAsync",
            new[] { typeof(Item), typeof(ECameraType), typeof(IPlayer), typeof(bool), typeof(YieldDelegate), typeof(CancellationToken) });
        static readonly string[] FactoryEdgeNames = { "CreateItemAsync", "AssembleMods", "AttachMods" };
        static readonly MethodInfo[] FactoryEdges = FactoryEdgeNames.Select(name =>
            AccessTools.DeclaredMethod(AccessTools.Inner(typeof(ObjectsFactory), "CG_" + name), "MoveNext"))
            .Concat(new[] { Factory, AccessTools.DeclaredMethod(typeof(ObjectsFactory), "AssembleMods"),
                AccessTools.DeclaredMethod(typeof(ObjectsFactory), "AttachMods") }).ToArray();

        int parkedFrame;
        bool retired;
        Action continuation;

        internal static bool CanVerify => FactoryEdges.All(method => method?.Module.ModuleVersionId == EftBindings.VerifiedModule &&
            (Harmony.GetPatchInfo(method)?.Owners.Count ?? 0) == 0);

        internal IJobAwaitable Yield(JobYield job)
        {
            if (job != null) throw new NotSupportedException("The native icon factory supplied an unexpected yield job");
            return this;
        }

        public IJobAwaiter GetAwaiter() => this;
        public bool IsCompleted => retired;
        public void GetResult() { }

        public void OnCompleted(Action next)
        {
            if (continuation != null) throw new InvalidOperationException("The native icon checkout yielded concurrently");
            parkedFrame = Time.frameCount;
            continuation = next;
        }

        internal void Advance()
        {
            if (parkedFrame != Time.frameCount) Resume();
        }

        internal void Retire()
        {
            retired = true;
            Resume();
        }

        void Resume()
        {
            var pending = continuation;
            continuation = null;
            pending?.Invoke();
        }
    }
}
