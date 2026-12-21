using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using HarmonyLib;

namespace AmmoGraph.Client
{
    // Exact health call-site contracts. The original methods and their foreign patches
    // stay installed and execute normally.
    internal readonly struct VerifiedDamageLayout
    {
        const string RuptureOwner = "com.rootdarkarchon.rupture.impacts";
        const string RuptureHooks = "Rupture.Impacts.ImpactHooks";
        const string RuptureSeverOwner = "com.rootdarkarchon.rupture.living-sever";
        const string RuptureSeverHooks = "Rupture.Health.BotSeverHooks";
        const string OrbitOwner = "orbit.ghost-death.diagnostics";
        const string OrbitHooks = "Orbit.Helpers.GhostDeathDiagnostics";
        const string OrbitProbeOwner = "DormantDamageProbePatch";
        const string RuptureDigest = "18CF5659B9A04EC60082A38EF8D87979E767B27BDE00B23BF87127437A90AC9F";
        const string Rupture17Digest = "4C2D327E57FA70235A29558B5C40F6B266451B3685CEA20FEA86915C982B8441";
        const string OrbitDigest = "69DDB72862BAE6BDC10437908F88FD6806B01CA8E64FCD27F39C011C15562149";
        static readonly Guid RuptureModule = new Guid("1eb07fef-f843-4b39-a662-a22f00cedca7");
        static readonly Guid Rupture17Module = new Guid("88fa375c-43c2-4062-818b-3eadaf8685d3");
        static readonly Guid OrbitModule = new Guid("5c24c497-7136-4d74-8e81-a9cd6e9965dd");
        static readonly Type[] DamageArguments = { typeof(EBodyPart), typeof(float), typeof(DamageInfo) };
        static readonly MethodInfo Apply = Native("ApplyDamage", typeof(float), DamageArguments);
        static readonly MethodInfo Change = Native("ChangeHealth", typeof(void), DamageArguments);
        static readonly MethodInfo Kill = Native("Kill", typeof(void), typeof(EDamageType));
        static readonly MethodInfo Fracture = Native("DoFracture", typeof(void), typeof(EBodyPart));
        static readonly MethodInfo EffectState = Native(typeof(ActiveHealthController.Effect), "NextState", typeof(void));
        static readonly FieldInfo HealthOwner = AccessTools.DeclaredField(typeof(ActiveHealthController), "Player");
        static Assembly ruptureAssembly, orbitAssembly;
        static FieldInfo orbitPerfField, orbitDormantField;

        readonly bool rupture, orbit;

        VerifiedDamageLayout(bool rupture, bool orbit)
        {
            this.rupture = rupture;
            this.orbit = orbit;
        }

        internal static VerifiedDamageLayout Read(bool fika, Func<Patch, bool> revival)
        {
            var apply = Harmony.GetPatchInfo(Apply);
            bool rupture = apply?.Owners.Contains(RuptureOwner) == true;
            bool orbit = apply?.Owners.Contains(OrbitOwner) == true;
            Verify(Apply, apply,
                Expected(rupture, Rupture("DamagePrefix"), orbit, Orbit("Prefix", Priority.First)),
                Expected(rupture, Rupture("DamagePostfix"), orbit, OrbitProbe),
                orbit ? Orbit("Calls") : null, orbit ? Orbit("Finalizer", Priority.Last) : null);

            Verify(Change, Harmony.GetPatchInfo(Change),
                Expected(rupture, Rupture("HealPrefix")), Expected(rupture, Rupture("HealPostfix")), null, null);

            // These nested effects may be started synchronously. The verified pair
            // only suppresses effects on an already severed, registered actor.
            Verify(Fracture, Harmony.GetPatchInfo(Fracture),
                Expected(rupture, Rupture("EffectPrefix", RuptureSeverOwner, RuptureSeverHooks)),
                Array.Empty<Func<Patch, bool>>(), null, null);
            Verify(EffectState, Harmony.GetPatchInfo(EffectState),
                Expected(rupture, Rupture("BleedAddPrefix", RuptureSeverOwner, RuptureSeverHooks)),
                Array.Empty<Func<Patch, bool>>(), null, null);

            var kill = Harmony.GetPatchInfo(Kill);
            Verify(Kill, kill,
                Expected(orbit, Orbit("Prefix", Priority.First), fika && kill?.Prefixes.Any(revival) == true, revival),
                Array.Empty<Func<Patch, bool>>(), orbit ? Orbit("Calls") : null, orbit ? Orbit("Finalizer", Priority.Last) : null);

            var result = new VerifiedDamageLayout(rupture, orbit);
            result.RequireOrbitDiagnosticsIdle();
            return result;
        }

        internal void VerifyTarget(DiagnosticTarget target)
        {
            if (!rupture && !orbit) return;
            if (target == null || target.GetType() != typeof(DiagnosticTarget) || target.IsYourPlayer || target.IsAI ||
                target.gameObject.activeInHierarchy || target.HealthController?.GetType() != typeof(PlayerHealthController) ||
                HealthOwner?.FieldType != typeof(Player) || HealthOwner.Module.ModuleVersionId != EftBindings.VerifiedModule ||
                !ReferenceEquals(HealthOwner.GetValue(target.HealthController), target))
                throw new InvalidOperationException("The private native health controller must belong to its inactive non-AI target");

            if (orbit && (!(orbitDormantField?.GetValue(null) is HashSet<string> dormant) ||
                string.IsNullOrEmpty(target.ProfileId) || dormant.Contains(target.ProfileId)))
                throw EffectiveNativeLayout.Unsupported(Apply, "ORBIT could not verify that this detached target is outside its dormant registry");
        }

        internal float ApplyContact(DiagnosticTarget target, ActiveHealthController health, EBodyPart part, DamageInfo damage)
        {
            RequireOrbitDiagnosticsIdle();
            if (!rupture)
                return health.ApplyDamage(part, damage.Damage, damage);

            // Rupture's RecordDamage reads Player.HealthController before entering its
            // injury registry. Its exact build has no damage modifier on this path.
            // Retain ActiveHealthController.Player and invoke the installed method
            // on the owned controller. Only the detached player's back-reference is
            // hidden for this synchronous damage call, including native redistribution.
            VerifyTarget(target);
            if (damage.DamageType != EDamageType.Bullet || !ReferenceEquals(health, target.HealthController))
                throw new InvalidOperationException("The isolated Rupture contact requires owned native bullet damage");
            target.SetHealth(null);
            try { return health.ApplyDamage(part, damage.Damage, damage); }
            finally { target.SetHealth(health); }
        }

        void RequireOrbitDiagnosticsIdle()
        {
            if (!orbit) return;
            // With logging enabled, ORBIT counts wrapped calls even outside a ghost
            // victim scope. The simulation must not enter that global diagnostic state.
            if (!(orbitPerfField?.GetValue(null) is ConfigEntry<bool> setting) || setting.Value)
                throw EffectiveNativeLayout.Unsupported(Apply, "ORBIT Performance logging must be off for isolated flight");
        }

        static MethodInfo Native(string name, Type returns, params Type[] args) =>
            Native(typeof(ActiveHealthController), name, returns, args);

        static MethodInfo Native(Type type, string name, Type returns, params Type[] args)
        {
            var method = AccessTools.DeclaredMethod(type, name, args);
            if (method == null || method.ReturnType != returns || method.Module.ModuleVersionId != EftBindings.VerifiedModule)
                throw new NotSupportedException("Unverified named EFT health signature " + name);
            return method;
        }

        static Func<Patch, bool> Rupture(string name, string owner = RuptureOwner, string type = RuptureHooks) =>
            patch => Match(patch, owner, type, name, Priority.Normal) && VerifyRuptureAssembly(patch.PatchMethod.Module.Assembly);

        static bool VerifyRuptureAssembly(Assembly assembly)
        {
            // 1.7.0 retains the health backlink guard and adds ExplosionDamaged.
            // That path exits before actor mutation for our non-AI bullet target.
            if (assembly.ManifestModule.ModuleVersionId == Rupture17Module)
                return EffectiveNativeLayout.VerifiedAssembly(assembly, "Rupture",
                    Rupture17Module, Rupture17Digest, ref ruptureAssembly);
            return EffectiveNativeLayout.VerifiedAssembly(assembly, "Rupture",
                RuptureModule, RuptureDigest, ref ruptureAssembly);
        }

        static Func<Patch, bool> Orbit(string name, int priority = Priority.Normal) =>
            patch => Match(patch, OrbitOwner, OrbitHooks, name, priority) && VerifyOrbitAssembly(patch);

        static bool OrbitProbe(Patch patch) =>
            Match(patch, OrbitProbeOwner, "Orbit.Patches.DormantDamageProbePatch", "Postfix", Priority.Normal) &&
            VerifyOrbitAssembly(patch);

        static bool VerifyOrbitAssembly(Patch patch)
        {
            if (!EffectiveNativeLayout.VerifiedAssembly(patch.PatchMethod.Module.Assembly, "ORBIT",
                OrbitModule, OrbitDigest, ref orbitAssembly)) return false;
            if (orbitPerfField == null)
                orbitPerfField = AccessTools.DeclaredField(orbitAssembly.GetType("Orbit.Plugin"), "PerfLogging");
            if (orbitDormantField == null)
                orbitDormantField = AccessTools.DeclaredField(orbitAssembly.GetType("Orbit.Systems.DormancySystem"), "DormantProfileIds");
            return true;
        }

        static bool Match(Patch patch, string owner, string type, string name, int priority)
        {
            var body = patch.PatchMethod;
            return patch.owner == owner && patch.priority == priority && patch.before.Length == 0 &&
                patch.after.Length == 0 && body.IsStatic && body.DeclaringType?.FullName == type && body.Name == name;
        }

        static Func<Patch, bool>[] Expected(bool first, Func<Patch, bool> one,
            bool second = false, Func<Patch, bool> two = null) =>
            first ? (second ? new[] { one, two } : new[] { one }) :
            second ? new[] { two } : Array.Empty<Func<Patch, bool>>();

        static bool Exact(IReadOnlyCollection<Patch> registrations, IReadOnlyCollection<Func<Patch, bool>> expected) =>
            (registrations?.Count ?? 0) == expected.Count && expected.All(match => registrations.Count(match) == 1);

        static bool Exact(IReadOnlyCollection<Patch> registrations, Func<Patch, bool> expected) =>
            expected == null ? (registrations?.Count ?? 0) == 0 : registrations?.Count == 1 && expected(registrations.Single());

        static void Verify(MethodInfo method, Patches layout, Func<Patch, bool>[] prefixes, Func<Patch, bool>[] postfixes,
            Func<Patch, bool> transpiler, Func<Patch, bool> finalizer)
        {
            if (!Exact(layout?.Prefixes, prefixes) || !Exact(layout?.Postfixes, postfixes) ||
                !Exact(layout?.Transpilers, transpiler) || !Exact(layout?.Finalizers, finalizer))
                throw EffectiveNativeLayout.Unsupported(method);
        }
    }
}
