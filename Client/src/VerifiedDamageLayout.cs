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
    // Health patches execute on the owned controller. Keep the specific isolation
    // accommodations for known external injury and diagnostic registries.
    internal readonly struct VerifiedDamageLayout
    {
        const string RuptureOwner = "com.rootdarkarchon.rupture.impacts";
        const string OrbitOwner = "orbit.ghost-death.diagnostics";
        const string OrbitProbeOwner = "DormantDamageProbePatch";
        static readonly MethodInfo Apply = AccessTools.DeclaredMethod(typeof(ActiveHealthController), "ApplyDamage",
            new[] { typeof(EBodyPart), typeof(float), typeof(DamageInfo) });
        static readonly MethodInfo Kill = AccessTools.DeclaredMethod(typeof(ActiveHealthController), "Kill",
            new[] { typeof(EDamageType) });
        static readonly FieldInfo HealthOwner = AccessTools.DeclaredField(typeof(ActiveHealthController), "Player");

        readonly bool rupture;
        readonly MethodInfo orbitMethod;
        readonly FieldInfo orbitPerfField, orbitDormantField;

        VerifiedDamageLayout(bool rupture, MethodInfo orbitMethod, FieldInfo orbitPerfField, FieldInfo orbitDormantField)
        {
            this.rupture = rupture;
            this.orbitMethod = orbitMethod;
            this.orbitPerfField = orbitPerfField;
            this.orbitDormantField = orbitDormantField;
        }

        internal static VerifiedDamageLayout Read()
        {
            if (Apply == null || Apply.ReturnType != typeof(float) || Apply.Module.ModuleVersionId != EftBindings.VerifiedModule ||
                Kill == null || Kill.ReturnType != typeof(void) || Kill.Module.ModuleVersionId != EftBindings.VerifiedModule)
                throw new NotSupportedException("Unverified native health or death signature");
            var patches = Harmony.GetPatchInfo(Apply);
            bool rupture = patches?.Owners.Contains(RuptureOwner) == true;
            var applyOrbit = OrbitAssemblies(patches);
            var killOrbit = OrbitAssemblies(Harmony.GetPatchInfo(Kill));
            var orbit = applyOrbit.Concat(killOrbit).Distinct().ToArray();
            var orbitMethod = applyOrbit.Length == 0 ? Kill : Apply;
            FieldInfo perf = null, dormant = null;
            if (orbit.Length != 0)
            {
                if (orbit.Length == 1)
                {
                    var plugin = orbit[0].GetType("Orbit.Plugin");
                    var system = orbit[0].GetType("Orbit.Systems.DormancySystem");
                    if (plugin != null) perf = AccessTools.DeclaredField(plugin, "PerfLogging");
                    if (system != null) dormant = AccessTools.DeclaredField(system, "DormantProfileIds");
                }
                if (perf?.FieldType != typeof(ConfigEntry<bool>) || !perf.IsStatic ||
                    dormant?.FieldType != typeof(HashSet<string>) || !dormant.IsStatic)
                    throw EffectiveNativeLayout.Unsupported(orbitMethod, "Could not establish isolation from the ORBIT diagnostic registry");
            }
            var result = new VerifiedDamageLayout(rupture, orbitMethod, perf, dormant);
            result.RequireOrbitDiagnosticsIdle();
            return result;
        }

        static Assembly[] OrbitAssemblies(Patches patches) => patches == null ? Array.Empty<Assembly>() :
            patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers)
                .Where(patch => patch.owner == OrbitOwner || patch.owner == OrbitProbeOwner)
                .Select(patch => patch.PatchMethod.Module.Assembly).Distinct().ToArray();

        internal void VerifyTarget(DiagnosticTarget target)
        {
            if (target == null || target.GetType() != typeof(DiagnosticTarget) || target.IsYourPlayer || target.IsAI ||
                target.gameObject.activeInHierarchy || target.LocalInventory == null ||
                !ReferenceEquals(target.InventoryController, target.LocalInventory) ||
                target.HealthController?.GetType() != typeof(PlayerHealthController) ||
                HealthOwner?.FieldType != typeof(Player) || HealthOwner.Module.ModuleVersionId != EftBindings.VerifiedModule ||
                !ReferenceEquals(HealthOwner.GetValue(target.HealthController), target))
                throw new InvalidOperationException("The private native health controller must belong to its inactive non-AI target");

            if (orbitDormantField != null && (!(orbitDormantField.GetValue(null) is HashSet<string> dormant) ||
                string.IsNullOrEmpty(target.ProfileId) || dormant.Contains(target.ProfileId)))
                throw EffectiveNativeLayout.Unsupported(orbitMethod, "ORBIT could not verify that this detached target is outside its dormant registry");
        }

        internal float ApplyContact(DiagnosticTarget target, ActiveHealthController health, EBodyPart part, DamageInfo damage)
        {
            RequireOrbitDiagnosticsIdle();
            VerifyTarget(target);
            if (!ReferenceEquals(health, target.HealthController))
                throw new InvalidOperationException("Native damage requires the owned health controller");
            if (!rupture)
                return health.ApplyDamage(part, damage.Damage, damage);

            // Rupture's RecordDamage reads Player.HealthController before entering its
            // global injury registry. Hide only the detached player's back-reference
            // during the synchronous damage call, retaining ActiveHealthController.Player.
            if (damage.DamageType != EDamageType.Bullet)
                throw new InvalidOperationException("The isolated Rupture contact requires owned native bullet damage");
            target.SetHealth(null);
            try { return health.ApplyDamage(part, damage.Damage, damage); }
            finally { target.SetHealth(health); }
        }

        void RequireOrbitDiagnosticsIdle()
        {
            if (orbitPerfField == null) return;
            if (!(orbitPerfField.GetValue(null) is ConfigEntry<bool> setting) || setting.Value)
                throw EffectiveNativeLayout.Unsupported(orbitMethod, "ORBIT Performance logging must be off for isolated flight");
        }
    }
}
