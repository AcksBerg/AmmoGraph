using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.DependencyManager;
using Diz.Jobs;
using Diz.Resources;
using EFT;
using EFT.AssetsManager;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AmmoGraph.Client
{
    // All entry points and continuations belong to the Unity thread. The two editor views share
    // this acquisition limit. Native cache entries and authored sprites stay under EFT ownership.
    internal sealed class NativeItemArt : IDisposable
    {
        internal static bool Busy { get; private set; }
        internal static int AssetLeases { get; private set; }
        internal static int Models { get; private set; }

        internal readonly Sprite Sprite;
        internal readonly Texture2D Texture;
        Action release;

        NativeItemArt(Sprite sprite, Texture2D texture = null, Action release = null)
        {
            Sprite = sprite;
            Texture = texture;
            this.release = release;
        }

        public void Dispose()
        {
            var cleanup = release;
            release = null;
            cleanup?.Invoke();
        }

        static bool CanAcquire => LocalTemplateData.NativeSupported &&
            CharacterAdmission.AllowsMenuArtwork &&
            Singleton<ItemIconCreator>.Instantiated && Singleton<ObjectsFactory>.Instantiated &&
            Singleton<IEasyAssets>.Instantiated;

        internal static Task<NativeItemArt> Acquire(int hash, Func<Item> create, CancellationToken token) =>
            AcquireCore(hash, create, token, null);

        internal static Task<NativeItemArt> AcquireScoped(int hash, Func<Item> create, CancellationToken token, NativeIconCheckout schedule) =>
            AcquireCore(hash, create, token, schedule);

        static async Task<NativeItemArt> AcquireCore(int hash, Func<Item> create, CancellationToken token, NativeIconCheckout schedule)
        {
            if (Busy || !CanAcquire || SynchronizationContext.Current == null) return Unsupported();
            var creator = Singleton<ItemIconCreator>.Instance;
            ItemIcon cached;
            if (creator.TryGetCachedIcon(hash, out cached) && cached != null && !cached.IsGeneratedInRaid && cached.Sprite != null)
            {
                RuntimeDiagnostics.Current?.Icon(IconObservation.Hit);
                return new NativeItemArt(cached.Sprite);
            }

            Busy = true;
            var started = Stopwatch.GetTimestamp();
            string outcome = "unsupported";
            GameObject model = null;
            NativeItemArt result = null;
            Action releaseLease = null;
            try
            {
                token.ThrowIfCancellationRequested();
                if (!NativeBundleLease.CanVerify || schedule != null && !NativeIconCheckout.CanVerify) return Unsupported();
                var item = create();
                if (item == null || item.Owner != null || item.CurrentAddress != null ||
                    item.Prefab == null || string.IsNullOrEmpty(item.Prefab.path) || IconsHash.GetItemHash(item) != hash)
                    return Unsupported();

                var visible = item.CloneVisibleItem();
                var assets = Singleton<IEasyAssets>.Instance;
                var bundles = visible.GetPrefabPathsWithChildren().Distinct().ToArray();
                var manifest = assets.System.Nodes;
                // EFT's normal lookup can supply its default prefab for a missing or failed bundle.
                // A virtual thumbnail must represent the requested visible item tree.
                if (bundles.Any(path => string.IsNullOrEmpty(path) || !manifest.ContainsKey(path)))
                    throw new NotSupportedException("A visible icon bundle is absent from the native manifest");
                var lease = assets.Retain(bundles, null, token);
                AssetLeases++;
                releaseLease = () => { try { NativeBundleLease.ReleaseIfRetained(lease); } finally { AssetLeases--; } };
                await EasyAssetsExtensions.LoadBundles(lease);
                token.ThrowIfCancellationRequested();
                if (!lease.Finished || !CanAcquire) return Unsupported();
                if (bundles.Any(path => !manifest.TryGetValue(path, out var node) || node.Data.LoadState.Value != ELoadState.Loaded) ||
                    assets.GetAsset<GameObject>(visible.Prefab) == null)
                    throw new NotSupportedException("A visible icon bundle did not supply its loaded prefab");

                // The native factory registers a cancellation callback for a checked-out object
                // before its first yield and unregisters it when ownership passes to the caller.
                using (var checkout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    try
                    {
                        YieldDelegate next = schedule == null ? JobYieldPriority.General : (YieldDelegate)schedule.Yield;
                        model = await Singleton<ObjectsFactory>.Instance.CreateItemAsync(visible, Player.GetVisibleToCamera(null),
                            null, false, next, checkout.Token);
                    }
                    catch
                    {
                        checkout.Cancel();
                        throw;
                    }
                }
                if (model != null) Models++;
                token.ThrowIfCancellationRequested();
                if (model == null || model.activeInHierarchy || !CanAcquire) return Unsupported();
                model.GetComponent<DressItem>()?.EnableLoot(true);
                var pivot = model.GetComponent<PreviewPivot>();
                var authored = pivot?.Icon?.overrideIcon;
                if (authored != null && authored.texture != null)
                {
                    result = new NativeItemArt(authored, release: releaseLease);
                    releaseLease = null;
                    outcome = "authored";
                    RuntimeDiagnostics.Current?.Icon(IconObservation.Authored);
                    return result;
                }
                var size = ItemViewFactory.GetCellPixelSize(item.CalculateCellSize());
                if (size.X <= 0 || size.Y <= 0 || size.X > 512 || size.Y > 512) return Unsupported();
                // ResourceRequest.asset resolves through this same Unity lookup after the request completes.
                // Keep lookup and capture in the same main-thread scope as the returned model.
                if (!CanAcquire) return Unsupported();
                var prefab = Resources.Load<Camera>("IconCamera");
                token.ThrowIfCancellationRequested();
                if (!CanAcquire || prefab == null) return Unsupported();
                using (RuntimeDiagnostics.Measure(DiagnosticWork.IconCapture))
                {
                    result = NativeIconCapture.Capture(creator, prefab, model, pivot, size);
                    outcome = "generated";
                    RuntimeDiagnostics.Current?.Icon(IconObservation.Generated);
                    return result;
                }
            }
            catch (OperationCanceledException) { outcome = "cancelled"; throw; }
            catch (NotSupportedException issue)
            {
                if (RuntimeDiagnostics.Current?.TraceIcons == true) RuntimeDiagnostics.Current.Event(issue.Message);
                return Unsupported();
            }
            catch { outcome = "failed"; throw; }
            finally
            {
                try
                {
                    try
                    {
                        if (model != null)
                            try { AssetPoolObject.ReturnToPool(model, true); } finally { Models--; }
                    }
                    finally { releaseLease?.Invoke(); }
                }
                catch { result?.Dispose(); throw; }
                finally
                {
                    Busy = false;
                    if (RuntimeDiagnostics.Current?.TraceIcons == true)
                        RuntimeDiagnostics.Current.Event(FormattableString.Invariant(
                            $"Icon acquisition {outcome} hash={hash} ms={(Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency:F2}"));
                }
            }
        }

        internal static NativeItemArt Generated(Sprite sprite, Texture2D texture) =>
            new NativeItemArt(sprite, texture, () =>
            {
                try { Object.DestroyImmediate(sprite); }
                finally { Object.DestroyImmediate(texture); }
            });

        static NativeItemArt Unsupported()
        {
            RuntimeDiagnostics.Current?.Icon(IconObservation.NativeUnsupported);
            return null;
        }
    }
}
