using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;

namespace AmmoGraph.Client
{
    internal sealed class GraphItemArt
    {
        readonly Dictionary<string, ItemIcon> cache = new Dictionary<string, ItemIcon>(StringComparer.Ordinal);

        internal ItemIcon Find(string template, bool equipment = false)
        {
            if (cache.TryGetValue(template, out var icon)) return icon;
            if (!Singleton<ItemFactory>.Instantiated || !Singleton<ItemIconCreator>.Instantiated ||
                !LocalTemplateData.NativeSupported || !LocalTemplateData.Exists(template))
                return null;
            try
            {
                var item = NativeBallisticsAdapter.CreateDetached(Singleton<ItemFactory>.Instance, template);
                if (!equipment && !(item is Ammo))
                    return null;
                icon = ItemViewFactory.LoadItemIcon(item, 1, false);
            }
            catch (Exception)
            {
                icon = null;
            }
            if (cache.Count >= 32) cache.Clear();
            cache[template] = icon;
            return icon;
        }

        internal void Clear() => cache.Clear();
    }
}
