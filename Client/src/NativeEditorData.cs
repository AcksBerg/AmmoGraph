using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;

namespace AmmoGraph.Client
{
    internal sealed class EditorIssue
    {
        internal readonly string Key, Detail;
        internal EditorIssue(string key, string detail = null) { Key = key; Detail = detail; }
        internal string Text(ClientText text) => text[Key] + (string.IsNullOrEmpty(Detail) ? "" : " · " + Detail);
    }

    internal sealed class EditorItem
    {
        internal readonly string Id, Name, ShortName, Caliber;
        internal readonly int ArmorClass, Durability, Projectiles;
        internal readonly string Material, LocalizedName, LocalizedShortName;
        internal readonly bool Supported;

        internal EditorItem(ItemTemplate template, bool supported)
        {
            Id = template.StringId;
            LocalizedName = NativeEditorData.Localize(template.NameLocalizationKey, null);
            LocalizedShortName = NativeEditorData.Localize(template.ShortNameLocalizationKey, LocalizedName);
            Name = LocalizedName ?? template.Name ?? template.StringId;
            ShortName = LocalizedShortName ?? template.ShortName ?? Name;
            var armor = template as IArmorComponentTemplate;
            ArmorClass = armor?.ArmorClass ?? 0;
            Material = armor?.Material.ToString();
            Durability = (template as IRepairableComponentTemplate)?.MaxDurability ?? 0;
            Caliber = (template as AmmoTemplate)?.Caliber;
            Projectiles = (template as AmmoTemplate)?.ProjectileCount ?? 0;
            Supported = supported;
        }
    }

    internal sealed class EditorSlot
    {
        internal readonly string Id, Name, ArtName;
        internal readonly bool Locked, Required, IsArmorSlot;
        internal readonly EditorItem[] Choices;

        internal EditorSlot(Slot slot, string id, IEnumerable<EditorItem> choices)
        {
            Id = id;
            ArtName = slot.Name;
            Name = NativeEditorData.Localize(ArtName?.ToUpperInvariant(), null) ?? NativeEditorData.Localize(ArtName, null) ??
                NativeEditorData.Localize(id, null);
            IsArmorSlot = slot is ArmorSlot;
            Locked = slot.Locked;
            Required = slot.Required;
            Choices = choices.ToArray();
        }
    }

    internal sealed class NativeEditorData : IDisposable
    {
        readonly ItemFactory factory;
        readonly ItemTemplate[] templates;
        readonly ItemTemplate[] protection;
        readonly Dictionary<string, EditorItem> descriptions = new Dictionary<string, EditorItem>(StringComparer.Ordinal);
        readonly Dictionary<string, EditorSlot[]> slots = new Dictionary<string, EditorSlot[]>(StringComparer.Ordinal);
        readonly Dictionary<string, int> capacities = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, EditorItem[]> rounds = new Dictionary<string, EditorItem[]>(StringComparer.Ordinal);
        readonly Dictionary<string, bool> projectileSupport = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<string>> magazineCompatibility = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        EditorSlot[] roots;
        InventoryEquipment presentationRoot;
        IEnumerator<EditorSlot> rootScan;
        readonly List<EditorSlot> rootResults = new List<EditorSlot>();
        internal double RootWorkMilliseconds { get; private set; }
        internal double LongestRootSliceMilliseconds { get; private set; }
        NativeBallisticsAdapter adapter;
        bool disposed;
        internal bool IsCurrent => !disposed && Singleton<ItemFactory>.Instantiated &&
            ReferenceEquals(factory, Singleton<ItemFactory>.Instance);

        internal NativeEditorData()
        {
            NativeMenuContext.RequireMainThread();
            if (!LocalTemplateData.NativeSupported || !Singleton<ItemFactory>.Instantiated)
                throw new NotSupportedException("Loaded EFT item factory is unavailable for this build");
            factory = Singleton<ItemFactory>.Instance;
            templates = factory.ItemTemplates.Values.Where(value => value != null && value._type == NodeType.Item).ToArray();
            protection = templates.Where(template => (template as IArmorComponentTemplate)?.ArmorClass > 0).ToArray();
        }

        internal static string Localize(string key, string fallback)
        {
            if (string.IsNullOrEmpty(key)) return fallback;
            var locales = LocalizationManager.Instance;
            return locales != null && locales.TryGetLocalization(key.Trim(), locales.Culture, out var value) &&
                !string.IsNullOrWhiteSpace(value) ? value.Trim() : fallback;
        }

        ItemTemplate Find(string id) =>
            !string.IsNullOrWhiteSpace(id) && id.Length == 24 && id.All(Uri.IsHexDigit) &&
            factory.ItemTemplates.TryGetValue(new MongoID(id), out var template) ? template : null;

