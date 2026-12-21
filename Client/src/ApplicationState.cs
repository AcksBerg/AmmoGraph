using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace AmmoGraph.Client
{
    public sealed class GraphPreferences
    {
        public string[] Calibers { get; set; } = Array.Empty<string>();
        public bool CaliberSelectionInitialized { get; set; }
        public string SelectedVariant { get; set; }
        public string ComparisonVariant { get; set; }
        public string Search { get; set; } = "";
        public string CaliberSearch { get; set; } = "";
        public string XAxis { get; set; } = "Damage";
        public string YAxis { get; set; } = "PenetrationPower";
        public bool DynamicAxes { get; set; } = true;
        public GraphViewport Viewport { get; set; } = new GraphViewport();
        public string[] AxisAttributes { get; set; } = Array.Empty<string>();
        public string[] TooltipAttributes { get; set; } = Array.Empty<string>();
        public string[] DetailAttributes { get; set; } = Array.Empty<string>();
        public string[] Columns { get; set; } = new[] { "Name", "Caliber", "Damage", "PenetrationPower", "InitialSpeed" };
        public string SortKey { get; set; } = "Name";
        public bool Descending { get; set; }
        public int TableHeight { get; set; } = 360;
        public int TableWidth { get; set; } = 960;
        public bool LabelsVisible { get; set; } = true;
        public bool ShowPellets { get; set; }
        public Dictionary<string,string> PersonalCaliberNames { get; set; } = new Dictionary<string,string>();
        public string[] ExcludedCalibers { get; set; } = Array.Empty<string>();
        public string[] ExcludedMagazines { get; set; } = Array.Empty<string>();
        public string[] ExcludedTemplates { get; set; } = Array.Empty<string>();
        public string[] IncludedDefaultCalibers { get; set; } = Array.Empty<string>();
        public string[] IncludedDefaultTemplates { get; set; } = Array.Empty<string>();

        internal GraphPreferences Copy()
        {
            var result = (GraphPreferences)MemberwiseClone();
            result.Viewport = Viewport == null ? null : new GraphViewport { Scale = Viewport.Scale, X = Viewport.X, Y = Viewport.Y };
            result.Calibers = CopyArray(Calibers);
            result.AxisAttributes = CopyArray(AxisAttributes);
            result.ExcludedMagazines = CopyArray(ExcludedMagazines);
            result.TooltipAttributes = CopyArray(TooltipAttributes);
            result.DetailAttributes = CopyArray(DetailAttributes);
            result.Columns = CopyArray(Columns);
            result.ExcludedCalibers = CopyArray(ExcludedCalibers);
            result.ExcludedTemplates = CopyArray(ExcludedTemplates);
            result.IncludedDefaultCalibers = CopyArray(IncludedDefaultCalibers);
            result.IncludedDefaultTemplates = CopyArray(IncludedDefaultTemplates);
            result.PersonalCaliberNames = PersonalCaliberNames == null ? null : new Dictionary<string,string>(PersonalCaliberNames);
            return result;
        }

        static string[] CopyArray(string[] values) => values == null ? null : (string[])values.Clone();
    }

    public sealed class GraphViewport
    {
        public double Scale { get; set; } = 1;
        public double X { get; set; }
        public double Y { get; set; }
    }

    public sealed class SimulationPreset
    {
        public string Id { get; }
        public string Name { get; }
        public SimulationRequest Request { get; }

        [JsonConstructor]
        public SimulationPreset(string id, string name, SimulationRequest request)
        {
            Id = id;
            Name = name;
            Request = request;
        }
    }

    public sealed class SavedSimulation
    {
        public string Id { get; }
        public DateTimeOffset SavedAt { get; }
        public SimulationResult Result { get; }

        [JsonConstructor]
        public SavedSimulation(string id, DateTimeOffset savedAt, SimulationResult result)
        {
            Id = id;
            SavedAt = savedAt;
            Result = result;
        }
    }

    public sealed class LocalWorkspace
    {
        public const int CurrentSchema = 2;
        public int SchemaVersion { get; set; } = CurrentSchema;
        public GraphPreferences Graph { get; set; } = new GraphPreferences();
        public bool ProtectionTilePicker { get; set; }
        public string SimulatorCaliber { get; set; }
        public float? ReferenceYaw { get; set; }
        public float? ReferencePitch { get; set; }
        public bool ShowPlateOutline { get; set; }
        public bool? ShowIntegratedOutline { get; set; }
        public bool SimulatorHeadDetail { get; set; }
        public bool SimulatorRightSide { get; set; }
        public SimulationRequest Draft { get; set; }
        public SimulationResult LatestSimulation { get; set; }
        public bool LatestSimulationInvalidated { get; set; }
        public SimulationChartPreferences SimulationChart { get; set; } = new SimulationChartPreferences();
        public List<SimulationPreset> Presets { get; set; } = new List<SimulationPreset>();
        public List<SavedSimulation> Results { get; set; } = new List<SavedSimulation>();
        public string SelectedPreset { get; set; }
        public string[] ComparisonResults { get; set; } = Array.Empty<string>();
    }

    public sealed class ApplicationState
    {
        public GraphPreferences Graph { get; }
        public SimulationApplicationService Simulation { get; }
        internal SimulationChartPreferences SimulationChart { get; }
        internal bool ProtectionTilePicker { get; set; }
        internal string SimulatorCaliber { get; set; }
        internal float? ReferenceYaw { get; private set; }
        internal float? ReferencePitch { get; private set; }
        internal bool ShowPlateOutline { get; set; }
        internal bool ShowIntegratedOutline { get; set; }
        internal bool SimulatorHeadDetail { get; set; }
        internal bool SimulatorRightSide { get; set; }
        public IReadOnlyList<SimulationPreset> Presets => presets.AsReadOnly();
        public IReadOnlyList<SavedSimulation> Results => results.AsReadOnly();
        public string SelectedPreset { get; set; }
        public IReadOnlyList<string> ComparisonResults { get; private set; }

        readonly List<SimulationPreset> presets;
        readonly List<SavedSimulation> results;

        internal ApplicationState(LocalWorkspace workspace, SimulationApplicationService simulation)
        {
            Graph = workspace.Graph;
            ProtectionTilePicker = workspace.ProtectionTilePicker;
            SimulatorCaliber = workspace.SimulatorCaliber;
            SetReferenceRotation(workspace.ReferenceYaw, workspace.ReferencePitch);
            ShowPlateOutline = workspace.ShowPlateOutline;
            ShowIntegratedOutline = workspace.ShowIntegratedOutline == true;
            SimulatorHeadDetail = workspace.SimulatorHeadDetail;
            SimulatorRightSide = workspace.SimulatorRightSide;
            Simulation = simulation;
            Simulation.SetDraft(workspace.Draft);
            Simulation.RestoreResult(workspace.LatestSimulation, workspace.LatestSimulationInvalidated);
            SimulationChart = workspace.SimulationChart.Copy();
            presets = new List<SimulationPreset>(workspace.Presets);
            results = new List<SavedSimulation>(workspace.Results);
            SelectedPreset = workspace.SelectedPreset;
            SetComparison(workspace.ComparisonResults);
        }

        public void PutPreset(string id, string name, SimulationRequest request)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || request == null)
                throw new ArgumentException("A preset requires an identifier, name and request");
            var preset = new SimulationPreset(id, name, request);
            int index = presets.FindIndex(entry => entry.Id == id);
            if (index >= 0)
                presets[index] = preset;
            else if (presets.Count >= WorkspaceStore.MaximumPresets)
                throw new InvalidOperationException("Storage.CapacityExceeded");
            else
                presets.Add(preset);
        }

        public void KeepResult(string id, SimulationResult result)
        {
            if (string.IsNullOrWhiteSpace(id) || !WorkspaceStore.IsCompleted(result) || results.Any(entry => entry.Id == id))
                throw new ArgumentException("History requires a completed result and a new identifier");
            if (results.Count >= WorkspaceStore.MaximumResults)
                throw new InvalidOperationException("Storage.CapacityExceeded");
            results.Add(new SavedSimulation(id, DateTimeOffset.UtcNow, result));
        }

        public void SetComparison(IEnumerable<string> ids) => ComparisonResults = SimulationRequest.Freeze(ids.Distinct());

        public void Navigate(NavigationRequest request)
        {
            if (request.Magazine != null)
                Simulation.SetDraft(EditorDraft.Import(request.Simulation ?? Simulation.Draft, request.Magazine));
            else if (request.Simulation != null)
                Simulation.SetDraft(request.Simulation);
            if (request.VariantId != null)
                Graph.SelectedVariant = request.VariantId;
            PendingNavigation = request;
        }

        internal string TemporaryGraphReveal { get; set; }
        public NavigationRequest PendingNavigation { get; private set; }
        public NavigationRequest TakeNavigation()
        {
            var request = PendingNavigation;
            PendingNavigation = null;
            return request;
        }

        internal bool SetReferenceYaw(float? yaw)
        {
            var normalized = NormalizeReferenceAngle(yaw);
            if (ReferenceYaw == normalized) return false;
            ReferenceYaw = normalized;
            return true;
        }

        internal bool SetReferenceRotation(float? yaw, float? pitch)
        {
            bool yawChanged = SetReferenceYaw(yaw);
            var normalized = NormalizeReferenceAngle(pitch);
            if (ReferencePitch == normalized) return yawChanged;
            ReferencePitch = normalized;
            return true;
        }

        static float? NormalizeReferenceAngle(float? angle)
        {
            if (!(angle is float value) || float.IsInfinity(value) || float.IsNaN(value)) return null;
            value %= 360f;
            if (value < 0) value += 360f;
            return value < 360f ? value : 0f;
        }

        public LocalWorkspace Snapshot() => new LocalWorkspace
        {
            Graph = Graph.Copy(),
            ProtectionTilePicker = ProtectionTilePicker,
            SimulatorCaliber = SimulatorCaliber,
            ReferenceYaw = ReferenceYaw,
            ReferencePitch = ReferencePitch,
            ShowPlateOutline = ShowPlateOutline,
            ShowIntegratedOutline = ShowIntegratedOutline,
            SimulatorHeadDetail = SimulatorHeadDetail,
            SimulatorRightSide = SimulatorRightSide,
            Draft = Simulation.Draft,
            LatestSimulation = Simulation.MostRecentResult,
            LatestSimulationInvalidated = Simulation.ResultOutdated,
            SimulationChart = SimulationChart.Copy(),
            Presets = presets.ToList(),
            Results = results.ToList(),
            SelectedPreset = SelectedPreset,
            ComparisonResults = ComparisonResults.ToArray()
        };
    }

    public sealed class NavigationRequest
    {
        public string VariantId { get; }
        public SimulationRequest Simulation { get; }
        public MagazineImport Magazine { get; }
        internal EquipmentSpec Protection { get; }
        internal string MagazineCaliberTemplate { get; private set; }

        internal static NavigationRequest ForMagazineCalibers(string template) =>
            new NavigationRequest { MagazineCaliberTemplate = template };

        public NavigationRequest(string variantId = null, SimulationRequest simulation = null)
        {
            VariantId = variantId;
            Simulation = simulation;
        }

        public NavigationRequest(MagazineImport magazine)
        {
            Magazine = magazine ?? throw new ArgumentNullException(nameof(magazine));
        }

        internal NavigationRequest(EquipmentSpec protection)
        {
            Protection = protection ?? throw new ArgumentNullException(nameof(protection));
        }
    }

    public static class TemplateReferences
    {
        public static IReadOnlyList<string> Missing(SimulationRequest request, Func<string,bool> exists)
        {
            if (request == null)
                return Array.Empty<string>();
            return SimulationRequest.Freeze(request.FiringOrder.Concat(EquipmentIds(request.Equipment))
                .Concat(request.MagazineTemplate == null ? Array.Empty<string>() : new[] { request.MagazineTemplate })
                .Where(id => id != null).Distinct(StringComparer.Ordinal).Where(id => !exists(id)));
        }

        static IEnumerable<string> EquipmentIds(IEnumerable<EquipmentSpec> equipment) =>
            equipment.Where(piece => piece != null).SelectMany(piece => new[] { piece.Template }.Concat(EquipmentIds(piece.Children)));
    }
}
