using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEnemyLoot
    {
        internal static IEnumerable<DreamFind> Drops(DreamFloorContent content)
            => content?.enemyDrops ?? Enumerable.Empty<DreamFind>();

        internal static DreamFind Roll(DreamRun run, DreamEnemy enemy, DreamPoint position)
        {
            // Independent of fragments and floor population. A failed journal write
            // retries the same result; the accepted death prevents further rolls.
            var rng = new DreamRandom(unchecked((ulong)(uint)run.seed ^ ((ulong)(uint)run.floor << 32)
                ^ (ulong)(uint)enemy.id.GetStableHashCode() ^ 0xDA7F409E126BC835UL));
            if (rng.Next(100) >= 10) return null;
            int ticket = rng.Next(10);
            var category = ticket < 7 ? DreamLootCategory.Coins : ticket < 9 ? DreamLootCategory.Food : DreamLootCategory.Utility;
            var catalog = DreamLootCatalog.Current;
            var tier = catalog.Tier(run.layout.floor);
            var item = category == DreamLootCategory.Coins ? null : tier.Pick(category, rng);
            return new DreamFind { id = "loot-" + enemy.id, category = category, prefab = item?.prefab ?? "Coins",
                amount = item == null ? 5 + rng.Next(8) + (tier.level - 1) * 3 : item.minimum + rng.Next(item.maximum - item.minimum + 1),
                tier = tier.level, sellPrice = catalog.SellPrice(item?.prefab ?? "Coins", category, tier.level),
                room = enemy.room, position = position };
        }

        internal static void Validate(DreamFloorContent content, DreamFloorLayout layout)
        {
            if (content.enemyDrops == null) return; // Existing journals have no extra death loot.
            var enemies = (content.enemies ?? new List<DreamEnemy>()).ToDictionary(e => "loot-" + e.id, StringComparer.Ordinal);
            var ids = new HashSet<string>(content.finds.Select(f => f.id).Concat(DreamFragments.Drops(content).Select(f => f.id)), StringComparer.Ordinal);
            if (content.enemyDrops.Count > enemies.Count) throw new InvalidDataException("Too many dream enemy drops.");
            foreach (var drop in content.enemyDrops)
                if (drop == null || drop.id == null || !ids.Add(drop.id) || !enemies.TryGetValue(drop.id, out var enemy) || !enemy.dead
                    || enemy.wave > 0 && !enemy.spawned || drop.room != enemy.room
                    || !DreamSpawnPointCatalog.Identifier(drop.prefab) || drop.tier < 1 || drop.tier > 128
                    || drop.category != DreamLootCategory.Coins && drop.category != DreamLootCategory.Food && drop.category != DreamLootCategory.Utility
                    || drop.category == DreamLootCategory.Coins && drop.prefab != "Coins"
                    || drop.category != DreamLootCategory.Coins && (drop.prefab == "Coins" || drop.prefab == DreamFragments.Prefab)
                    || drop.amount < 1 || drop.amount > (drop.category == DreamLootCategory.Coins ? 1000 : 100)
                    || drop.sellPrice < 0 || drop.sellPrice > 10000 || drop.guaranteed || drop.nextTier || drop.marker != null || drop.yaw != 0
                    || !drop.position.Finite || !layout.bounds.Contains(drop.position, 1))
                    throw new InvalidDataException("Invalid dream enemy drop ledger.");
        }
    }
}
