using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ReddeqsUtilitySorcery.Dreams
{
    [DataContract]
    internal sealed class DreamLootItem
    {
        [DataMember(IsRequired = true)] public string prefab, category;
        [DataMember(IsRequired = true)] public int weight, minimum, maximum;
        [DataMember] public bool disabled, optional;
        [DataMember] public string requiredMod;
        [DataMember] public string[] requiredPrefabs;
        [DataMember(EmitDefaultValue = false)] public int sellPrice;
        internal DreamLootCategory Category => (DreamLootCategory)Enum.Parse(typeof(DreamLootCategory), category, false);
    }
    [DataContract]
    internal sealed class DreamLootPatch
    {
        [DataMember(IsRequired = true)] public int version;
        [DataMember(IsRequired = true)] public List<DreamLootTierPatch> tiers;
    }
    [DataContract]
    internal sealed class DreamLootTierPatch
    {
        [DataMember(IsRequired = true)] public string id;
        [DataMember] public string biome;
        [DataMember] public int? level, firstFloor, lastFloor;
        [DataMember(IsRequired = true)] public List<DreamLootItemPatch> items;
    }
    [DataContract]
    internal sealed class DreamLootItemPatch
    {
        [DataMember(IsRequired = true)] public string prefab, category;
        [DataMember] public int? weight, minimum, maximum;
        [DataMember] public bool? disabled, optional;
        [DataMember] public string requiredMod;
        [DataMember] public string[] requiredPrefabs;
        [DataMember] public int? sellPrice;
    }
    internal sealed partial class DreamLootCatalog
    {
        private bool resourcesValidated;
        internal static T Json<T>(string json)
        {
            if (json == null || Encoding.UTF8.GetByteCount(json) > 1024 * 1024) throw new InvalidDataException("Dream JSON exceeds 1 MiB.");
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
        internal void ApplyDirectory(string directory)
        {
            if (!Directory.Exists(directory)) return;
            var files = Directory.GetFiles(directory, "*.json").OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ToArray();
            if (files.Length > 256) throw new InvalidDataException("Too many dream loot patches.");
            foreach (var file in files)
            {
                if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException("Dream patch too large: " + file);
                try { Apply(Json<DreamLootPatch>(File.ReadAllText(file))); }
                catch (Exception e) when (e is InvalidDataException || e is SerializationException)
                { throw new InvalidDataException("Dream loot patch rejected: " + Path.GetFileName(file), e); }
            }
            Validate();
        }
        internal void Apply(DreamLootPatch patch)
        {
            if (patch == null || patch.version != 1 || patch.tiers == null || patch.tiers.Count > 128)
                throw new InvalidDataException("Invalid dream loot patch schema.");
            // A failed patch never leaves a partially mutated catalog.
            var candidate = DreamCodec.Copy(this);
            foreach (var change in patch.tiers)
            {
                if (change == null || !DreamSpawnPointCatalog.Identifier(change.id) || change.items == null || change.items.Count > 512)
                    throw new InvalidDataException("Invalid dream loot tier patch.");
                var tier = candidate.tiers.SingleOrDefault(t => t.id == change.id);
                if (tier == null)
                {
                    tier = new DreamLootTier { id = change.id, items = new List<DreamLootItem>() };
                    candidate.tiers = candidate.tiers.Append(tier).ToArray();
                }
                if (change.biome != null) tier.biome = change.biome;
                if (change.level.HasValue) tier.level = change.level.Value;
                if (change.firstFloor.HasValue) tier.firstFloor = change.firstFloor.Value;
                if (change.lastFloor.HasValue) tier.lastFloor = change.lastFloor.Value;
                foreach (var value in change.items)
                {
                    if (value == null) throw new InvalidDataException("Null dream item patch.");
                    var item = tier.items.SingleOrDefault(i => i.prefab == value.prefab && i.category == value.category);
                    if (item == null)
                    {
                        item = new DreamLootItem { prefab = value.prefab, category = value.category };
                        tier.items.Add(item);
                    }
                    if (value.weight.HasValue) item.weight = value.weight.Value;
                    if (value.minimum.HasValue) item.minimum = value.minimum.Value;
                    if (value.maximum.HasValue) item.maximum = value.maximum.Value;
                    if (value.disabled.HasValue) item.disabled = value.disabled.Value;
                    if (value.optional.HasValue) item.optional = value.optional.Value;
                    if (value.requiredMod != null) item.requiredMod = value.requiredMod;
                    if (value.requiredPrefabs != null) item.requiredPrefabs = value.requiredPrefabs;
                    if (value.sellPrice.HasValue) item.sellPrice = value.sellPrice.Value;
                }
            }
            candidate.Validate(); tiers = candidate.tiers; resourcesValidated = false;
        }
        internal void Validate()
        {
            if (version < 1 || version > 1000000 || maximumFinds < 2 || maximumFinds > 8 || weights?.Length != 6
                || weights.Any(w => w < 0 || w > 1000) || weights.Sum() == 0 || tiers == null || tiers.Length < 1 || tiers.Length > 128
                || !Probability(markerFillChance) || !Probability(sellValueRatio) || minimumSellCoins < 0 || minimumSellCoins > 10000
                || !Probability(additionalChance) || !Probability(merchantChance) || !Probability(craftsmanChance)
                || !Probability(campfireChance) || merchantChance + craftsmanChance + campfireChance > 1
                || !Probability(nextTierBaseChance) || !Probability(nextTierStepChance))
                throw new InvalidDataException("Invalid dream loot catalog.");
            tiers = tiers.OrderBy(t => t?.level ?? 0).ToArray();
            var tierIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                if (tier == null || !DreamSpawnPointCatalog.Identifier(tier.id) || !tierIds.Add(tier.id)
                    || string.IsNullOrWhiteSpace(tier.biome) || tier.biome.Length > 128 || tier.level != i + 1
                    || tier.firstFloor < 1 || tier.lastFloor < tier.firstFloor || i == 0 && tier.firstFloor != 1
                    || i > 0 && tier.firstFloor != tiers[i - 1].lastFloor + 1 || tier.items == null || tier.items.Count > 512)
                    throw new InvalidDataException("Invalid dream loot tier.");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in tier.items)
                    if (item == null || !DreamSpawnPointCatalog.Identifier(item.prefab) || !ids.Add(item.prefab)
                        || !Enum.TryParse<DreamLootCategory>(item.category, false, out var category) || !Enum.IsDefined(typeof(DreamLootCategory), category)
                        || category == DreamLootCategory.Coins || item.weight < 1 || item.weight > 10000
                        || item.minimum < 1 || item.maximum < item.minimum || item.maximum > 100 || item.sellPrice < 0 || item.sellPrice > 10000
                        || item.requiredMod != null && item.requiredMod.Length > 128
                        || item.requiredPrefabs != null && (item.requiredPrefabs.Length > 32 || item.requiredPrefabs.Any(p => !DreamSpawnPointCatalog.Identifier(p))))
                        throw new InvalidDataException("Invalid dream loot item in " + tier.id + ".");
                RequireGuarantees(tier);
            }
            if (upgradeBaseCost < 1 || upgradeBaseCost > 100 || upgrades == null || upgrades.Length != 8
                || upgrades.Any(t => t == null || t.technology < 1 || t.technology > 8 || t.items == null || t.items.Any(string.IsNullOrEmpty))
                || upgrades.Select(t => t.technology).Distinct().Count() != upgrades.Length
                || upgrades.SelectMany(t => t.items).Distinct().Count() != upgrades.Sum(t => t.items.Length))
                throw new InvalidDataException("Invalid dream upgrade catalog.");
        }
        private static void RequireGuarantees(DreamLootTier tier)
        {
            if (new[] { DreamLootCategory.Food, DreamLootCategory.Weapon, DreamLootCategory.Equipment, DreamLootCategory.Ammunition,
                DreamLootCategory.Utility }.Any(c => !tier.Enabled(c).Any()))
                throw new InvalidDataException("Empty guaranteed dream loot category in " + tier.id + ".");
        }
        internal void FilterResources(Func<string, bool> prefab, Func<string, bool> mod, Action<string> warning, Func<string, bool> resource = null)
        {
            var candidate = DreamCodec.Copy(this);
            foreach (var tier in candidate.tiers)
            {
                foreach (var item in tier.items.Where(i => !i.disabled))
                {
                    bool available = (string.IsNullOrEmpty(item.requiredMod) || mod(item.requiredMod)) && prefab(item.prefab)
                        && (item.requiredPrefabs == null || item.requiredPrefabs.All(resource ?? prefab));
                    if (available) continue;
                    if (!item.optional) throw new InvalidDataException("Required dream loot resource missing: " + tier.id + "/" + item.prefab);
                    item.disabled = true; warning("Optional dream item skipped: " + tier.id + "/" + item.prefab);
                }
                RequireGuarantees(tier);
            }
            tiers = candidate.tiers;
        }
        internal void PrepareResources()
        {
            if (resourcesValidated) return;
            FilterResources(name => { var p = ObjectDB.instance.GetItemPrefab(name); return p && p.GetComponent<ItemDrop>(); },
                id => BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(id), message => UnityEngine.Debug.LogWarning("[DreamLoot] " + message),
                name => ZNetScene.instance.GetPrefab(name));
            resourcesValidated = true;
        }
        internal DreamLootCategory Category(DreamLootTier tier, DreamRandom random, bool coins = true)
        {
            var categories = Enum.GetValues(typeof(DreamLootCategory)).Cast<DreamLootCategory>()
                .Where(c => weights[(int)c] > 0 && (c == DreamLootCategory.Coins ? coins : tier.Enabled(c).Any())).ToArray();
            if (categories.Length == 0) throw new InvalidDataException("Empty weighted dream category table.");
            int ticket = random.Next(categories.Sum(c => weights[(int)c]));
            foreach (var category in categories) { ticket -= weights[(int)category]; if (ticket < 0) return category; }
            throw new InvalidOperationException("Dream category weight overflow.");
        }
    }
}