        internal EditorItem Describe(string id) => Find(id) is ItemTemplate item ? Describe(item) : null;

        EditorItem Describe(ItemTemplate item)
        {
            if (!descriptions.TryGetValue(item.StringId, out var cached))
            {
                cached = new EditorItem(item, ConstructorKey(item) is string key && JsonTypes.ItemConstructors.ContainsKey(key));
                descriptions.Add(item.StringId, cached);
            }
            return cached;
        }

        internal static string ConstructorKey(ItemTemplate item) =>
            item._type == NodeType.Node ? item.StringId : item.ParentId?.ToString();

        internal Item Create(string id)
        {
            if (Describe(id)?.Supported != true)
                throw new EquipmentPlacementException("Editor.Missing", id, "Missing or unsupported loaded template " + id);
            return NativeBallisticsAdapter.CreateDetached(factory, id);
        }

        internal static bool CheckSlotCompatibility(Slot slot, Item item)
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.Compatibility)) return slot.CheckCompatibility(item);
        }

        static bool CheckMagazineCompatibility(Magazine magazine, Ammo item)
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.Compatibility)) return magazine.CheckCompatibility(item);
        }

        InventoryEquipment EquipmentRoot() => Create(NativeBallisticsAdapter.EquipmentTemplateId) as InventoryEquipment
            ?? throw new NotSupportedException("Native equipment root is unavailable");

        internal static EquipmentSpec CaptureProtection(Item source)
        {
            if (!NativeItemImport.HasProtection(source)) throw NativeItemImport.Refuse("Import.EquipmentUnsupported");
            var factory = Singleton<ItemFactory>.Instance;
            if (factory == null) throw NativeItemImport.Refuse("Import.Unsupported");
            var detached = NativeBallisticsAdapter.CreateDetached(factory, source.StringTemplateId);
            var equipment = NativeBallisticsAdapter.CreateDetached(factory, NativeBallisticsAdapter.EquipmentTemplateId) as InventoryEquipment;
            if (equipment == null) throw NativeItemImport.Refuse("Import.Unsupported");
            var matches = new[] { EquipmentSlot.Headwear, EquipmentSlot.FaceCover, EquipmentSlot.TacticalVest,
                EquipmentSlot.ArmorVest, EquipmentSlot.Eyewear }
                .Select(equipment.GetSlot).Where(slot => slot != null && !slot.Locked && CheckSlotCompatibility(slot, detached))
                .Select(slot => slot.ID).ToArray();
            var sourceSlot = source.CurrentAddress?.Container as Slot;
            string root = sourceSlot?.ParentItem is InventoryEquipment && matches.Contains(sourceSlot.ID)
                ? sourceSlot.ID : matches.Length == 1 ? matches[0] : null;
            if (root == null) throw NativeItemImport.Refuse(matches.Length == 0 ? "Import.EquipmentUnsupported" : "Import.EquipmentAmbiguous");
            return VirtualEquipmentBuilder.Capture(root, source);
        }

        // The installed ItemFilter matches an exact ID or a TypeTable class for every filter.
        // This is a leaf-template prefilter. Native CheckCompatibility and Slot.Add remain authoritative.
        bool Possible(ItemTemplate template, ItemFilter[] filters)
        {
            if (filters == null) return true;
            var key = ConstructorKey(template);
            Type type = key != null && JsonTypes.TypeTable.TryGetValue(key, out var native) ? native : null;
            foreach (var filter in filters)
            {
                if (filter?.Filter == null || !MatchesAny(filter.Filter, template, type) ||
                    filter.ExcludedFilter != null && MatchesAny(filter.ExcludedFilter, template, type))
                    return false;
            }
            return true;
        }

        static bool MatchesAny(MongoID[] ids, ItemTemplate item, Type type)
        {
            string templateId = item.StringId;
            foreach (var id in ids)
            {
                string filterId = id.ToString();
                if (filterId == templateId ||
                    type != null && JsonTypes.TypeTable.TryGetValue(filterId, out var accepted) && accepted.IsAssignableFrom(type))
                    return true;
            }
            return false;
        }

        // A failed component prefilter is a scheduling boundary in the root catalog scan.
        IEnumerable<bool> FindProtection(ItemTemplate value)
        {
            if ((value as IArmorComponentTemplate)?.ArmorClass > 0)
            {
                yield return true;
                yield break;
            }
            if (!(value is CompoundItemTemplate compound) || compound.Slots == null) yield break;
            foreach (var slot in compound.Slots)
            {
                if (slot.Filters?.Any(filter => filter?.Plate != null) == true)
                {
                    yield return true;
                    yield break;
                }
                if (slot.Filters == null || slot.Filters.Length == 0) continue;
                foreach (var part in protection)
                {
                    bool compatible = CandidatePossible(part, slot.Filters);
                    yield return compatible;
                    if (compatible) yield break;
                }
            }
        }

        bool CandidatePossible(ItemTemplate template, ItemFilter[] filters)
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.CatalogFilter)) return Possible(template, filters);
        }

        static IEnumerable<EditorItem> ByName(IEnumerable<EditorItem> values) =>
            values.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Id, StringComparer.Ordinal);

        internal EditorSlot[] Roots() => roots ?? Array.Empty<EditorSlot>();
        internal bool RootsReady => roots != null;

        internal EditorSlot RootPresentation(string id)
        {
            var ready = roots?.FirstOrDefault(candidate => candidate.Id == id);
            if (ready != null) return ready;
            if (!Enum.TryParse(id, out EquipmentSlot key)) return null;
            var slot = (presentationRoot ?? (presentationRoot = EquipmentRoot())).GetSlot(key);
            return slot == null ? null : new EditorSlot(slot, id, Array.Empty<EditorItem>());
        }

        internal EditorSlot AttachmentPresentation(string template, string id)
        {
            if (slots.TryGetValue(template, out var cached)) return cached.FirstOrDefault(slot => slot.Id == id);
            var slotData = (Create(template) as CompoundItem)?.Slots.FirstOrDefault(slot => slot.ID == id);
            return slotData == null ? null : new EditorSlot(slotData, id, Array.Empty<EditorItem>());
        }

        internal bool AdvanceRoots()
        {
            if (RootsReady) return true;
            NativeMenuContext.RequireMainThread();
            var timer = Stopwatch.StartNew();
            bool finished = false;
            try
            {
                if (rootScan == null)
                {
                    RuntimeDiagnostics.Current?.BeginCatalog();
                    rootScan = ScanRoots().GetEnumerator();
                }
                do
                {
                    bool more;
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.RootStep)) more = rootScan.MoveNext();
                    if (!more)
                    {
                        roots = rootResults.ToArray();
                        StopRootScan();
                        finished = true;
                        return true;
                    }
                    if (rootScan.Current != null) rootResults.Add(rootScan.Current);
                }
                while (timer.Elapsed.TotalMilliseconds < 2);
                return false;
            }
            catch
            {
                StopRootScan();
                throw;
            }
            finally
            {
                double elapsed = timer.Elapsed.TotalMilliseconds;
                RootWorkMilliseconds += elapsed;
                LongestRootSliceMilliseconds = Math.Max(LongestRootSliceMilliseconds, elapsed);
                RuntimeDiagnostics.Current?.CatalogSlice(elapsed, finished);
            }
        }

        IEnumerable<EditorSlot> ScanRoots()
        {
            var equipment = EquipmentRoot();
            var protective = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var id in InventoryEquipment.AllSlotNames)
            {
                var slot = equipment.GetSlot(id);
                if (slot == null || slot.Locked || slot.Filters == null || slot.Filters.Length == 0) continue;
                var choices = new List<EditorItem>();
                foreach (var template in templates)
                {
                    if (CandidatePossible(template, slot.Filters))
                    {
                        if (!protective.TryGetValue(template.StringId, out bool hasProtection))
                        {
                            foreach (bool found in FindProtection(template))
                            {
                                if (found) { hasProtection = true; break; }
                                yield return null;
                            }
                            protective.Add(template.StringId, hasProtection);
                        }
                        if (hasProtection)
                            using (RuntimeDiagnostics.Measure(DiagnosticWork.DescribeCandidate)) choices.Add(Describe(template));
                    }
                    yield return null;
                }
                if (choices.Count > 0)
                {
                    EditorSlot result;
                    using (RuntimeDiagnostics.Measure(DiagnosticWork.RootSort))
                        result = new EditorSlot(slot, id.ToString(), ByName(choices));
                    yield return result;
                }
            }
        }

        void StopRootScan()
        {
            rootScan?.Dispose();
            rootScan = null;
            rootResults.Clear();
        }

        internal EditorSlot[] Attachments(string id)
        {
            if (slots.TryGetValue(id, out var cached)) return cached;
            var loaded = Create(id) as CompoundItem;
            if (loaded == null) return Array.Empty<EditorSlot>();
            return slots[id] = loaded.Slots.Select(slot => new EditorSlot(slot, slot.ID,
                slot.Locked ? Enumerable.Empty<EditorItem>() :
                    ByName(templates.Where(template => Possible(template, slot.Filters)).Select(Describe)))).ToArray();
        }

        internal EquipmentSpec Default(string slot, string id)
        {
            var root = Create(id);
            var preset = factory.SavedPresets?.FirstOrDefault(candidate => candidate.Encyclopedia == id &&
                candidate.Item?.StringTemplateId == id && candidate.Item.Owner == null && candidate.Item.CurrentAddress == null);
            var parts = preset == null ? null : VirtualEquipmentBuilder.Capture(slot, preset.Item);
            return DefaultPart(slot, root, parts, new HashSet<string>());
        }

        EquipmentSpec DefaultPart(string slot, Item item, EquipmentSpec preset, HashSet<string> branch)
        {
            var value = VirtualEquipmentBuilder.Capture(slot, item);
            if (!(item is CompoundItem compound) || !branch.Add(item.StringTemplateId))
                return value;
            var children = new List<EquipmentSpec>();
            foreach (var child in compound.Slots)
            {
                var existing = value.Children.FirstOrDefault(part => part.Slot == child.ID);
                var configured = preset?.Children.FirstOrDefault(part => part.Slot == child.ID);
                var plateIds = child.Filters?.Where(filter => filter?.Plate != null)
                    .Select(filter => filter.Plate.Value.ToString()).Distinct(StringComparer.Ordinal).ToArray();
                string template = existing?.Template ?? configured?.Template ??
                    (child.Locked && plateIds?.Length == 1 ? plateIds[0] : null);
                if (template == null || branch.Contains(template) || Describe(template)?.Supported != true)
                    continue;
                var partItem = Create(template);
                if (CheckSlotCompatibility(child, partItem))
                    children.Add(DefaultPart(child.ID, partItem, configured, branch));
            }
            branch.Remove(item.StringTemplateId);
            return new EquipmentSpec(slot, value.Template, value.Durability, value.MaxDurability,
                preset?.Toggle ?? value.Toggle, value.OriginalMaxDurability, value.RepairBuff, children);
        }

        internal int Capacity(string id)
        {
            if (id == null) return 0;
            if (!capacities.TryGetValue(id, out int capacity))
            {
                capacity = (Create(id) as Magazine)?.MaxCount ?? 0;
                capacities.Add(id, capacity);
            }
            return capacity;
        }

        internal EditorItem[] Magazines() => ByName(templates.OfType<MagazineTemplate>().Select(Describe)).ToArray();

        internal bool HasMultipleProjectiles(IEnumerable<string> order) => order.Distinct(StringComparer.Ordinal).Any(id =>
            Describe(id)?.Projectiles > 1 && SupportsCartridge(id));

        internal bool SupportsCartridge(string id)
        {
            if (id == null) return false;
            if (projectileSupport.TryGetValue(id, out bool supported)) return supported;
            var value = Describe(id);
            return projectileSupport[id] = value?.Supported == true && value.Projectiles >= 1 && value.Projectiles <= 32 &&
                Create(id) is Ammo ammo && ammo.GetItemComponent<ExplosiveAmmoComponent>() == null;
        }

        internal EditorItem[] AvailableMagazines(GraphCatalog catalog, GraphPreferences preferences)
        {
            if (catalog == null) return Array.Empty<EditorItem>();
            var selection = catalog.Selector(preferences);
            var allowed = new HashSet<string>(catalog.Reference.Data.Ammunition.Where(entry => entry.Variant != "pellet" &&
                selection.Allowed(entry) && SupportsCartridge(entry.TemplateId)).Select(entry => entry.TemplateId), StringComparer.Ordinal);
            var excluded = new HashSet<string>(preferences.ExcludedMagazines, StringComparer.Ordinal);
            return Magazines().Where(item => item.Supported && !excluded.Contains(item.Id) &&
                CompatibleCartridges(item.Id).Overlaps(allowed)).ToArray();
        }

        internal HashSet<string> CompatibleCartridges(string magazineId)
        {
            if (magazineCompatibility.TryGetValue(magazineId, out var saved)) return saved;
            var magazine = Create(magazineId) as Magazine;
            var compatible = new HashSet<string>(StringComparer.Ordinal);
            if (magazine != null)
                foreach (var item in Cartridges(magazineId))
                    if (SupportsCartridge(item.Id) && Create(item.Id) is Ammo ammo && CheckMagazineCompatibility(magazine, ammo))
                        compatible.Add(item.Id);
            magazineCompatibility.Add(magazineId, compatible);
            return compatible;
        }

        internal string[] MagazineCalibers(string magazineId)
        {
            if (!(Create(magazineId) is Magazine magazine) || magazine.Cartridges == null)
                return Array.Empty<string>();
            return Cartridges(magazineId).Where(item => item.Supported && !string.IsNullOrEmpty(item.Caliber) &&
                Create(item.Id) is Ammo ammo && CheckMagazineCompatibility(magazine, ammo))
                .Select(item => item.Caliber).Distinct(StringComparer.Ordinal).ToArray();
        }

        internal EditorItem[] Cartridges(string magazineId)
        {
            string key = magazineId ?? "";
            if (rounds.TryGetValue(key, out var cached)) return cached;
            if (magazineId != null && (Create(magazineId) as Magazine) == null)
                return Array.Empty<EditorItem>();
            var filter = (Find(magazineId) as MagazineTemplate)?.Cartridges?.FirstOrDefault()?.Filters;
            return rounds[key] = ByName(templates.OfType<AmmoTemplate>()
                .Where(template => Possible(template, filter)).Select(Describe)).ToArray();
        }

        internal Item CreateMagazineArtwork(string template, IReadOnlyList<string> order)
        {
            if (!(Create(template) is Magazine magazine) || magazine.Owner != null || magazine.CurrentAddress != null)
                throw new NotSupportedException("The magazine artwork requires a detached magazine");
            if (order.Count == 0 || magazine.GetMaxVisibleAmmo() == 0) return magazine;
            if (order.Count > magazine.MaxCount) throw new NotSupportedException("The artwork load exceeds magazine capacity");
            var compatible = CompatibleCartridges(template);
            foreach (var group in EditorDraft.Groups(order.Reverse()))
            {
                if (!compatible.Contains(group.Template) || !(Create(group.Template) is Ammo ammo))
                    throw new NotSupportedException("Unsupported cartridge in magazine artwork");
                ammo.StackObjectsCount = group.Count;
                int expected = magazine.Cartridges.Count + group.Count;
                magazine.Cartridges.Add(ammo, false);
                if (magazine.Cartridges.Count != expected)
                    throw new NotSupportedException("The detached magazine did not accept the artwork load");
            }
            return magazine;
        }

        internal EditorIssue EquipmentIssue(IReadOnlyList<EquipmentSpec> equipment, bool complete)
        {
            try
            {
                new VirtualEquipmentBuilder(Create, complete).Build(EquipmentRoot(), null, equipment);
                return null;
            }
            catch (Exception error) { return Issue(error); }
        }

        internal static EditorIssue Issue(Exception error)
        {
            if (error is EquipmentPlacementException placement)
                return new EditorIssue(placement.Key, placement.Detail);
            if (error is ArgumentOutOfRangeException)
                return new EditorIssue("Editor.ConditionInvalid");
            return new EditorIssue("Editor.Unsupported", error.Message);
        }

        internal EditorIssue MagazineIssue(SimulationRequest draft)
        {
            try
            {
                Magazine magazine = null;
                if (draft.MagazineTemplate != null)
                {
                    magazine = Create(draft.MagazineTemplate) as Magazine;
                    if (magazine == null) return new EditorIssue("Editor.MagazineUnsupported", draft.MagazineTemplate);
                    if (draft.FiringOrder.Count > magazine.MaxCount ||
                        draft.ImportedMagazineCapacity.HasValue && draft.ImportedMagazineCapacity != magazine.MaxCount)
                        return new EditorIssue("Editor.CapacityInvalid", magazine.MaxCount.ToString());
                }
                var cartridgeIds = draft.FiringOrder.Concat(EditorDraft.ConfiguredCartridges(draft));
                foreach (var id in cartridgeIds.Distinct(StringComparer.Ordinal))
                {
                    var item = Create(id) as Ammo;
                    if (item == null || item.ProjectileCount < 1 || item.ProjectileCount > 32 ||
                        item.GetItemComponent<ExplosiveAmmoComponent>() != null)
                        return new EditorIssue("Editor.AmmoUnsupported", Describe(id)?.Name ?? id);
                    if (magazine != null && !CheckMagazineCompatibility(magazine, item))
                        return new EditorIssue("Editor.MagazineRejects", Describe(id)?.Name ?? id);
                }
                return null;
            }
            catch (Exception error) { return Issue(error); }
        }

        internal IReadOnlyList<HitZoneDescriptor> Zones() => Adapter().GetHitZones();
        internal NativeBallisticsAdapter Adapter() => disposed ? throw new ObjectDisposedException(nameof(NativeEditorData)) :
            adapter ?? (adapter = new NativeBallisticsAdapter());
        public void Dispose() { disposed = true; StopRootScan(); adapter?.Dispose(); }
    }
}
