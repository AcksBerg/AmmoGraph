using System;
using System.Reflection;
using Diz.DependencyManager;
using Diz.Resources;
using HarmonyLib;

namespace AmmoGraph.Client
{
    internal static class NativeBundleLease
    {
        static readonly Type Token = typeof(DependencyGraph<IEasyBundle>.Token);
        static readonly FieldInfo Released = AccessTools.DeclaredField(Token.BaseType, "_released");
        static readonly MethodInfo Release = AccessTools.DeclaredMethod(Token.BaseType, "Release");
        static readonly MethodInfo Tick = AccessTools.DeclaredMethod(Token, "vmethod_0");

        internal static bool CanVerify => Released?.FieldType == typeof(bool) && Unmodified(Release) && Unmodified(Tick);

        static bool Unmodified(MethodInfo method) => method?.Module.ModuleVersionId == EftBindings.VerifiedModule &&
            NativePatchBoundary.AllowsObservers(method);

        internal static bool ReleaseIfRetained(DependencyGraph<IEasyBundle>.Token owned)
        {
            // A graph cancellation releases the token before completing its LoadingJob.
            // A finished token can still be retained. Inspect the acquired token's release state on the Unity thread.
            if (Equals(Released.GetValue(owned), true)) return false;
            owned.Release();
            if (!Equals(Released.GetValue(owned), true))
                throw new InvalidOperationException("The native dependency token was not released");
            return true;
        }
    }
}
