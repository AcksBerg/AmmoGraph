using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Diz.LanguageExtensions;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;

namespace AmmoGraph.Client
{
    internal static class NativeCoverageLayout
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        static readonly Type[] Match = { typeof(EBodyPartColliderType), typeof(EArmorPlateCollider) };
        static readonly MethodBase[] EquipmentConstruction =
        {
            Method(typeof(ItemFactory), "CreateItem", typeof(Item), typeof(string), typeof(string), typeof(UnparsedData)),
            Method(typeof(InventoryEquipment), "GetSlot", typeof(Slot), typeof(EquipmentSlot)),
            Method(typeof(Slot), "CheckCompatibility", typeof(bool), typeof(Item)),
            Method(typeof(ItemFilterExtension), "CheckItemFilter", typeof(bool), typeof(ItemFilter[]), typeof(Item)),
            Method(typeof(Slot), "Add", typeof(OperationResult<ContainerAddResult>), typeof(Item), typeof(bool), typeof(bool)),
            Method(typeof(Slot), "AddWithoutRestrictions", typeof(OperationResult<ContainerAddResult>), typeof(Item)),
            Method(typeof(Slot), "AddInternal", typeof(OperationResult<ContainerAddResult>), typeof(Item), typeof(bool), typeof(bool), typeof(bool)),
        };
        static readonly MethodBase[] Geometry =
        {
            Method(typeof(Inventory), "GetPutOnArmorsNonAlloc", typeof(void), typeof(List<ArmorComponent>)),
            Method(typeof(InventoryEquipmentExtension), "GetSlotsByNameNonAlloc", typeof(void), typeof(InventoryEquipment),
                typeof(IEnumerable<EquipmentSlot>), typeof(IList<Slot>)),
            Method(typeof(Inventory), "OrderLockedLast", typeof(int), typeof(ArmorComponent), typeof(ArmorComponent)),
            Method(typeof(PlayerBones), "SetArmorPlateCollidersState", typeof(void), typeof(EArmorPlateCollider)),
            Method(typeof(ArmorComponent), "ShotMatches", typeof(bool), Match),
            Method(typeof(CompositeArmorComponent), "ShotMatches", typeof(bool), Match),
            Method(typeof(ArmorComponent), "get_ArmorColliders", typeof(IEnumerable<EBodyPartColliderType>)),
            Method(typeof(ArmorComponent), "get_ArmorPlateCollidersMask", typeof(EArmorPlateCollider)),
            Method(typeof(ArmorComponent), "GetBothColliders", typeof(IEnumerable<EBodyPartColliderType>), typeof(ArmorSlot)),
            Method(typeof(ArmorComponent), "GetBothArmorPlates", typeof(EArmorPlateCollider), typeof(ArmorSlot)),
        };
        // These initialize native objects before the detached owner and scene can be
        // checked. Retain the verified construction boundary.
        static readonly MethodBase[] Initialization =
        {
            Method(typeof(BodyPartCollider), "Awake", typeof(void)),
            Method(typeof(BallisticCollider), "Awake", typeof(void)),
            typeof(Inventory).GetConstructor(Declared, null, new[] { typeof(InventoryEquipment), typeof(Stash), typeof(Stash),
                typeof(Stash), typeof(SortingTable), typeof(CompoundItem), typeof(Dictionary<EAreaType, CompoundItem>),
                typeof(Dictionary<EBoundItem, MongoID>), typeof(Dictionary<MongoID, int>), typeof(List<MongoID>),
                typeof(List<Error>), typeof(bool) }, null),
        };

        static MethodInfo Method(Type owner, string name, Type returns, params Type[] args)
        {
            var method = owner.GetMethod(name, Declared, null, args, null);
            return method?.ReturnType == returns ? method : null;
        }

        internal static void RequireCompatible()
        {
            if (EquipmentConstruction.Concat(Geometry).Concat(Initialization).Any(method => method == null || method.Module.ModuleVersionId != EftBindings.VerifiedModule))
                throw Unavailable("Geometric coverage requires verified native equipment and collider signatures");

            Assess(EquipmentConstruction.Concat(Geometry), true);
            var incompatible = Assess(Initialization, false);
            if (incompatible != null)
            {
                string owners = string.Join(", ", Harmony.GetPatchInfo(incompatible).Owners.OrderBy(value => value).Take(8));
                throw Unavailable("A patch can replace or redirect native collider or inventory initialization on " +
                    incompatible.DeclaringType.Name + "." + incompatible.Name + " [" + owners + "]");
            }
        }

        static MethodBase Assess(IEnumerable<MethodBase> methods, bool effectiveEquipment)
        {
            MethodBase incompatible = null;
            foreach (var method in methods)
            {
                var layout = Harmony.GetPatchInfo(method);
                if (layout == null || layout.Owners.Count == 0) continue;
                if (effectiveEquipment || NativePatchBoundary.AllowsObservers(method))
                    NativePatchDiagnostics.EffectiveEquipment(method, layout);
                else
                {
                    NativePatchDiagnostics.Rejected("geometry", method, layout);
                    if (incompatible == null) incompatible = method;
                }
            }
            return incompatible;
        }

        static UnsupportedBallisticsException Unavailable(string reason) =>
            new UnsupportedBallisticsException(BallisticCapability.PrefabGeometry, reason);
    }
}
