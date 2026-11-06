using System;
using System.Collections.Generic;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamAuthoredContent
    {
        internal static DreamFloorContent Generate(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
        {
            if (layout.spawnPointHash != markers.Fingerprint) throw new InvalidOperationException("Dream marker revision changed during floor creation.");
            var catalog = DreamLootCatalog.Current;
            var rng = markers.Random(layout, DreamSpawnPointCatalog.LootStream, catalog.version);
            var encounter = layout.generator >= 10 ? DreamEncounter.Generate(layout, markers) : null;
            var pool = markers.Points(layout, DreamMarkerType.Loot)
                .Where(p => layout.generator < 10 || (encounter == null || p.room != encounter.room)
                    && !p.position.Equals(layout.next) && !p.position.Equals(layout.wake))
                .GroupBy(p => p.position).Select(g => g.First()).ToList();
            var content = new DreamFloorContent { placed = true, tableVersion = catalog.version,
                technology = catalog.Tier(layout.floor).level, upgradeBaseCost = catalog.upgradeBaseCost };
            if (layout.generator >= 10) { content.version = 2; content.encounter = encounter; }
            if (layout.generator >= 11) content.version = 3;
            void Add(DreamLootCategory category, bool guaranteed)
            {
                if (pool.Count == 0) throw new InvalidOperationException("Insufficient authored dream loot points.");
                var candidates = guaranteed && layout.generator >= 10
                    ? pool.Where(p => DreamFloorPlanner.Depth(layout,p.room) == pool.Min(l => DreamFloorPlanner.Depth(layout,l.room))).ToList() : pool;
                var point = candidates[rng.Next(candidates.Count)]; pool.Remove(point);
                var tier = guaranteed ? catalog.tiers[0] : catalog.Tier(layout.floor);
                if (!guaranteed && tier.level > 1 && rng.Next(4) == 0) tier = catalog.tiers[tier.level - 2];
                var items = tier.Items(category);
                if (layout.generator >= 10) items = items.OrderBy(p => p,StringComparer.Ordinal).ToArray();
                content.finds.Add(new DreamFind { id = "find-" + content.finds.Count, marker = point.id, room = point.room,
                    position = point.position, yaw = point.yaw, category = category, guaranteed = guaranteed,
                    prefab = category == DreamLootCategory.Coins ? "Coins" : items[rng.Next(items.Length)],
                    amount = category == DreamLootCategory.Coins ? 5 + rng.Next(8) + (tier.level - 1) * 3 : 1, tier = tier.level });
            }
            // Reserve these before any additional roll can consume a slot.
            if (layout.floor == 1) { Add(DreamLootCategory.Food, true); Add(DreamLootCategory.Weapon, true); }
            int attempts = Math.Min(catalog.maximumFinds - content.finds.Count, Math.Max(2, layout.rooms.Count / 3));
            for (int i = 0; i < attempts && pool.Count > 0; i++)
            {
                if (rng.Next(10000) >= catalog.additionalChance * 10000) continue;
                int ticket = rng.Next(catalog.weights.Sum()), category = 0;
                while (ticket >= catalog.weights[category]) ticket -= catalog.weights[category++];
                Add((DreamLootCategory)category, false);
            }
            if (layout.generator < 10) content.encounter = DreamEncounter.Generate(layout, markers);
            else DreamEnemyCatalog.Current.Populate(layout, markers, content);
            DreamFloorContent.Validate(content, layout);
            return content;
        }
    }
}
