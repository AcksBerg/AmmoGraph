using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;

namespace AmmoGraph.Client
{
    internal sealed class EftBindings
    {
        internal static readonly Guid VerifiedModule = new Guid("cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7");
        const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        internal readonly MethodInfo SetTargetProfile;
        internal readonly FieldInfo MenuHealth;

        internal EftBindings()
        {
            var game = typeof(Player).Module;
            if (game.ModuleVersionId != VerifiedModule)
                throw new NotSupportedException("Unsupported SPT Assembly-CSharp MVID " + game.ModuleVersionId);
            SetTargetProfile = typeof(Player).GetProperty(nameof(Player.Profile)).GetSetMethod(true)
                ?? throw new MissingMethodException(typeof(Player).FullName, "set_Profile");
            MenuHealth = typeof(ItemUiContext).GetField("_healthController", Instance)
                ?? throw new MissingFieldException(typeof(ItemUiContext).FullName, "_healthController");
        }

        internal IEnumerable<string> PatchedMethods()
        {
            var methods = new MethodBase[] {
                typeof(ItemFactory).GetMethod(nameof(ItemFactory.CreateItem)),
                typeof(BallisticsCalculator).GetMethod(nameof(BallisticsCalculator.GetAmmoPenetrationPower)),
                typeof(Player).GetMethod(nameof(Player.SetShotStatus)),
                typeof(Player).GetMethod("ProceedDamageThroughArmor", Instance),
                typeof(Inventory).GetMethod(nameof(Inventory.GetPutOnArmorsNonAlloc)),
                typeof(ArmorComponent).GetMethod(nameof(ArmorComponent.ShotMatches)),
                typeof(CompositeArmorComponent).GetMethod(nameof(ArmorComponent.ShotMatches)),
                typeof(ArmorComponent).GetMethod(nameof(ArmorComponent.SetPenetrationStatus)),
                typeof(ArmorComponent).GetMethod(nameof(ArmorComponent.Deflects)),
                typeof(ArmorComponent).GetMethod(nameof(ArmorComponent.ApplyDamage)),
                typeof(DamageInfo).GetConstructor(new[] { typeof(EDamageType), typeof(Shot) }),
                typeof(ActiveHealthController).GetMethod(nameof(ActiveHealthController.ApplyDamage)),
                typeof(ActiveHealthController).GetMethod(nameof(ActiveHealthController.Kill))
            };
            foreach (MethodBase method in methods)
            {
                var info = Harmony.GetPatchInfo(method);
                yield return method.DeclaringType.Name + "." + method.Name + "=" +
                    (info == null ? "none" : string.Join(",", info.Owners.OrderBy(owner => owner)));
            }
        }
    }
}
