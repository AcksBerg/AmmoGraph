using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using EFT.Ballistics;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class ReferencePoseRegistration : IDisposable
    {
        const string PatchId = "com.acksberg.ammograph.reference-target-registration";
        static readonly HashSet<PlayerModelLoader> Owned = new HashSet<PlayerModelLoader>();
        static readonly FieldInfo SharedMap = AccessTools.Field(typeof(PlayerBones), nameof(PlayerBones.BodyPartCollidersStaticMap));
        static readonly MethodInfo MapWrite = AccessTools.PropertySetter(typeof(Dictionary<EBodyPartColliderType, EBodyPart>), "Item");
        [ThreadStatic] static bool instantiating;
        [ThreadStatic] static MenuPlayerPoser claimed;
        [ThreadStatic] static Transform activating;
        readonly PlayerModelLoader loader;

        internal ReferencePoseRegistration(PlayerModelLoader loader)
        {
            this.loader = loader;
            var create = AccessTools.Method(typeof(PlayerModelLoader), "CreatePlayerBody");
            var awake = AccessTools.Method(typeof(PlayerBones), nameof(PlayerBones.Awake));
            if (!Verified(create) || !Verified(awake))
                throw new NotSupportedException("The native reference registration boundary has foreign patches or an unknown module");
            if (Owned.Count == 0)
            {
                var native = AccessTools.Method(AccessTools.Inner(typeof(PlayerModelLoader), "CG_CreatePlayerBody"), "MoveNext");
                var bytes = native?.GetMethodBody()?.GetILAsByteArray();
                if (!Verified(native) || bytes == null || bytes.Length <= 0x23 || bytes[0x1f] != OpCodes.Call.Value ||
                    native.Module.ResolveMethod(BitConverter.ToInt32(bytes, 0x20)).Name != "InstantiateAsset")
                    throw new NotSupportedException("Unexpected native menu poser instantiation site");
                var harmony = new Harmony(PatchId);
                try
                {
                    harmony.Patch(awake, transpiler: new HarmonyMethod(AccessTools.Method(typeof(ReferencePoseRegistration), nameof(GuardMapWrite))));
                    harmony.Patch(create, prefix: new HarmonyMethod(AccessTools.Method(typeof(ReferencePoseRegistration), nameof(BeginInstantiate))),
                        finalizer: new HarmonyMethod(AccessTools.Method(typeof(ReferencePoseRegistration), nameof(EndInstantiate))));
                }
                catch { harmony.UnpatchSelf(); throw; }
            }
            Owned.Add(loader);
        }

        static bool Verified(MethodInfo method) => method?.Module.ModuleVersionId == EftBindings.VerifiedModule &&
            Harmony.GetPatchInfo(method)?.Owners.Any(owner => owner != PatchId) != true;

        internal void Show(GameObject host)
        {
            if (!Owned.Contains(loader) || loader.ModelPlayerPoser == null || !loader.ModelPlayerPoser.transform.IsChildOf(host.transform))
                throw new InvalidOperationException("Only the owned reference model can be activated");
            var previous = activating;
            activating = host.transform;
            try { host.SetActive(true); }
            finally { activating = previous; }
        }

        static void BeginInstantiate(PlayerModelLoader __instance, out Tuple<bool, MenuPlayerPoser> __state)
        {
            __state = Tuple.Create(instantiating, claimed);
            instantiating = Owned.Contains(__instance);
            claimed = null;
        }

        static Exception EndInstantiate(PlayerModelLoader __instance, Tuple<bool, MenuPlayerPoser> __state, Exception __exception)
        {
            if (__state == null) return __exception;
            var observed = claimed;
            instantiating = __state.Item1;
            claimed = __state.Item2;
            return observed != null && observed != __instance.ModelPlayerPoser
                ? new InvalidOperationException("Reference registration observed an unexpected menu instance", __exception) : __exception;
        }

        static IEnumerable<CodeInstruction> GuardMapWrite(IEnumerable<CodeInstruction> instructions)
        {
            var codes = instructions.ToList();
            int map = codes.FindIndex(code => code.LoadsField(SharedMap));
            int site = map < 0 ? -1 : codes.FindIndex(map + 1, code => code.Calls(MapWrite));
            if (site < 0 || site - map > 8) throw new NotSupportedException("Missing native shared collider map write");
            var call = codes[site];
            var first = new CodeInstruction(OpCodes.Ldarg_0);
            first.labels.AddRange(call.labels);
            first.blocks.AddRange(call.blocks);
            call.labels.Clear(); call.blocks.Clear();
            codes.Insert(site, first);
            call.opcode = OpCodes.Call;
            call.operand = AccessTools.Method(typeof(ReferencePoseRegistration), nameof(Register));
            return codes;
        }

        static void Register(Dictionary<EBodyPartColliderType, EBodyPart> map, EBodyPartColliderType zone, EBodyPart part, PlayerBones bones)
        {
            if (ReferenceEquals(map, PlayerBones.BodyPartCollidersStaticMap))
            {
                if (activating != null && bones.transform.IsChildOf(activating)) return;
                if (instantiating)
                {
                    var poser = bones.GetComponentInParent<MenuPlayerPoser>(true);
                    if (poser != null && (claimed == null || claimed == poser)) { claimed = poser; return; }
                }
            }
            map[zone] = part;
        }

        public void Dispose()
        {
            if (Owned.Remove(loader) && Owned.Count == 0) new Harmony(PatchId).UnpatchSelf();
        }
    }
}
