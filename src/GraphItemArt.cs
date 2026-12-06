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
        readonly Dictionary<(string, bool), int?> hashes = new Dictionary<(string, bool), int?>();
        readonly Queue<(string, bool)> insertionOrder = new Queue<(string, bool)>();

        internal Sprite Find(string template, bool equipment = false)
        {
            if (!LocalTemplateData.NativeSupported || !Singleton<ItemIconCreator>.Instantiated ||
                !Singleton<ItemFactory>.Instantiated || !LocalTemplateData.Exists(template))
                return null;

            var key = (template, equipment);
            if (!hashes.TryGetValue(key, out var hash))
            {
                hash = ReadHash(template, equipment);
                if (hashes.Count == Capacity) hashes.Remove(insertionOrder.Dequeue());
                hashes.Add(key, hash);
                insertionOrder.Enqueue(key);
            }

            // Borrow completed menu icons only. GetItemIcon can render and save even when forcedGeneration is false.
            if (hash.HasValue && Singleton<ItemIconCreator>.Instance.TryGetCachedIcon(hash.Value, out var icon) &&
                !icon.IsGeneratedInRaid && icon.Sprite != null)
                return icon.Sprite;
            return null;
        }

        static int? ReadHash(string template, bool equipment)
        {
            try
            {
                var item = NativeBallisticsAdapter.CreateDetached(Singleton<ItemFactory>.Instance, template);
                return equipment || item is Ammo ? IconsHash.GetItemHash(item) : (int?)null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal void Clear()
        {
            hashes.Clear();
            insertionOrder.Clear();
        }
    }
}
