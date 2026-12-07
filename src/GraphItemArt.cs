using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class GraphItemArt
    {
        const int Capacity = 64;
        readonly Dictionary<(string, bool), (int? Hash, IconObservation Failure)> hashes =
            new Dictionary<(string, bool), (int?, IconObservation)>();
        readonly Queue<(string, bool)> insertionOrder = new Queue<(string, bool)>();

        internal Sprite Find(string template, bool equipment = false)
        {
            using (RuntimeDiagnostics.Measure(DiagnosticWork.IconLookup)) return FindCached(template, equipment);
        }

        Sprite FindCached(string template, bool equipment)
        {
            if (!LocalTemplateData.NativeSupported || !Singleton<ItemIconCreator>.Instantiated || !Singleton<ItemFactory>.Instantiated)
                return Report(IconObservation.CreatorUnavailable);
            if (!LocalTemplateData.Exists(template))
                return Report(IconObservation.TemplateUnavailable);

            var key = (template, equipment);
            if (!hashes.TryGetValue(key, out var saved))
            {
                saved = ReadHash(template, equipment);
                if (hashes.Count == Capacity) hashes.Remove(insertionOrder.Dequeue());
                hashes.Add(key, saved);
                insertionOrder.Enqueue(key);
            }
            if (!saved.Hash.HasValue) return Report(saved.Failure);

            // Borrow completed menu icons only. GetItemIcon can render and save even when forcedGeneration is false.
            if (!Singleton<ItemIconCreator>.Instance.TryGetCachedIcon(saved.Hash.Value, out var icon))
                return Report(IconObservation.CacheMiss);
            if (icon != null && icon.IsGeneratedInRaid) return Report(IconObservation.RaidIcon);
            if (icon == null || icon.Sprite == null) return Report(IconObservation.SpriteUnavailable);
            RuntimeDiagnostics.Current?.Icon(IconObservation.Hit);
            return icon.Sprite;
        }

        static Sprite Report(IconObservation observation)
        {
            RuntimeDiagnostics.Current?.Icon(observation);
            return null;
        }

        static (int?, IconObservation) ReadHash(string template, bool equipment)
        {
            try
            {
                var item = NativeBallisticsAdapter.CreateDetached(Singleton<ItemFactory>.Instance, template);
                return equipment || item is Ammo ? ((int?)IconsHash.GetItemHash(item), IconObservation.Hit) :
                    ((int?)null, IconObservation.RejectedTemplate);
            }
            catch (Exception)
            {
                return (null, IconObservation.HashFailure);
            }
        }

        // Inspect already constructed this detached item. Hash it only for diagnostics, without acquiring a sprite.
        internal void ObserveConfigured(Item item)
        {
            var runtime = RuntimeDiagnostics.Current;
            if (runtime?.TraceIcons != true) return;
            if (!hashes.TryGetValue((item.StringTemplateId, true), out var pristine) || !pristine.Hash.HasValue)
            {
                runtime.Icon(IconObservation.ConfiguredProbeUnavailable);
                return;
            }
            try
            {
                runtime.Icon(IconsHash.GetItemHash(item) == pristine.Hash.Value
                    ? IconObservation.ConfiguredHashMatches : IconObservation.ConfiguredHashDiffers);
            }
            catch (Exception error) when (!(error is OutOfMemoryException))
            {
                runtime.Icon(IconObservation.ConfiguredProbeUnavailable);
            }
        }

        internal void Clear()
        {
            hashes.Clear();
            insertionOrder.Clear();
        }
    }
}
