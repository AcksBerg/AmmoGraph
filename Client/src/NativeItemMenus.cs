using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class NativeItemMenus : IDisposable
    {
        const string Owner = "com.acksberg.ammograph.client.item-menu";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo Show = AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.ShowContextMenu),
            new[] { typeof(ItemContext), typeof(Vector2) });
        static readonly MethodInfo ReadInteractions = AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.GetItemContextInteractions),
            new[] { typeof(ItemContext), typeof(Action) });
        static readonly FieldInfo Dynamic = typeof(ContextInteractions<EItemInfoButton>).GetField("_dynamicInteractions", Instance);
        static readonly FieldInfo Current = typeof(ItemUiContext).GetField("_currentContextInteractions", Instance);
        static NativeItemMenus installed;
        readonly Harmony harmony = new Harmony(Owner);
        readonly CharacterAdmission admission;
        readonly ContextMenuSettings settings;
        readonly Action<Exception> report;
        OpenMenu open;

        internal NativeItemMenus(CharacterAdmission admission, ContextMenuSettings settings, Action<Exception> report)
        {
            this.admission = admission;
            this.settings = settings;
            this.report = report;
            if (installed != null) throw new InvalidOperationException("An AmmoGraph item menu lease is already installed");
            if (Show?.Module.ModuleVersionId != EftBindings.VerifiedModule)
                throw new NotSupportedException("The installed EFT item menu assembly is unsupported");
            if (ReadInteractions?.ReturnType != typeof(ContextInteractions<EItemInfoButton>))
                throw new NotSupportedException("The native item interaction factory signature differs");
            if (Dynamic?.FieldType != typeof(Dictionary<string, DynamicContextInteraction>) || Current?.FieldType != ReadInteractions.ReturnType)
                throw new NotSupportedException("The native item interaction storage signature differs");
            try
            {
                harmony.Patch(Show, transpiler: new HarmonyMethod(typeof(NativeItemMenus), nameof(AddAtNativeCallsite)) { priority = Priority.Last });
                installed = this;
            }
            catch
            {
                harmony.Unpatch(Show, HarmonyPatchType.Transpiler, Owner);
                throw;
            }
        }

        static IEnumerable<CodeInstruction> AddAtNativeCallsite(IEnumerable<CodeInstruction> instructions)
        {
            var body = instructions.ToArray();
            if (body.Count(instruction => instruction.Calls(ReadInteractions)) != 1)
                throw new NotSupportedException("Expected one native item interaction factory call");
            foreach (var instruction in body)
            {
                yield return instruction;
                if (!instruction.Calls(ReadInteractions)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return CodeInstruction.Call(typeof(NativeItemMenus), nameof(Attach));
            }
        }

        static ContextInteractions<EItemInfoButton> Attach(ContextInteractions<EItemInfoButton> interactions, ItemUiContext context, ItemContext source)
        {
            var lease = installed;
            if (lease == null) return interactions;
            try { lease.Add(interactions, context, source); }
            catch (Exception error)
            {
                lease.ClearMenu();
                lease.report(error);
            }
            return interactions;
        }

        void Add(ContextInteractions<EItemInfoButton> interactions, ItemUiContext context, ItemContext source)
        {
            ClearMenu();
            if (interactions == null || !IsActualItemContext(source) || !admission.AllowsItemSource(context, source))
                return;
            if (context.ContextMenu == null || !(Dynamic.GetValue(interactions) is Dictionary<string, DynamicContextInteraction> actions))
                return;

            var item = source.Item;
            var text = Text();
            open = new OpenMenu(context, source, actions, interactions, ClearMenu);
            if (item is Ammo && settings.ShowAmmoInGraph.Value)
                AddAction(settings.ShowAmmoInGraph, text["Import.ShowAmmo"], captured => new NavigationRequest(variantId: captured.StringTemplateId));
            else if (item is AmmoBox box && settings.ShowAmmoBoxesInGraph.Value)
            {
                var rounds = NativeItemImport.ReadBox(box);
                foreach (var group in rounds)
                {
                    string key = group.Template;
                    string label = text["Import.ShowAmmo"];
                    if (rounds.Length > 1)
                        label = NativeEditorData.Localize(key + " ShortName", key) + " ×" + group.Count + " · " + label;
                    AddAction(settings.ShowAmmoBoxesInGraph, label, captured =>
                    {
                        if (!NativeItemImport.ReadBox((AmmoBox)captured).Any(entry => entry.Template == key && entry.Count == group.Count))
                            throw NativeItemImport.Refuse("Import.SourceChanged");
                        return new NavigationRequest(variantId: key);
                    });
                }
            }
            else if (item is Magazine magazine)
            {
                if (magazine.Count > 0 && NativeItemImport.IsOrdinaryMagazine(magazine) && settings.ImportMagazinesIntoSimulator.Value)
                    AddAction(settings.ImportMagazinesIntoSimulator, text["Import.Simulator"],
                        captured => new NavigationRequest(NativeItemImport.ReadMagazine((Magazine)captured)));
                else if (magazine.Cartridges != null && magazine.Count == 0 && settings.ShowEmptyMagazineCalibers.Value)
                    AddAction(settings.ShowEmptyMagazineCalibers, text["Import.ShowMagazineCalibers"], captured =>
                    {
                        if (!(captured is Magazine empty) || empty.Cartridges == null || empty.Count != 0)
                            throw NativeItemImport.Refuse("Import.SourceChanged");
                        return NavigationRequest.ForMagazineCalibers(empty.StringTemplateId);
                    });
            }
            else if (settings.ImportProtectionIntoSimulator.Value && NativeItemImport.HasProtection(item) && MayBeRootProtection(item))
                AddAction(settings.ImportProtectionIntoSimulator, text["Import.Simulator"],
                    captured => new NavigationRequest(NativeEditorData.CaptureProtection(captured)));
            if (open.Keys.Count == 0) ClearMenu();
        }

        // UIFixes supplies the parent item as ItemContext.Item for its empty-slot linked search.
        // That context describes a slot, so the parent is not an import source.
        internal static bool IsActualItemContext(ItemContext source) => source?.Item != null &&
            !(source.Item is InventoryEquipment) && source.GetType().FullName != "UIFixes.EmptySlotContext";

        // Armor plates are valid protection components but have no simulator root.
        static bool MayBeRootProtection(Item item) =>
            !(item is ArmorPlate) && (item is CompoundItem || item.Template is ArmorTemplate);

        void AddAction(ConfigEntry<bool> preference, string label, Func<Item, NavigationRequest> read)
        {
            var binding = open;
            if (binding.Actions.ContainsKey(label)) return;
            var token = binding.Token;
            var action = new DynamicContextInteraction(Owner, label, () => Choose(token, preference, read), null);
            binding.Actions.Add(label, action);
            binding.Keys.Add(action);
        }

        void Choose(object token, ConfigEntry<bool> preference, Func<Item, NavigationRequest> read)
        {
            var binding = open;
            if (!ReferenceEquals(binding?.Token, token) || !preference.Value) return;
            var ui = binding.Context;
            try
            {
                if (!IsActualItemContext(binding.Source) || !admission.AllowsItemSource(ui, binding.Source) || ui.ContextMenu == null || !ui.ContextMenu.isActiveAndEnabled ||
                    !ReferenceEquals(Current.GetValue(ui), binding.Interactions) || !binding.SourceUnchanged)
                    throw NativeItemImport.Refuse("Import.SourceChanged");
                var request = read(binding.Source.Item);
                ClearMenu();
                ui.ContextMenu.Close();
                admission.NavigateFromItem(ui.Session, request);
            }
            catch (EquipmentPlacementException error) { Warn(error.Key, error.Detail); }
            catch (Exception error)
            {
                report(error);
                Warn("Import.Unsupported");
            }
            finally { if (ReferenceEquals(binding, open)) ClearMenu(); }
        }

        static ClientText Text() => new ClientText(LocalizationManager.Instance?.Culture);

        internal static void Warn(string key, string detail = null) =>
            NotificationManager.DisplayWarningNotification(new EditorIssue(key, detail).Text(Text()), ENotificationDurationType.Default);

        internal void ClearMenu()
        {
            var binding = open;
            open = null;
            binding?.Dispose();
        }

        internal void RetireMenu()
        {
            var ui = open?.Context;
            bool closeNative = ui != null && ReferenceEquals(Current.GetValue(ui), open.Interactions) &&
                ui.ContextMenu != null && ui.ContextMenu.isActiveAndEnabled;
            ClearMenu();
            if (closeNative) ui.ContextMenu.Close();
        }

        public void Dispose()
        {
            try { RetireMenu(); }
            finally
            {
                if (ReferenceEquals(installed, this)) installed = null;
                harmony.Unpatch(Show, HarmonyPatchType.Transpiler, Owner);
            }
        }

        sealed class OpenMenu : IDisposable
        {
            internal readonly object Token = new object();
            internal readonly ItemUiContext Context;
            internal readonly ItemContext Source;
            internal readonly ContextInteractions<EItemInfoButton> Interactions;
            internal readonly Dictionary<string, DynamicContextInteraction> Actions;
            internal readonly List<DynamicContextInteraction> Keys = new List<DynamicContextInteraction>();
            readonly Item original;
            readonly IItemOwner owner;
            readonly ItemAddress address;
            readonly Action close, unsubscribe;
            internal bool SourceUnchanged => ReferenceEquals(Source.Item, original) &&
                ReferenceEquals(original.Owner, owner) && Equals(address, original.CurrentAddress);

            internal OpenMenu(ItemUiContext context, ItemContext source, Dictionary<string, DynamicContextInteraction> actions,
                ContextInteractions<EItemInfoButton> interactions, Action close)
            {
                Context = context;
                Source = source;
                Actions = actions;
                Interactions = interactions;
                original = source.Item;
                owner = original.Owner;
                address = original.CurrentAddress;
                this.close = close;
                unsubscribe = context.ContextMenu.OnMenuClosed.Subscribe(close);
                Source.OnDisposed += close;
            }

            public void Dispose()
            {
                Source.OnDisposed -= close;
                unsubscribe();
                foreach (var action in Keys)
                    if (Actions.TryGetValue(action.Key, out var current) && ReferenceEquals(current, action))
                        Actions.Remove(action.Key);
                Keys.Clear();
            }
        }
    }
}
