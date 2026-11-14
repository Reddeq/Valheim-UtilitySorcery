using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamLootCategory { Food, Weapon, Equipment, Coins, Ammunition, Utility }
    [DataContract]
    internal sealed class DreamLootTier
    {
        [DataMember(IsRequired = true)] public string id, biome;
        [DataMember(IsRequired = true)] public int level, firstFloor, lastFloor;
        [DataMember(IsRequired = true)] public System.Collections.Generic.List<DreamLootItem> items;
        internal string[] food => Items(DreamLootCategory.Food);
        internal string[] weapons => Items(DreamLootCategory.Weapon);
        internal string[] equipment => Items(DreamLootCategory.Equipment);
        internal System.Collections.Generic.IEnumerable<DreamLootItem> Enabled(DreamLootCategory category) => items.Where(i => !i.disabled && i.Category == category);
        internal string[] Items(DreamLootCategory category) => Enabled(category).Select(i => i.prefab).ToArray();
        internal DreamLootItem Pick(DreamLootCategory category, DreamRandom random, System.Collections.Generic.ISet<string> excluded = null)
        {
            var pool = Enabled(category).Where(i => excluded == null || !excluded.Contains(i.prefab)).OrderBy(i => i.prefab, StringComparer.Ordinal).ToArray();
            if (pool.Length == 0) throw new InvalidDataException("Empty dream loot category: " + id + "/" + category);
            int ticket = random.Next(pool.Sum(i => i.weight));
            foreach (var item in pool) { ticket -= item.weight; if (ticket < 0) return item; }
            throw new InvalidOperationException("Dream loot weight overflow.");
        }
    }
    [DataContract]
    internal sealed class DreamUpgradeTier
    {
        [DataMember] public int technology;
        [DataMember] public string[] items;
    }
    [DataContract]
    internal sealed partial class DreamLootCatalog
    {
        [DataMember] public int version, maximumFinds;
        [DataMember] public double markerFillChance, sellValueRatio;
        [DataMember] public int minimumSellCoins;
        internal DreamLootCategory GearCategory(DreamLootTier tier, DreamRandom rng)
        {
            var choices = new[] { DreamLootCategory.Weapon, DreamLootCategory.Equipment }.Where(c => tier.Enabled(c).Any()).ToArray();
            int total = choices.Sum(c => weights[(int)c]);
            if (total == 0) return choices[rng.Next(choices.Length)];
            int ticket = rng.Next(total);
            foreach (var choice in choices) { ticket -= weights[(int)choice]; if (ticket < 0) return choice; }
            throw new InvalidOperationException("Empty dream equipment pool.");
        }
        internal int SellPrice(string prefab, DreamLootCategory category, int tier)
        {
            if (category == DreamLootCategory.Coins || prefab == DreamFragments.Prefab) return 0;
            var item = tiers.FirstOrDefault(t => t.level == tier)?.items.FirstOrDefault(i => i.prefab == prefab && i.Category == category);
            return item?.sellPrice > 0 ? item.sellPrice : Math.Max(minimumSellCoins, (int)Math.Floor(tier * (category == DreamLootCategory.Food ? 6 : 18) * sellValueRatio));
        }
        [DataMember] public int[] weights;
        [DataMember] public double additionalChance, merchantChance, craftsmanChance, campfireChance;
        [DataMember] public double nextTierBaseChance, nextTierStepChance;
        [DataMember] public DreamLootTier[] tiers;
        [DataMember] public int upgradeBaseCost;
        [DataMember] public DreamUpgradeTier[] upgrades;
        private static readonly Lazy<DreamLootCatalog> current = new Lazy<DreamLootCatalog>(Read);
        internal static DreamLootCatalog Current => current.Value;
        [OnDeserializing]
        private void Defaults(StreamingContext context)
        { markerFillChance = .2; sellValueRatio = .5; minimumSellCoins = 1; }
        private static DreamLootCatalog Read()
        {
            var data = DreamConfiguration.Read<DreamLootCatalog>("loot.json", "UtilitySorcery.Dreams.Loot", c => c.Validate());
            if (DreamConfiguration.DirectoryPath != null) data.ApplyDirectory(Path.Combine(DreamConfiguration.DirectoryPath, "loot-patches"));
            return data;
        }
        private static bool Probability(double p) => !double.IsNaN(p) && p >= 0 && p <= 1;
        internal DreamLootTier Tier(int floor) => tiers.LastOrDefault(t => t.firstFloor <= floor && floor <= t.lastFloor)
            ?? throw new InvalidDataException("No dream loot tier configured for floor " + floor + ".");
        internal DreamLootTier Next(DreamLootTier tier) => tiers.FirstOrDefault(t => t.level == tier.level + 1);
        internal double NextChance(int floor) => Math.Min(1, nextTierBaseChance + nextTierStepChance * ((floor - 1) % 10));
        internal int Technology(string prefab) => tiers.FirstOrDefault(t => t.items.Any(i => !i.disabled && i.prefab == prefab))?.level
            ?? upgrades.FirstOrDefault(t => t.items.Contains(prefab))?.technology ?? 0;
    }
}
