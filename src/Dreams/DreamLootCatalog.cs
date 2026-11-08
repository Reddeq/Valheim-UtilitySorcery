using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamLootCategory { Food, Weapon, Equipment, Coins }
    [DataContract]
    internal sealed class DreamLootTier
    {
        [DataMember] public int level, firstFloor;
        [DataMember] public string[] food, weapons, equipment;
        internal string[] Items(DreamLootCategory category) => category == DreamLootCategory.Food ? food
            : category == DreamLootCategory.Weapon ? weapons : equipment;
    }
    [DataContract]
    internal sealed class DreamUpgradeTier
    {
        [DataMember] public int technology;
        [DataMember] public string[] items;
    }
    [DataContract]
    internal sealed class DreamLootCatalog
    {
        [DataMember] public int version, maximumFinds;
        [DataMember] public int[] weights;
        [DataMember] public double additionalChance, merchantChance, craftsmanChance, campfireChance;
        [DataMember] public DreamLootTier[] tiers;
        [DataMember] public int upgradeBaseCost;
        [DataMember] public DreamUpgradeTier[] upgrades;
        private static readonly Lazy<DreamLootCatalog> current = new Lazy<DreamLootCatalog>(Read);
        internal static DreamLootCatalog Current => current.Value;
        private static DreamLootCatalog Read()
        {
            using var stream = typeof(DreamLootCatalog).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.Loot");
            var data = (DreamLootCatalog)new DataContractJsonSerializer(typeof(DreamLootCatalog)).ReadObject(stream);
            if (data.tiers != null) data.tiers = data.tiers.OrderBy(t => t?.level ?? 0).ToArray();
            if (data.upgrades != null) data.upgrades = data.upgrades.OrderBy(t => t?.technology ?? 0).ToArray();
            if (data.version < 1 || data.version > 1000000 || data.maximumFinds < 2 || data.maximumFinds > 8 || data.weights?.Length != 4
                || data.weights.Any(w => w < 1 || w > 1000) || data.tiers?.Length != 5
                || !Probability(data.additionalChance) || !Probability(data.merchantChance) || !Probability(data.craftsmanChance)
                || !Probability(data.campfireChance) || data.merchantChance + data.craftsmanChance + data.campfireChance > 1)
                throw new InvalidDataException("Invalid dream loot catalog.");
            for (int i = 0; i < data.tiers.Length; i++)
            {
                var tier = data.tiers[i];
                if (tier.level != i + 1 || tier.firstFloor < 1 || i == 0 && tier.firstFloor != 1
                    || i > 0 && tier.firstFloor <= data.tiers[i - 1].firstFloor
                    || new[] { tier.food, tier.weapons, tier.equipment }.Any(a => a == null || a.Length == 0 || a.Any(string.IsNullOrEmpty)))
                    throw new InvalidDataException("Invalid dream loot tier.");
            }
            if (data.upgradeBaseCost < 1 || data.upgradeBaseCost > 100 || data.upgrades == null || data.upgrades.Length != 8
                || data.upgrades.Any(t => t.technology < 1 || t.technology > 8 || t.items == null || t.items.Any(string.IsNullOrEmpty))
                || data.upgrades.SelectMany(t => t.items).Distinct().Count() != data.upgrades.Sum(t => t.items.Length))
                throw new InvalidDataException("Invalid dream upgrade catalog.");
            return data;
        }
        private static bool Probability(double p) => !double.IsNaN(p) && p >= 0 && p <= 1;
        internal DreamLootTier Tier(int floor) => tiers.Last(t => t.firstFloor <= floor);
        internal int Technology(string prefab) => tiers.FirstOrDefault(t => t.food.Concat(t.weapons).Concat(t.equipment).Contains(prefab))?.level
            ?? upgrades.FirstOrDefault(t => t.items.Contains(prefab))?.technology ?? 0;
    }
}
