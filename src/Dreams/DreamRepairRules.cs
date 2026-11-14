using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRepairRules
    {
        private static double MissingDurability(float durability, float maximum)
        {
            if (!DreamPoint.FiniteValue(durability) || !DreamPoint.FiniteValue(maximum) || maximum <= 0)
                throw new FormatException("Invalid dream repair durability.");
            return maximum - Math.Max(0, Math.Min(maximum, (double)durability));
        }
        internal static int Value(int technology, int quality, int upgradeBaseCost)
        {
            DreamUpgradeRules.Price(technology, quality, upgradeBaseCost); // Validate the shared pricing limits.
            int value = checked(18 * technology);
            for (int level = 1; level < quality; level++)
                value = checked(value + DreamUpgradeRules.Price(technology, level, upgradeBaseCost));
            return value;
        }
        internal static int Price(int value, float durability, float maximum)
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            // Multiply the missing durability first: 1 - 99/100 introduces an
            // epsilon that would incorrectly round a one-coin repair up to two.
            return checked((int)Math.Ceiling(value * MissingDurability(durability, maximum) / maximum));
        }
        internal static bool NeedsRepair(ItemDrop.ItemData item) => item?.m_shared?.m_useDurability == true
            && DreamPoint.FiniteValue(item.m_durability) && DreamPoint.FiniteValue(item.GetMaxDurability())
            && item.GetMaxDurability() > 0 && item.m_durability < item.GetMaxDurability();
        internal static bool RepairItem(ItemDrop.ItemData item)
        {
            if (!NeedsRepair(item)) return false;
            item.m_durability = item.GetMaxDurability(); return true;
        }
        internal static bool Eligible(ItemDrop.ItemData item, string run, out int technology)
        {
            technology = 0;
            if (!DreamUpgradeRules.Maintainable(item, run)) return false;
            technology = DreamLootCatalog.Current.Technology(item.m_dropPrefab.name);
            return technology > 0;
        }
    }
}
