using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamUpgradeRules
    {
        internal static int Price(int technology, int quality, int baseCost)
        {
            if (technology < 1 || technology > 8 || quality < 1 || quality > 100 || baseCost < 1 || baseCost > 100)
                throw new ArgumentOutOfRangeException(nameof(quality), "Invalid dream upgrade pricing input.");
            return checked(baseCost * technology * quality * quality);
        }
        internal static float DurabilityAfter(float durability, float oldMaximum, float newMaximum)
        {
            if (!DreamPoint.FiniteValue(durability) || !DreamPoint.FiniteValue(oldMaximum) || !DreamPoint.FiniteValue(newMaximum)
                || durability < 0 || oldMaximum <= 0 || newMaximum <= 0) throw new FormatException("Invalid dream upgrade durability.");
            return Math.Min(1, durability / oldMaximum) * newMaximum;
        }
        internal static bool UpgradeItem(ItemDrop.ItemData item)
        {
            if (item?.m_shared == null || item.m_quality < 1 || item.m_quality >= item.m_shared.m_maxQuality) return false;
            var durability = DurabilityAfter(item.m_durability, item.GetMaxDurability(), item.GetMaxDurability(item.m_quality + 1));
            item.m_quality++; item.m_durability = durability; return true;
        }
        internal static bool CanUpgrade(ItemDrop.ItemData item, string run)
            => Maintainable(item, run) && item.m_shared.m_maxQuality > 1;
        internal static bool Maintainable(ItemDrop.ItemData item, string run)
        {
            if (item?.m_shared == null || !item.m_dropPrefab || item.m_stack != 1 || item.m_shared.m_maxStackSize != 1
                || !item.m_shared.m_useDurability || item.m_quality < 1
                || item.m_quality > item.m_shared.m_maxQuality
                || !item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var tag) || tag != run
                || !(item.IsWeapon() || item.m_shared.m_armor > 0 || item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield
                    || item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Tool)) return false;
            return true;
        }
        internal static bool Eligible(ItemDrop.ItemData item, string run, out int technology)
        {
            technology = 0;
            if (!CanUpgrade(item, run)) return false;
            technology = DreamLootCatalog.Current.Technology(item.m_dropPrefab.name);
            return technology > 0;
        }
    }
}
