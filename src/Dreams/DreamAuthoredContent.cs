using System;
using System.Collections.Generic;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamAuthoredContent
    {
        internal static int GuaranteeCount(DreamFloorLayout layout) => layout.generator >= 15 ? (layout.floor == 1 ? 3 : 2) : (layout.floor == 1 ? 2 : 0);
        internal static DreamFloorContent Generate(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
        {
            if (layout.spawnPointHash != markers.Fingerprint) throw new InvalidOperationException("Dream marker revision changed during floor creation.");
            var catalog = DreamLootCatalog.Current;
            var rng = markers.Random(layout, DreamSpawnPointCatalog.LootStream, catalog.version);
            var encounter = layout.generator >= 10 ? DreamEncounter.Generate(layout, markers) : null;
            var pool = layout.generator>=13 ? DreamPopulationPlanner.LootPoints(layout,markers,encounter?.room??-1) : markers.Points(layout, DreamMarkerType.Loot)
                .Where(p => layout.generator < 10 || (encounter == null || p.room != encounter.room)
                    && !p.position.Equals(layout.next) && !p.position.Equals(layout.wake))
                .GroupBy(p => p.position).Select(g => g.First()).ToList();
            var content = new DreamFloorContent { placed = true, tableVersion = catalog.version,
                technology = catalog.Tier(layout.floor).level, upgradeBaseCost = catalog.upgradeBaseCost };
            if (layout.generator >= 10) { content.version = 2; content.encounter = encounter; }
            if (layout.generator >= 11) content.version = 3;
            if (layout.generator >= 14) content.version = 4;
            if (layout.generator >= 15) content.version = 5;
            void Add(DreamLootCategory category, bool guaranteed, DreamLootTier overrideTier = null, DreamMarkerPlacement fixedPoint = null)
            {
                if (pool.Count == 0) throw new InvalidOperationException("Insufficient authored dream loot points.");
                var candidates = layout.generator>=13 ? pool.Where(p=>DreamPopulationPlanner.CanFill(layout,markers,encounter?.room??-1,
                    content.finds.Select(f=>f.position).Concat(new[]{p.position}),
                    guaranteed ? GuaranteeCount(layout)-1-content.finds.Count(f=>f.guaranteed) : 0)).ToList() : pool;
                if(candidates.Count==0)
                {if(guaranteed)throw new InvalidOperationException("Insufficient dream loot and enemy capacity.");return;}
                if(guaranteed && layout.generator>=10)
                {
                    int Distance(DreamMarkerPlacement p) => layout.generator>=13 ? DreamPopulationPlanner.Distance(layout,layout.spawnRoom,p.room)
                        : DreamFloorPlanner.Depth(layout,p.room);
                    int nearest=candidates.Min(Distance);candidates=candidates.Where(p=>Distance(p)==nearest).ToList();
                }
                var point = fixedPoint ?? candidates[rng.Next(candidates.Count)]; pool.Remove(point);
                var tier = overrideTier ?? (guaranteed && layout.generator < 15 ? catalog.tiers[0] : catalog.Tier(layout.floor));
                var item = category == DreamLootCategory.Coins ? null : tier.Pick(category, rng);
                content.finds.Add(new DreamFind { id = "find-" + content.finds.Count, marker = point.id, room = point.room,
                    position = point.position, yaw = point.yaw, category = category, guaranteed = guaranteed,
                    prefab = item?.prefab ?? "Coins", nextTier = overrideTier != null,
                    amount = item == null ? 5 + rng.Next(8) + (tier.level - 1) * 3 : item.minimum + rng.Next(item.maximum - item.minimum + 1), tier = tier.level,
                    sellPrice = layout.generator >= 15 ? catalog.SellPrice(item?.prefab ?? "Coins", category, tier.level) : 0 });
            }
            // Reserve these before any additional roll can consume a slot.
            var currentTier = catalog.Tier(layout.floor); var nextTier = catalog.Next(currentTier);
            if (layout.generator >= 15)
            {
                if (layout.floor == 1) Add(DreamLootCategory.Food, true);
                var gear = layout.floor == 1 ? DreamLootCategory.Weapon : catalog.GearCategory(currentTier, rng);
                Add(gear, true); Add(DreamLootCategory.Ammunition, true);
            }
            else if (layout.floor == 1) { Add(DreamLootCategory.Food, true); Add(DreamLootCategory.Weapon, true); }
            var rareRandom = markers.Random(layout, 0xD121548B396A1F53UL, catalog.version);
            content.nextTierRolled = true;
            bool rare = rareRandom.Next(10000) < catalog.NextChance(layout.floor) * 10000 && nextTier != null;
            if (layout.generator >= 15)
            {
                // Reserve the independent rare find before processing every remaining
                // marker. CanFill reserves the minimum enemy capacity, not a loot cap.
                if (rare && pool.Count > 0) Add(catalog.Category(nextTier, rareRandom, false), false, nextTier);
                foreach (var point in pool.ToArray())
                {
                    if (!DreamPopulationPlanner.CanFill(layout, markers, encounter?.room ?? -1,
                        content.finds.Select(f => f.position).Concat(new[] { point.position }))) continue;
                    if (rng.Next(10000) < catalog.markerFillChance * 10000)
                        Add(catalog.Category(currentTier, rng), false, fixedPoint: point);
                }
                DreamEnemyCatalog.Current.Populate(layout, markers, content);
                DreamFloorContent.Validate(content, layout);
                return content;
            }
            int attempts = Math.Min(catalog.maximumFinds - content.finds.Count - (rare ? 1 : 0), Math.Max(2, layout.rooms.Count / 3));
            for (int i = 0; i < attempts && pool.Count > 0; i++)
            {
                if (rng.Next(10000) >= catalog.additionalChance * 10000) continue;
                Add(catalog.Category(currentTier, rng), false);
            }
            if (rare && pool.Count > 0 && content.finds.Count < catalog.maximumFinds)
                Add(catalog.Category(nextTier, rareRandom, false), false, nextTier);
            if (layout.generator < 10) content.encounter = DreamEncounter.Generate(layout, markers);
            else DreamEnemyCatalog.Current.Populate(layout, markers, content);
            DreamFloorContent.Validate(content, layout);
            return content;
        }
    }
}
