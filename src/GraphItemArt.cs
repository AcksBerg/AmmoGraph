using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class GraphItemArt
    {
        const int Capacity = 64;
        const int MaximumPngBytes = 1024 * 1024;
        const int MaximumDimension = 512;
        const int MaximumReads = 2;
        readonly Dictionary<(string, bool), int?> pristine = new Dictionary<(string, bool), int?>();
        readonly Dictionary<string, int?> configured = new Dictionary<string, int?>(StringComparer.Ordinal);
        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        readonly HashSet<EditorThumbnail> visibility = new HashSet<EditorThumbnail>();
        readonly HashSet<EditorThumbnail> waiting = new HashSet<EditorThumbnail>();
        readonly Dictionary<EditorThumbnail, Entry> connected = new Dictionary<EditorThumbnail, Entry>();
        static int diskReads;
        internal static int Pending { get; private set; }
        internal static int OwnedSprites { get; private set; }
        internal static int OutstandingReads => Volatile.Read(ref diskReads);
        long age;

        sealed class Entry
        {
            internal long Age;
            internal readonly int Id;
            internal readonly HashSet<EditorThumbnail> Consumers = new HashSet<EditorThumbnail>();
            internal Sprite Sprite;
            internal Texture2D Texture;
            internal NativeItemArt Art;
            internal string Path;
            internal Func<Item> Create;
            internal CancellationTokenSource Cancellation;
            internal Task<byte[]> Read;
            internal bool Pending;
            internal Entry(int id) { Id = id; }
        }

        internal void ScheduleVisibility(EditorThumbnail view) => visibility.Add(view);

        internal void Forget(EditorThumbnail view)
        {
            visibility.Remove(view);
            Disconnect(view);
        }

        internal void Connect(EditorThumbnail view)
        {
            if (!connected.ContainsKey(view) && !view.HasSprite) waiting.Add(view);
        }

        internal void Disconnect(EditorThumbnail view)
        {
            waiting.Remove(view);
            if (!connected.TryGetValue(view, out var entry)) return;
            connected.Remove(view);
            entry.Consumers.Remove(view);
            if (entry.Consumers.Count == 0 && entry.Pending)
            {
                Finish(entry);
                entries.Remove(entry.Id);
            }
        }

        internal void Tick()
        {
            foreach (var view in visibility)
                if (view != null && view.isActiveAndEnabled) view.ApplyVisibility();
            visibility.Clear();
            if (waiting.Count == 0 && Pending == 0) return;
            using (RuntimeDiagnostics.Measure(DiagnosticWork.IconLookup))
            {
                // Both detached EFT item construction and Unity PNG decoding run here on the UI thread.
                foreach (var view in waiting.Take(4).ToArray())
                {
                    waiting.Remove(view);
                    if (view == null || !view.isActiveAndEnabled) continue;
                    Attach(view);
                }
                var decoded = entries.Values.FirstOrDefault(entry => entry.Read?.IsCompleted == true);
                if (decoded != null)
                    Publish(decoded, decoded.Read.Status == TaskStatus.RanToCompletion ? decoded.Read.Result : null);

                // Count completed buffers that are still waiting for the next main-thread decode.
                int outstanding = entries.Values.Count(entry => entry.Read != null);
                foreach (var entry in entries.Values)
                {
                    if (outstanding >= MaximumReads || Volatile.Read(ref diskReads) >= MaximumReads) break;
                    if (entry.Path == null || entry.Read != null) continue;
                    Start(entry);
                    outstanding++;
                }
                if (!NativeItemArt.Busy)
                {
                    var next = entries.Values.Where(entry => entry.Pending && entry.Path == null && entry.Cancellation == null)
                        .OrderByDescending(entry => entry.Age).FirstOrDefault();
                    if (next != null) AcquireNative(next);
                }
            }
        }

        void Attach(EditorThumbnail view)
        {
            if (!LocalTemplateData.NativeSupported || !Singleton<ItemIconCreator>.Instantiated || !Singleton<ItemFactory>.Instantiated)
            {
                Report(IconObservation.CreatorUnavailable);
                return;
            }
            int? hash = Resolve(view);
            if (!hash.HasValue) return;
            var creator = Singleton<ItemIconCreator>.Instance;
            if (creator.TryGetCachedIcon(hash.Value, out var icon))
            {
                if (icon != null && !icon.IsGeneratedInRaid && icon.Sprite != null)
                {
                    Report(IconObservation.Hit);
                    view.Show(icon.Sprite);
                    return;
                }
                Report(icon != null && icon.IsGeneratedInRaid ? IconObservation.RaidIcon : IconObservation.SpriteUnavailable);
            }
            else Report(IconObservation.CacheMiss);

            if (!entries.TryGetValue(hash.Value, out var entry))
            {
                if (entries.Count == Capacity)
                {
                    var oldest = entries.Where(pair => pair.Value.Consumers.Count == 0).OrderBy(pair => pair.Value.Age).FirstOrDefault();
                    if (oldest.Value == null) { Report(IconObservation.CapacityLimited); return; }
                    Release(oldest.Value);
                    entries.Remove(oldest.Key);
                    Report(IconObservation.Eviction);
                }
                entries.Add(hash.Value, entry = new Entry(hash.Value) { Create = DetachedFactory(view), Pending = true });
                Pending++;
                if (creator.TryGetIconPath(hash.Value, out var path) && !string.IsNullOrEmpty(path))
                    entry.Path = path;
                else Report(IconObservation.DiskMiss);
            }
            entry.Age = ++age;
            entry.Consumers.Add(view);
            connected.Add(view, entry);
            if (entry.Sprite != null)
                Report(entry.Art == null ? IconObservation.DiskMemoryHit : IconObservation.NativeMemoryHit);
            view.Show(entry.Sprite);
        }

        static Func<Item> DetachedFactory(EditorThumbnail view)
        {
            if (view.CreateConfigured != null) return view.CreateConfigured;
            var spec = view.Configuration?.ForArtwork();
            var create = view.Create;
            string template = view.Template;
            return spec == null
                ? (Func<Item>)(() => NativeBallisticsAdapter.CreateDetached(Singleton<ItemFactory>.Instance, template))
                : () => new VirtualEquipmentBuilder(create, false).CreatePresentation(spec);
        }

        int? Resolve(EditorThumbnail view)
        {
            if (!LocalTemplateData.Exists(view.Template))
            {
                Report(IconObservation.TemplateUnavailable);
                return null;
            }
            if (view.CreateConfigured != null) return ReadHash(view.CreateConfigured, true);
            if (view.Configuration == null) return PristineHash(view);
            string key = view.Configuration.VisualKey;
            if (!configured.TryGetValue(key, out int? actual))
            {
                actual = ReadHash(DetachedFactory(view), true);
                if (configured.Count == Capacity * 2) configured.Remove(configured.Keys.First());
                configured.Add(key, actual);
            }
            if (RuntimeDiagnostics.Current?.TraceIcons == true)
            {
                var hash = PristineHash(view);
                Report(!hash.HasValue || !actual.HasValue ? IconObservation.ConfiguredProbeUnavailable :
                    actual == hash ? IconObservation.ConfiguredHashMatches : IconObservation.ConfiguredHashDiffers);
            }
            return actual;
        }

        int? PristineHash(EditorThumbnail view)
        {
            var key = (view.Template, view.Equipment);
            if (!pristine.TryGetValue(key, out var hash))
            {
                hash = ReadHash(() => NativeBallisticsAdapter.CreateDetached(Singleton<ItemFactory>.Instance, view.Template), view.Equipment);
                if (pristine.Count == Capacity) pristine.Remove(pristine.Keys.First());
                pristine.Add(key, hash);
            }
            return hash;
        }

        static int? ReadHash(Func<Item> create, bool equipment)
        {
            try
            {
                var item = create();
                if (equipment || item is Ammo) return IconsHash.GetItemHash(item);
                Report(IconObservation.RejectedTemplate);
            }
            catch (Exception issue) when (!(issue is OutOfMemoryException)) { Report(IconObservation.HashFailure); }
            return null;
        }

        static void Start(Entry entry)
        {
            string path = entry.Path;
            entry.Cancellation = new CancellationTokenSource();
            var cancellation = entry.Cancellation.Token;
            Interlocked.Increment(ref diskReads);
            entry.Read = Task.Run(() =>
            {
                try { return ReadPng(path, cancellation); }
                catch (Exception issue) when (!(issue is OutOfMemoryException)) { return null; }
                finally { Interlocked.Decrement(ref diskReads); }
            });
        }

        static byte[] ReadPng(string path, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                long length = stream.Length;
                if (length < 33 || length > MaximumPngBytes) return null;
                var bytes = new byte[(int)length];
                for (int offset = 0; offset < bytes.Length;)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int count = stream.Read(bytes, offset, Math.Min(16384, bytes.Length - offset));
                    if (count == 0) return null;
                    offset += count;
                }
                int width = BigEndian(bytes, 16), height = BigEndian(bytes, 20);
                return BigEndian(bytes, 0) == unchecked((int)0x89504E47) && BigEndian(bytes, 4) == 0x0D0A1A0A &&
                    BigEndian(bytes, 8) == 13 && BigEndian(bytes, 12) == 0x49484452 &&
                    width > 0 && width <= MaximumDimension && height > 0 && height <= MaximumDimension ? bytes : null;
            }
        }

        static int BigEndian(byte[] bytes, int start) =>
            (bytes[start] << 24) | (bytes[start + 1] << 16) | (bytes[start + 2] << 8) | bytes[start + 3];

        static void Publish(Entry entry, byte[] png)
        {
            entry.Cancellation.Dispose();
            entry.Cancellation = null;
            entry.Path = null;
            entry.Read = null;
            if (png != null)
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (ImageConversion.LoadImage(texture, png, true))
                    {
                        entry.Sprite = IconCreatorBase<Item, ItemIcon>.CreateSprite(texture);
                        if (entry.Sprite != null)
                        {
                            entry.Texture = texture;
                            OwnedSprites++;
                            Report(IconObservation.DiskHit);
                        }
                    }
                }
                catch (Exception issue) when (!(issue is OutOfMemoryException)) { }
                finally { if (entry.Texture == null) UnityEngine.Object.Destroy(texture); }
            }
            if (entry.Sprite == null) Report(IconObservation.DiskFailure);
            else
            {
                Complete(entry);
                Show(entry);
            }
        }

        static async void AcquireNative(Entry entry)
        {
            using (var cancellation = new CancellationTokenSource())
            {
                entry.Cancellation = cancellation;
                NativeItemArt art = null;
                try
                {
                    art = await NativeItemArt.Acquire(entry.Id, entry.Create, cancellation.Token);
                    if (!entry.Pending || cancellation.IsCancellationRequested) return;
                    entry.Art = art;
                    entry.Sprite = art?.Sprite;
                    if (art?.Texture != null) OwnedSprites++;
                    art = null;
                    Show(entry);
                }
                catch (OperationCanceledException) { }
                catch (Exception issue) when (!(issue is OutOfMemoryException))
                {
                    Report(IconObservation.NativeFailure);
                    RuntimeDiagnostics.Current?.Event("Icon acquisition failure " + issue.GetType().Name);
                }
                finally
                {
                    art?.Dispose();
                    if (ReferenceEquals(entry.Cancellation, cancellation)) entry.Cancellation = null;
                    if (entry.Pending) Complete(entry);
                }
            }
        }

        static void Show(Entry entry)
        {
            foreach (var view in entry.Consumers) if (view != null) view.Show(entry.Sprite);
        }

        static void Complete(Entry entry)
        {
            entry.Pending = false;
            entry.Create = null;
            entry.Read = null;
            entry.Path = null;
            Pending--;
        }

        static void Finish(Entry entry)
        {
            if (!entry.Pending) return;
            var cancellation = entry.Cancellation;
            bool disk = entry.Path != null;
            Complete(entry);
            entry.Cancellation = null;
            try { cancellation?.Cancel(); }
            catch (AggregateException issue)
            {
                RuntimeDiagnostics.Current?.Event("Icon cancellation failure " + issue.GetBaseException().GetType().Name);
            }
            // The async native acquisition owns its source until its continuation settles.
            finally { if (disk) cancellation?.Dispose(); }
            Report(IconObservation.Cancelled);
        }

        static void Release(Entry entry)
        {
            Finish(entry);
            if (entry.Texture == null && entry.Art == null) return;
            foreach (var view in entry.Consumers) if (view != null) view.Show(null);
            if (entry.Texture != null || entry.Art?.Texture != null) OwnedSprites--;
            if (entry.Art != null) entry.Art.Dispose();
            else
            {
                UnityEngine.Object.Destroy(entry.Sprite);
                UnityEngine.Object.Destroy(entry.Texture);
            }
        }

        static void Report(IconObservation outcome) => RuntimeDiagnostics.Current?.Icon(outcome);

        internal void Clear()
        {
            foreach (var entry in entries.Values) Release(entry);
            connected.Clear();
            entries.Clear();
            visibility.Clear();
            waiting.Clear();
            pristine.Clear();
            configured.Clear();
        }
    }
}
