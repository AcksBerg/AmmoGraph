using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AmmoGraph.Client
{
    public enum StorageStatus { Ready, Saved, Recovered, Invalid, Incompatible, WriteFailed, CapacityExceeded, Deferred }

    public sealed class WorkspaceLoad
    {
        public StorageStatus Status { get; }
        public LocalWorkspace Workspace { get; }

        internal WorkspaceLoad(StorageStatus status, LocalWorkspace workspace = null)
        {
            Status = status;
            Workspace = workspace;
        }
    }

    public sealed class WorkspaceStore
    {
        public const int LimitBytes = 32 * 1024 * 1024;
        public const int MaximumPresets = 128;
        public const int MaximumResults = 64;
        readonly string filePath;
        readonly object gate = new object();
        readonly LatestResultWriter resultWriter = new LatestResultWriter();
        byte[] validatedPrimary;

        public WorkspaceStore(string directory)
        {
            filePath = Path.Combine(directory, "workspace.json");
        }

        public WorkspaceLoad Load()
        {
            lock (gate)
            {
                var loaded = Read();
                resultWriter.Select(loaded.Workspace?.LatestSimulation);
                resultWriter.Prime();
                return loaded;
            }
        }

        WorkspaceLoad Read()
        {
            validatedPrimary = null;
            if (!File.Exists(filePath) && !File.Exists(BackupPath))
                return new WorkspaceLoad(StorageStatus.Ready, new LocalWorkspace());
            try
            {
                var workspace = ReadFile(filePath, out var bytes);
                validatedPrimary = bytes;
                return new WorkspaceLoad(StorageStatus.Ready, workspace);
            }
            catch (FutureSchema)
            {
                return new WorkspaceLoad(StorageStatus.Incompatible);
            }
            catch (Exception error) when (IsReadError(error))
            {
                try { return new WorkspaceLoad(StorageStatus.Recovered, ReadFile(BackupPath, out _)); }
                catch (FutureSchema) { return new WorkspaceLoad(StorageStatus.Incompatible); }
                catch (Exception backupError) when (IsReadError(backupError))
                {
                    return new WorkspaceLoad(StorageStatus.Invalid);
                }
            }
        }

        string BackupPath => filePath + ".backup";

        public StorageStatus Save(LocalWorkspace workspace)
        {
            lock (gate) return Commit(workspace);
        }

        StorageStatus Commit(LocalWorkspace workspace)
        {
            string temporary = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (workspace?.Presets?.Count > MaximumPresets || workspace?.Results?.Count > MaximumResults)
                    return StorageStatus.CapacityExceeded;
                Validate(workspace);
                var current = PrimaryUnchanged() ? StorageStatus.Ready : Read().Status;
                if (current == StorageStatus.Invalid || current == StorageStatus.Incompatible)
                    return current;
                resultWriter.Select(workspace.LatestSimulation);
                var bytes = Encoding.UTF8.GetBytes(ClientJson.Write(workspace, resultWriter));
                if (bytes.Length > LimitBytes)
                    return StorageStatus.CapacityExceeded;

                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(filePath))
                {
                    string backup = current == StorageStatus.Recovered
                        ? filePath + ".damaged-" + Guid.NewGuid().ToString("N")
                        : BackupPath;
                    File.Replace(temporary, filePath, backup);
                }
                else
                {
                    File.Move(temporary, filePath);
                }
                validatedPrimary = bytes;
                return StorageStatus.Saved;
            }
            catch (Exception error) when (IsReadError(error) || error is NotSupportedException)
            {
                return StorageStatus.WriteFailed;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // Check the actual bytes, including external edits with an unchanged timestamp.
        // Only a previously validated primary can skip the expensive JSON round-trip.
        bool PrimaryUnchanged()
        {
            if (validatedPrimary == null) return false;
            try
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length != validatedPrimary.Length) return false;
                    var buffer = new byte[65536];
                    int offset = 0;
                    while (offset < validatedPrimary.Length)
                    {
                        int count = stream.Read(buffer, 0, Math.Min(buffer.Length, validatedPrimary.Length - offset));
                        if (count == 0) return false;
                        for (int i = 0; i < count; i++)
                            if (buffer[i] != validatedPrimary[offset + i]) return false;
                        offset += count;
                    }
                    return stream.ReadByte() == -1;
                }
            }
            catch (Exception error) when (IsReadError(error)) { return false; }
        }

        // Completed observations are immutable. Reuse their JSON when only the editable
        // workspace changes, while keeping the existing single-file format and validation.
        sealed class LatestResultWriter : JsonConverter
        {
            SimulationResult latest;
            string json;

            internal void Select(SimulationResult result)
            {
                if (ReferenceEquals(latest, result)) return;
                latest = result;
                json = null;
            }

            // Prepare the result once during the existing workspace load, before the
            // editor becomes interactive. New results are prepared on their first save.
            internal void Prime()
            {
                if (latest == null || json != null) return;
                try
                {
                    string serialized = ClientJson.Write(latest);
                    if (serialized.Length <= LimitBytes) json = serialized;
                }
                catch (Exception error) when (IsReadError(error) || error is NotSupportedException)
                {
                    // A cache miss must not turn a successfully loaded workspace into a failure.
                    // A later save still reports its actual serialization status.
                }
            }

            public override bool CanConvert(Type type) => type == typeof(SimulationResult);
            public override bool CanRead => false;
            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer) =>
                throw new NotSupportedException();

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                if (!ReferenceEquals(value, latest))
                {
                    writer.WriteRawValue(ClientJson.Write(value));
                    return;
                }
                string serialized = json ?? ClientJson.Write(value);
                if (serialized.Length <= LimitBytes) json = serialized;
                writer.WriteRawValue(serialized);
            }
        }

        static LocalWorkspace ReadFile(string path, out byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > LimitBytes)
                    throw new InvalidDataException("Workspace exceeds its storage limit");
                bytes = new byte[(int)stream.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new InvalidDataException("Workspace changed while reading");
                    offset += count;
                }
                if (stream.ReadByte() != -1) throw new InvalidDataException("Workspace changed while reading");
                using (var input = new StreamReader(new MemoryStream(bytes, false), Encoding.UTF8))
                using (var json = new JsonTextReader(input) { MaxDepth = 64, DateParseHandling = DateParseHandling.None })
                {
                    var document = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (json.Read())
                        throw new InvalidDataException("Trailing JSON in workspace");
                    Migrate(document);
                    var workspace = document.ToObject<LocalWorkspace>(ClientJson.Create());
                    Validate(workspace);
                    return workspace;
                }
            }
        }

        static void Migrate(JObject document)
        {
            if (document.GetValue("graph", StringComparison.OrdinalIgnoreCase) is JObject graph &&
                graph.GetValue("yAxisAttributes", StringComparison.OrdinalIgnoreCase) is JArray y)
            {
                var oldX = graph.GetValue("axisAttributes", StringComparison.OrdinalIgnoreCase);
                if (oldX == null || oldX is JArray)
                {
                    if (oldX != null) ((JProperty)oldX.Parent).Remove();
                    var x = oldX as JArray;
                    graph["AxisAttributes"] = x == null || x.Count == 0 || y.Count == 0 ? new JArray() :
                        new JArray(x.Concat(y).Distinct(JToken.EqualityComparer).Select(value => value.DeepClone()));
                    ((JProperty)y.Parent).Remove();
                }
            }
            var token = document.GetValue("schemaVersion", StringComparison.OrdinalIgnoreCase);
            if (token?.Type == JTokenType.Integer && token.Value<long>() > LocalWorkspace.CurrentSchema)
                throw new FutureSchema();
            if (token == null || token.Type == JTokenType.Integer && token.Value<int>() == 0)
            {
                // Prototype v0 stored the same named fields with an optional version.
                if (document.GetValue("graph", StringComparison.OrdinalIgnoreCase) == null)
                    throw new InvalidDataException("Legacy workspace requires graph settings");
                if (token != null)
                    ((JProperty)token.Parent).Remove();
                document["SchemaVersion"] = LocalWorkspace.CurrentSchema;
                return;
            }
            if (token.Type != JTokenType.Integer || token.Value<long>() < 1)
                throw new InvalidDataException("Invalid workspace schema");
            if (new[] { "Graph", "Presets", "Results", "ComparisonResults" }
                .Any(key => document.GetValue(key, StringComparison.OrdinalIgnoreCase) == null))
                throw new InvalidDataException("Incomplete workspace");
            if (token.Value<long>() == 1)
                token.Replace(new JValue(LocalWorkspace.CurrentSchema));
        }

        static void Validate(LocalWorkspace data)
        {
            if (data == null || data.SchemaVersion != LocalWorkspace.CurrentSchema || !ValidGraph(data.Graph) ||
                data.SimulatorCaliber != null && !ValidLabel(data.SimulatorCaliber) ||
                !ValidRequest(data.Draft) || data.Presets == null || data.Results == null || data.ComparisonResults == null ||
                data.Presets.Count > MaximumPresets || data.Results.Count > MaximumResults ||
                data.SimulationChart?.Series == null || data.SimulationChart.Series.Count > 8192 ||
                data.SimulationChart.Series.Keys.Any(key => !ValidLabel(key)) ||
                data.LatestSimulation != null && !IsCompleted(data.LatestSimulation) ||
                data.Presets.Any(preset => preset == null || !ValidLabel(preset.Id) || !ValidLabel(preset.Name) ||
                    preset.Request == null || !ValidRequest(preset.Request)) ||
                data.Presets.Select(preset => preset.Id).Distinct().Count() != data.Presets.Count ||
                data.Results.Any(result => result == null || !ValidLabel(result.Id) || !IsCompleted(result.Result)) ||
                data.Results.Select(result => result.Id).Distinct().Count() != data.Results.Count ||
                !ValidList(data.ComparisonResults))
                throw new InvalidDataException("Invalid AmmoGraph workspace");
        }

        static bool ValidGraph(GraphPreferences graph) => graph?.Viewport != null &&
            Finite(graph.Viewport.Scale) && graph.Viewport.Scale > 0 && Finite(graph.Viewport.X) && Finite(graph.Viewport.Y) &&
            graph.TableHeight > 0 && graph.TableWidth > 0 && ValidLabel(graph.XAxis) && ValidLabel(graph.YAxis) && ValidLabel(graph.SortKey) &&
            graph.PersonalCaliberNames != null && graph.PersonalCaliberNames.Count <= 4096 &&
            graph.PersonalCaliberNames.All(entry => ValidLabel(entry.Key) && ValidLabel(entry.Value)) &&
            new[] { graph.Calibers, graph.AxisAttributes, graph.ExcludedMagazines, graph.TooltipAttributes, graph.DetailAttributes, graph.Columns,
                graph.ExcludedCalibers, graph.ExcludedTemplates, graph.IncludedDefaultCalibers, graph.IncludedDefaultTemplates }.All(ValidList);

        static bool ValidList(string[] values) => values != null && values.Length <= 8192 && values.All(ValidLabel);
        static bool ValidLabel(string text) => !string.IsNullOrWhiteSpace(text) && text.Length <= 256;
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        static bool ValidRequest(SimulationRequest request) =>
            request == null || (request.FiringOrder.All(ValidLabel) && (request.HitZone == null || ValidLabel(request.HitZone)) &&
                request.TargetWellFormed &&
                Finite(request.PelletHitPercent) && request.PelletHitPercent >= 0 && request.PelletHitPercent <= 100 &&
                Enum.IsDefined(typeof(ImpactApproach), request.Approach) &&
                (request.MagazineTemplate == null || ValidLabel(request.MagazineTemplate)) &&
                (!request.ImportedMagazineCapacity.HasValue || request.ImportedMagazineCapacity > 0) &&
                ValidPattern(request.EditorPattern) && (request.NativePattern == null || request.EditorPattern == null &&
                    (request.NativePattern.HasRepeatingAmmo || request.FiringOrder.Count == 0) &&
                    request.NativePattern.Cells.All(cell => cell == null || ValidLabel(cell.Template))) && request.Equipment.All(ValidEquipment));

        static bool ValidPattern(MagazinePattern pattern) => pattern == null ||
            pattern.Loaded >= 0 && pattern.Loaded <= EditorDraft.MaximumGeneratedRounds &&
            pattern.Start.Concat(pattern.Middle).Concat(pattern.End).All(group =>
                group != null && ValidLabel(group.Template) && group.Count > 0 && group.Count <= EditorDraft.MaximumGeneratedRounds);

        static bool ValidEquipment(EquipmentSpec item) => item != null && ValidLabel(item.Slot) && ValidLabel(item.Template) &&
            new[] { item.Durability, item.MaxDurability, item.OriginalMaxDurability }.All(value => !value.HasValue || Finite(value.Value)) &&
            (item.RepairBuff == null || ValidLabel(item.RepairBuff.Rarity) && Finite(item.RepairBuff.DamageMultiplier) &&
                Finite(item.RepairBuff.ThresholdDurability)) && item.Children.All(ValidEquipment);

        internal static bool IsCompleted(SimulationResult result)
        {
            if (result?.Status != SimulationStatus.Completed || result.Request == null || !ValidLabel(result.Request.HitZone) ||
                !ValidRequest(result.Request) || !ValidLabel(result.Adapter) || string.IsNullOrWhiteSpace(result.LoadedDataProvenance) ||
                !ValidLabel(result.ReferencePose) || result.Runs.Count != result.Request.RunCount)
                return false;
            for (int index = 0; index < result.Runs.Count; index++)
            {
                var run = result.Runs[index];
                if (run?.Status != SimulationStatus.Completed || run.Index != index + 1 ||
                    run.Cartridges.Count == 0 || run.Cartridges.Count > result.Request.FiringOrder.Count)
                    return false;
                for (int shot = 0; shot < run.Cartridges.Count; shot++)
                {
                    var observed = run.Cartridges[shot];
                    if (observed == null || observed.Index != shot + 1 || observed.Template != result.Request.FiringOrder[shot] ||
                        !Finite(observed.HealthBefore) || !Finite(observed.HealthAfter) || !observed.Alive && shot != run.Cartridges.Count - 1 ||
                        observed.Impacts.Any(hit => hit == null || !Finite(hit.AppliedHealthLoss) || !Finite(hit.IncomingDamage)) ||
                        observed.Body.Any(part => part == null || !ValidLabel(part.Part) || !Finite(part.Current)) ||
                        observed.Projectiles.Any(projectile => projectile == null || !Enum.IsDefined(typeof(ProjectileDisposition), projectile.Disposition)) ||
                        observed.Armor.Any(part => part == null || !ValidLabel(part.Template) || !ValidLabel(part.SlotPath) ||
                            !Finite(part.Before) || !Finite(part.After) || !Finite(part.Max) || !Finite(part.OriginalMax)))
                        return false;
                    if (result.MeasuredArmorContacts && !ValidContacts(observed))
                        return false;
                }
                if (!run.DeathShot.HasValue && run.Cartridges.Count != result.Request.FiringOrder.Count)
                    return false;
            }
            return true;
        }

        static bool ValidContacts(CartridgeResult shot)
        {
            HashSet<(string, string)> equipped = null;
            foreach (var hit in shot.Impacts)
            {
                HashSet<int> order = null;
                foreach (var piece in hit.Armor)
                {
                    if (piece == null) return false;
                    if (!piece.ContactOrder.HasValue) continue;
                    if (equipped == null)
                        equipped = new HashSet<(string, string)>(shot.Armor.Select(armor => (armor.SlotPath, armor.Template)));
                    if (order == null) order = new HashSet<int>();
                    int index = piece.ContactOrder.Value;
                    if (!hit.Applied || index < 1 || index > hit.Armor.Count || !order.Add(index) ||
                        !equipped.Contains((piece.SlotPath, piece.Template)))
                        return false;
                }
                if (order != null && order.Max() != order.Count)
                    return false;
            }
            return true;
        }

        static bool IsReadError(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is JsonException || error is FormatException || error is OverflowException || error is ArgumentException ||
            error is InvalidOperationException || error is NullReferenceException;

        sealed class FutureSchema : Exception { }
    }
}
