using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal enum DiagnosticWork
    {
        ApplicationTick, CharacterTick, GraphTick, EditorTick, ProtectionRebuild, VirtualRows, RootSlice, RootStep,
        CatalogFilter, DescribeCandidate, RootSort, ItemFactory, Compatibility, DetachedEquipment, Characteristics, IconLookup, ProtectionArtwork, ProtectionCards, IconCapture,
        NativeFlightSlice, NativeFlightOperation,
        Count
    }

    internal enum IconObservation
    {
        Hit, CacheMiss, CreatorUnavailable, TemplateUnavailable, RejectedTemplate, HashFailure,
        RaidIcon, SpriteUnavailable, ConfiguredHashDiffers, ConfiguredHashMatches, ConfiguredProbeUnavailable,
        DiskHit, DiskMemoryHit, DiskMiss, DiskFailure, Cancelled, Eviction, CapacityLimited,
        Authored, Generated, NativeMemoryHit, NativeFailure, NativeUnsupported, Count
    }

    internal sealed class RuntimeDiagnostics : IDisposable
    {
        const int FrameCapacity = 4096;
        const int MaximumSamples = 1440;
        const int MaximumLifecycleLines = 2048;
        internal static RuntimeDiagnostics Current { get; private set; }

        readonly DiagnosticSettings settings;
        readonly Action<string> log;
        readonly long started = Stopwatch.GetTimestamp();
        readonly string session = Guid.NewGuid().ToString("N").Substring(0, 12);
        readonly float[] frames;
        readonly FrameTiming[] timing;
        readonly WorkValue[] operations;
        readonly int[] iconCounts;
        readonly List<AsyncOperation> previewUnloads = new List<AsyncOperation>();
        readonly List<ReferenceTargetPreview> characterPreviews = new List<ReferenceTargetPreview>(1);
        int referenceDrained, referenceFailedDrains, slotCheckouts, slotReturns, referenceRenders, referenceRenderAttempts;
        double referenceRenderMs, referenceRenderPeakMs, referenceDepthMs;
        int referenceDepthChecks;
        readonly List<Transform> ownedTransforms = new List<Transform>();
        readonly HashSet<string> nativeCompatibility = new HashSet<string>(StringComparer.Ordinal);
        Process process;
        StreamWriter journal;
        TimeSpan? lastCpu;
        long sampledAt;
        string state;
        int frameCount, sampleCount, lifecycleLines, previewActive;
        bool stateChanged, seenAddon, timingRequested, timingUnavailable, processCountersUnavailable;
        double sampleMilliseconds;
        int[] catalogBuckets;
        long rootWindowFrames;
        DiagnosticWork longestCatalogOperation;
        long longestCatalogTicks;

        struct WorkValue { internal int Count; internal long Total, Maximum; }
        internal struct Scope : IDisposable
        {
            readonly RuntimeDiagnostics owner;
            readonly DiagnosticWork metric;
            readonly long begun;
            internal Scope(RuntimeDiagnostics owner, DiagnosticWork metric)
            {
                this.owner = owner;
                this.metric = metric;
                begun = Stopwatch.GetTimestamp();
            }
            public void Dispose()
            {
                if (owner != null) owner.Record(metric, Stopwatch.GetTimestamp() - begun);
            }
        }

        internal RuntimeDiagnostics(DiagnosticSettings settings, string configDirectory, Action<string> log)
        {
            this.settings = settings;
            this.log = log;
            if (settings.Performance || settings.Resources || settings.Icons)
            {
                frames = settings.Performance ? new float[FrameCapacity] : null;
                timing = settings.Performance ? new FrameTiming[1] : null;
                operations = settings.Performance ? new WorkValue[(int)DiagnosticWork.Count] : null;
                iconCounts = settings.Icons ? new int[(int)IconObservation.Count] : null;
            }
            sampledAt = started;
            if (settings.Performance || settings.Lifecycle)
            {
                try { process = Process.GetCurrentProcess(); }
                catch (Exception error) when (error is InvalidOperationException || error is NotSupportedException)
                {
                    processCountersUnavailable = true;
                }
            }
            if (settings.Lifecycle || SamplesEnabled)
            {
                try
                {
                    var folder = Path.Combine(configDirectory, "AmmoGraph.Diagnostics");
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + session + ".log");
                    journal = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                        new UTF8Encoding(false)) { AutoFlush = true };
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    log("AmmoGraph diagnostics journal unavailable (" + error.GetType().Name + ")");
                }
                Write($"session build={DiagnosticSettings.Build} mode={settings.Mode} pid={process?.Id.ToString() ?? "unavailable"} " +
                    $"unity={Application.unityVersion} utc={DateTime.UtcNow:O} interval_s={settings.Interval} lifecycle={settings.Lifecycle} " +
                    $"performance={settings.Performance} resources={settings.Resources} icons={settings.Icons}");
                if (settings.Lifecycle) Write(UnityModule());
            }
            Current = this;
        }

        string UnityModule()
        {
            const string unavailable = "unity_module base=unavailable size=unavailable";
            try
            {
                if (process == null) return unavailable;
                foreach (ProcessModule module in process.Modules)
                    if (string.Equals(module.ModuleName, "UnityPlayer.dll", StringComparison.OrdinalIgnoreCase))
                        return FormattableString.Invariant($"unity_module base=0x{module.BaseAddress.ToInt64():X} size=0x{module.ModuleMemorySize:X}");
            }
            catch (Exception error) when (error is InvalidOperationException || error is NotSupportedException ||
                error is System.ComponentModel.Win32Exception) { }
            return unavailable;
        }

        internal bool SamplesEnabled => settings.Performance || settings.Resources || settings.Icons;
        readonly Dictionary<string, float> pickFailures = new Dictionary<string, float>(32);
        internal bool TraceReferencePicks => settings.Lifecycle && lifecycleLines < MaximumLifecycleLines;

        internal void ReferencePickRejected(ReferencePickReport report, string configuration, Vector2? uv = null, float? yaw = null)
        {
            if (!TraceReferencePicks) return;
            var renderer = report.UnknownRenderer ?? report.Surface?.Renderer;
            string key = report.Reason + "|" + configuration + "|" + renderer?.name;
            float now = Time.unscaledTime;
            if (pickFailures.TryGetValue(key, out float last) && now - last < 5f) return;
            if (pickFailures.Count >= 64 && !pickFailures.ContainsKey(key))
            {
                string oldest = pickFailures.OrderBy(entry => entry.Value).First().Key;
                pickFailures.Remove(oldest);
            }
            pickFailures[key] = now;
            var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer?.GetComponent<MeshFilter>()?.sharedMesh;
            string detail = report.UnknownRenderer != null ? ReferenceSurface.Describe(renderer, mesh) :
                report.Surface?.Diagnostics(report.Triangle) ?? "";
            Event(FormattableString.Invariant($"reference_pick rejected reason={report.Reason} depth={report.Depth} uv={uv?.ToString("F5")} yaw={yaw:F1} equipment=[{configuration}] visual_m={report.VisualDistance:F4} native_m={report.BodyDistance:F4} native_shape=[{report.Body}] other_shape=[{report.OtherBody}] {detail}"));
        }

        internal bool TrackResources => settings.Resources;
        internal bool TraceIcons => settings.Icons;
        internal static Scope Measure(DiagnosticWork metric)
        {
            var owner = Current;
            return owner?.operations == null ? default : new Scope(owner, metric);
        }

        static double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;
        internal static double Elapsed(long start) => Milliseconds(Stopwatch.GetTimestamp() - start);

        internal void Event(string message, double? duration = null, bool essential = false)
        {
            if (!settings.Lifecycle || !essential && lifecycleLines >= MaximumLifecycleLines) return;
            lifecycleLines++;
            Write(duration.HasValue ? message + FormattableString.Invariant($" elapsed_ms={duration:F3}") : message);
        }

        internal void NativeCompatibility(string details)
        {
            if (nativeCompatibility.Count < 16 && nativeCompatibility.Add(details))
                Event("native compatibility " + details);
        }

        void Write(string message)
        {
            string line = FormattableString.Invariant($"AmmoGraph-D session={session} t_ms={Elapsed(started):F3} {message}");
            if (journal != null)
            {
                try { journal.WriteLine(line); }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is UnauthorizedAccessException)
                {
                    log("AmmoGraph diagnostics journal write failed (" + error.GetType().Name + ")");
                    CloseJournal();
                }
            }
            log(line);
        }

        void Record(DiagnosticWork metric, long elapsed)
        {
            ref var value = ref operations[(int)metric];
            value.Count++;
            value.Total += elapsed;
            value.Maximum = Math.Max(value.Maximum, elapsed);
            if (catalogBuckets != null && metric >= DiagnosticWork.CatalogFilter && metric <= DiagnosticWork.ItemFactory &&
                elapsed > longestCatalogTicks)
            {
                longestCatalogTicks = elapsed;
                longestCatalogOperation = metric;
            }
        }

        internal void BeginCatalog()
        {
            if (operations == null) return;
            catalogBuckets = new int[5];
            rootWindowFrames = 0;
            longestCatalogTicks = 0;
        }

        internal void CatalogSlice(double milliseconds, bool finished)
        {
            if (catalogBuckets == null) return;
            rootWindowFrames++;
            int bucket = milliseconds < 2 ? 0 : milliseconds < 5 ? 1 : milliseconds < 10 ? 2 : milliseconds < 25 ? 3 : 4;
            catalogBuckets[bucket]++;
            if (!finished) return;
            string operation = longestCatalogTicks > 0 ? longestCatalogOperation.ToString() : "unavailable";
            Write(FormattableString.Invariant($"catalog slices={rootWindowFrames} bins_ms_lt2_lt5_lt10_lt25_ge25={string.Join(",", catalogBuckets)} longest_measured_operation={operation} operation_max_ms={Milliseconds(longestCatalogTicks):F3}"));
            catalogBuckets = null;
        }

        internal void Icon(IconObservation outcome)
        {
            if (iconCounts != null) iconCounts[(int)outcome]++;
        }

        internal static void PreviewOpened()
        {
            if (Current?.TrackResources == true) Current.previewActive++;
        }

        internal static void PreviewClosed(AsyncOperation unload)
        {
            var owner = Current;
            if (owner?.TrackResources != true) return;
            owner.previewActive = Math.Max(0, owner.previewActive - 1);
            owner.previewUnloads.RemoveAll(operation => operation.isDone);
            if (unload == null || unload.isDone) return;
            if (owner.previewUnloads.Count < 32) owner.previewUnloads.Add(unload);
            else owner.previewCountIncomplete = true;
        }

        internal void ReferenceOpened(ReferenceTargetPreview preview)
        {
            characterPreviews.Add(preview);
            Event("reference_preview opened");
        }

        internal void ReferenceClosing(ReferenceTargetPreview preview) =>
            Event($"reference_preview logical_close loads={preview.PendingLoads} leases={preview.DependencyLeases}");

        internal void ReferenceDrained(ReferenceTargetPreview preview)
        {
            if (!characterPreviews.Remove(preview)) return;
            slotCheckouts += preview.SlotCheckouts;
            slotReturns += preview.SlotReturns;
            referenceRenders += preview.DrawCount;
            referenceDepthChecks += preview.DepthChecks;
            referenceDepthMs += preview.DepthMilliseconds;
            referenceRenderAttempts += preview.DrawAttempts;
            referenceRenderMs += preview.TotalDrawMilliseconds;
            referenceRenderPeakMs = Math.Max(referenceRenderPeakMs, preview.PeakDrawMilliseconds);
            bool drained = !preview.OwnsScene && !preview.Unloading && preview.DependencyLeases == 0;
            if (drained) referenceDrained++;
            else referenceFailedDrains++;
            Event($"reference_preview drain_finished drained={drained} scenes={(preview.OwnsScene ? 1 : 0)}" +
                $" leases={preview.DependencyLeases} checkouts={preview.SlotCheckouts} returns={preview.SlotReturns}");
        }

        bool previewCountIncomplete;

        internal void Frame(ClientApplication app, CharacterTabs tabs)
        {
            if (!SamplesEnabled || sampleCount >= MaximumSamples) return;
            string visible = tabs?.View?.DiagnosticUiState;
            seenAddon |= visible != null;
            string current = visible ?? (app?.Game.Context == ClientGameContext.MainMenu ? seenAddon ? "MainMenuAfterAddon" : "MainMenu" :
                app?.Game.Context == ClientGameContext.Character ? app.Game.CharacterTab ?? "Character" :
                app?.Game.Context.ToString() ?? "Unavailable");
            if (current != state)
            {
                stateChanged |= state != null;
                state = current;
                Event("ui state=" + state);
            }
            if (frames != null) frames[frameCount++ % frames.Length] = Time.unscaledDeltaTime * 1000f;
            long now = Stopwatch.GetTimestamp();
            if (Milliseconds(now - sampledAt) < settings.Interval * 1000) return;
            var report = new StringBuilder(800);
            report.Append(FormattableString.Invariant($"sample state={state} mixed_states={stateChanged} seconds={Milliseconds(now - sampledAt) / 1000:F3}"));
            if (frames != null) AppendPerformance(report, now);
            if (settings.Resources)
            {
                previewUnloads.RemoveAll(operation => operation.isDone);
                ownedTransforms.Clear();
                int ownedObjects = tabs?.CountOwnedObjects(ownedTransforms) ?? 0;
                ownedTransforms.Clear();
                report.Append($" owned_ui_objects={ownedObjects} character_lease={(tabs?.Attached == true ? 1 : 0)}" +
                    $" reference_pending={app?.PendingReferenceRequests ?? 0} workspace_writes_pending={app?.PendingWorkspaceWrites ?? 0}" +
                    $" {tabs?.View?.Editor?.LifecycleState ?? "Inspect windows=0, popup=False, parent popups=0"}" +
                    $" preview_instances={characterPreviews.Count(preview => !preview.IsClosing)}" +
                    $" preview_draining={characterPreviews.Count(preview => preview.IsClosing)} preview_drained={referenceDrained} preview_failed_drains={referenceFailedDrains}" +
                    $" preview_scenes={previewActive + characterPreviews.Count(preview => preview.OwnsScene)}" +
                    $" preview_unloads={previewUnloads.Count + characterPreviews.Count(preview => preview.Unloading)} preview_unload_count_incomplete={previewCountIncomplete || referenceFailedDrains > 0}" +
                    $" preview_cameras={characterPreviews.Sum(preview => preview.Cameras)} preview_lights={characterPreviews.Sum(preview => preview.Lights)}" +
                    $" preview_render_textures={characterPreviews.Sum(preview => preview.RenderTextures)} preview_pending_loads={characterPreviews.Sum(preview => preview.PendingLoads)}" +
                    $" preview_dependency_leases={characterPreviews.Sum(preview => preview.DependencyLeases)} preview_transitive_leases=unavailable" +
                    $" preview_slot_pool_checkouts={slotCheckouts + characterPreviews.Sum(preview => preview.SlotCheckouts)}" +
                    $" preview_slot_pool_returns={slotReturns + characterPreviews.Sum(preview => preview.SlotReturns)}" +
                    $" preview_geometry_proxies={characterPreviews.Sum(preview => preview.GeometryProxies)} preview_owned_meshes={characterPreviews.Sum(preview => preview.OwnedMeshes)}" +
                    $" preview_overlay_materials={characterPreviews.Sum(preview => preview.OverlayMaterials)} preview_overlay_buffers={characterPreviews.Sum(preview => preview.OverlayBuffers)}" +
                    $" preview_renders={referenceRenders + characterPreviews.Sum(preview => preview.DrawCount)}" +
                    $" preview_depth_checks={referenceDepthChecks + characterPreviews.Sum(preview => preview.DepthChecks)}" +
                    FormattableString.Invariant($" preview_depth_ms={referenceDepthMs + characterPreviews.Sum(preview => preview.DepthMilliseconds):F3}") +
                    $" preview_render_attempts={referenceRenderAttempts + characterPreviews.Sum(preview => preview.DrawAttempts)}" +
                    FormattableString.Invariant($" preview_render_ms={referenceRenderMs + characterPreviews.Sum(preview => preview.TotalDrawMilliseconds):F3} preview_render_peak_ms={Math.Max(referenceRenderPeakMs, characterPreviews.Select(preview => preview.PeakDrawMilliseconds).DefaultIfEmpty().Max()):F3}") +
                    " other_mod_resources=unavailable");
            }
            if (iconCounts != null)
            {
                report.Append($" addon_icon_pending={GraphItemArt.Pending} addon_icon_reads={GraphItemArt.OutstandingReads}" +
                    $" addon_icon_owned_sprites={GraphItemArt.OwnedSprites} addon_icon_owned_textures={GraphItemArt.OwnedSprites}" +
                    $" addon_icon_native_busy={NativeItemArt.Busy} addon_icon_asset_leases={NativeItemArt.AssetLeases}" +
                    $" addon_icon_models={NativeItemArt.Models}");
                for (int i = 0; i < iconCounts.Length; i++)
                    report.Append(FormattableString.Invariant($" icon_{(IconObservation)i}={iconCounts[i]}"));
                Array.Clear(iconCounts, 0, iconCounts.Length);
            }
            sampledAt = now;
            frameCount = 0;
            stateChanged = false;
            sampleCount++;
            Write(report.ToString());
            sampleMilliseconds = Elapsed(now);
        }

        void AppendPerformance(StringBuilder report, long now)
        {
            int captured = Math.Min(frameCount, frames.Length);
            Array.Sort(frames, 0, captured);
            report.Append(FormattableString.Invariant($" frames_sampled={captured} frames_seen={frameCount} frame_p50_ms={Quantile(captured, .5):F3} frame_p95_ms={Quantile(captured, .95):F3} frame_max_ms={Quantile(captured, 1):F3} managed_b={GC.GetTotalMemory(false)} previous_sample_total_ms={sampleMilliseconds:F3}"));
            try
            {
                if (process == null || processCountersUnavailable) report.Append(" cpu_pct=unavailable rss_b=unavailable");
                else
                {
                    process.Refresh();
                    var cpu = process.TotalProcessorTime;
                    double? percent = lastCpu.HasValue && cpu > TimeSpan.Zero && cpu >= lastCpu.Value
                        ? (cpu - lastCpu.Value).TotalMilliseconds * 100 / Milliseconds(now - sampledAt) : (double?)null;
                    report.Append(" cpu_pct=").Append(Format(percent));
                    long workingSet = process.WorkingSet64;
                    report.Append(" rss_b=").Append(workingSet > 0 ? workingSet.ToString(CultureInfo.InvariantCulture) : "unavailable");
                    lastCpu = cpu;
                }
            }
            catch (Exception error) when (error is InvalidOperationException || error is NotSupportedException || error is System.ComponentModel.Win32Exception)
            {
                processCountersUnavailable = true;
                report.Append(" cpu_pct=unavailable rss_b=unavailable");
            }
            double? main = null, gpu = null;
            if (!timingUnavailable)
            {
                try
                {
                    if (FrameTimingManager.IsFeatureEnabled())
                    {
                        if (timingRequested && FrameTimingManager.GetLatestTimings(1, timing) > 0)
                        {
                            if (timing[0].cpuMainThreadFrameTime > 0) main = timing[0].cpuMainThreadFrameTime;
                            if (timing[0].gpuFrameTime > 0) gpu = timing[0].gpuFrameTime;
                        }
                        FrameTimingManager.CaptureFrameTimings();
                        timingRequested = true;
                    }
                }
                catch (Exception error) when (error is NotSupportedException || error is MissingMethodException)
                {
                    timingUnavailable = true;
                }
            }
            report.Append(" main_frame_snapshot_ms=").Append(Format(main)).Append(" gpu_frame_snapshot_ms=").Append(Format(gpu));
            for (int i = 0; i < operations.Length; i++)
            {
                var value = operations[i];
                if (value.Count != 0)
                    report.Append(FormattableString.Invariant($" {(DiagnosticWork)i}={value.Count}/{Milliseconds(value.Total):F3}/{Milliseconds(value.Maximum):F3}"));
            }
            Array.Clear(operations, 0, operations.Length);
        }

        float Quantile(int count, double fraction) => count == 0 ? float.NaN : frames[Math.Max(0, (int)Math.Ceiling(count * fraction) - 1)];
        static string Format(double? value) => value.HasValue ? value.Value.ToString("F3", CultureInfo.InvariantCulture) : "unavailable";

        void CloseJournal()
        {
            try { journal?.Dispose(); }
            catch (IOException) { }
            finally { journal = null; }
        }

        public void Dispose()
        {
            if (Current == this) Current = null;
            CloseJournal();
            process?.Dispose();
            previewUnloads.Clear();
            characterPreviews.Clear();
        }
    }
}
