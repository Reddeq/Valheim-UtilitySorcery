using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    [DataContract]
    internal sealed class DreamFind
    {
        [DataMember] public string id, prefab;
        [DataMember] public DreamLootCategory category;
        [DataMember] public int room, amount, tier;
        [DataMember(EmitDefaultValue = false)] public int sellPrice;
        [DataMember] public bool taken, guaranteed;
        [DataMember(EmitDefaultValue = false)] public bool nextTier;
        [DataMember] public DreamPoint position;
        [DataMember(EmitDefaultValue = false)] public string marker;
        [DataMember(EmitDefaultValue = false)] public float yaw;
    }
    [DataContract]
    internal sealed class DreamFloorContent
    {
        [DataMember] public int version = 1, sequence;
        [DataMember(EmitDefaultValue = false)] public int tableVersion, technology;
        [DataMember(EmitDefaultValue = false)] public int upgradeBaseCost;
        [DataMember] public bool placed;
        [DataMember] public string lastOperation;
        [DataMember] public List<string> operations = new List<string>();
        [DataMember] public List<DreamFind> finds = new List<DreamFind>();
        [DataMember(EmitDefaultValue = false)] public DreamEncounter encounter;
        [DataMember(EmitDefaultValue = false)] public int enemyTableVersion;
        [DataMember(EmitDefaultValue = false)] public List<DreamEnemy> enemies;
        [DataMember(EmitDefaultValue = false)] public List<DreamFind> fragmentDrops;
        [DataMember(EmitDefaultValue = false)] public List<DreamFind> enemyDrops;
        [DataMember(EmitDefaultValue = false)] public DreamChallenge challenge;
        [DataMember(EmitDefaultValue = false)] public bool nextTierRolled;
        internal static IEnumerable<DreamFind> AllFinds(DreamFloorContent content)
            => (content?.finds ?? Enumerable.Empty<DreamFind>()).Concat(DreamFragments.Drops(content)).Concat(DreamEnemyLoot.Drops(content));
        internal static int OperationLimit(DreamFloorContent content) => (content.version >= 5
            ? 512 + content.finds.Count + (content.enemies?.Count ?? 0) : 512) + (content.enemyDrops?.Count ?? 0);
        internal static void Validate(DreamFloorContent content, DreamFloorLayout layout)
        {
            if (content == null)
            {
                if(layout?.generator>=9)throw new InvalidDataException("Authored dream content missing.");
                return; // Historical floors deliberately remain empty.
            }
            if (layout?.kind == DreamFloorKind.Arena) { DreamChallenge.Validate(content, layout); return; }
            if (layout?.kind != DreamFloorKind.Dungeon || content.version != (layout.generator >= 15 ? 5 : layout.generator >= 14 ? 4 : layout.generator >= 11 ? 3 : layout.generator >= 10 ? 2 : 1) || content.sequence < 0
                || content.tableVersion < 0 || content.tableVersion > 1000000 || content.technology < 0 || content.technology > 128
                || content.upgradeBaseCost < 0 || content.upgradeBaseCost > 100
                || content.finds == null || content.finds.Count > (layout.generator >= 15 ? DreamPopulationPlanner.SectionCount(layout) * 256 : 8)
                || content.operations == null || content.operations.Count > OperationLimit(content)
                || content.sequence != content.operations.Count || content.operations.Distinct().Count() != content.operations.Count
                || content.operations.Any(id => !Guid.TryParseExact(id, "N", out _))
                || content.lastOperation != null && !Guid.TryParseExact(content.lastOperation, "N", out _))
                throw new InvalidDataException("Invalid dream floor content.");
            if (content.sequence == 0 ? content.lastOperation != null : content.operations[content.sequence - 1] != content.lastOperation)
                throw new InvalidDataException("Invalid dream operation ledger.");
            var ids = new HashSet<string>();
            if(layout.generator>=9 && (!content.placed || content.finds.Select(f=>f==null?null:f.room+":"+f.marker).Distinct().Count()!=content.finds.Count
                || content.finds.Where(f=>f!=null).Select(f=>f.position).Distinct().Count()!=content.finds.Count))
                throw new InvalidDataException("Unplaced or duplicate authored dream content.");
            foreach (var find in content.finds)
                if (find == null || string.IsNullOrEmpty(find.id) || !ids.Add(find.id) || find.id.Length > 32
                    || string.IsNullOrEmpty(find.prefab) || find.prefab.Length > 128 || !Enum.IsDefined(typeof(DreamLootCategory), find.category)
                    || find.room < 0 || find.room >= DreamPopulationPlanner.SectionCount(layout) || layout.generator<9 && DreamFloorPlanner.Definition(layout.rooms[find.room].room).kind != DreamRoomKind.Room
                    || find.amount < 1 || find.amount > 100 || find.sellPrice < 0 || find.sellPrice > 10000
                    || find.tier < 1 || find.tier > (content.technology == 0 ? 5 : content.technology) + (find.nextTier ? 1 : 0)
                    || find.nextTier && (find.guaranteed || find.tier != content.technology + 1 || find.category == DreamLootCategory.Coins)
                    || !find.position.Finite || content.placed && !DreamPopulationPlanner.Contains(layout,find.room,find.position)
                    || !DreamPoint.FiniteValue(find.yaw) || find.yaw<0 || find.yaw>=360
                    || layout.generator>=9 && !DreamSpawnPointCatalog.Identifier(find.marker)
                    || find.category == DreamLootCategory.Coins && find.prefab != "Coins")
                    throw new InvalidDataException("Invalid dream find.");
            if (content.finds.Count(f => f.nextTier) > 1 || content.finds.Any(f => f.nextTier) && !content.nextTierRolled)
                throw new InvalidDataException("Duplicate or unrolled next-tier dream find.");
            if ((layout.generator<8 || layout.generator>=9) && layout.floor == 1 && (!content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Food && f.tier == 1)
                || !content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Weapon && f.tier == 1)))
                throw new InvalidDataException("Dream first-floor guarantees missing.");
            if (layout.generator >= 14 && layout.floor == 1 && content.encounter?.kind != DreamEncounterKind.Campfire)
                throw new InvalidDataException("Dream first-floor campfire missing.");
            if (layout.generator >= 15)
            {
                if (!content.finds.Any(f => f.guaranteed && f.tier == content.technology && (f.category == DreamLootCategory.Weapon || f.category == DreamLootCategory.Equipment))
                    || !content.finds.Any(f => f.guaranteed && f.tier == content.technology && f.category == DreamLootCategory.Ammunition))
                    throw new InvalidDataException("Dream equipment or ammunition guarantee missing.");
                if (layout.encounterPlan != (content.encounter == null ? -1 : (int)content.encounter.kind + 1))
                    throw new InvalidDataException("Dream encounter differs from its saved plan.");
            }
            DreamEncounter.Validate(content.encounter, layout, content.placed, content.technology == 0 ? 5 : content.technology);
            DreamEnemyCatalog.ValidateSaved(content, layout);
            DreamFragments.Validate(content, layout);
            DreamEnemyLoot.Validate(content, layout);
            if (layout.generator >= 10 && content.encounter != null && content.finds.Any(f => layout.generator>=13
                ? DreamPopulationPlanner.Reserved(layout,f.room,content.encounter.room) : f.room==content.encounter.room))
                throw new InvalidDataException("Loot in a reserved dream NPC room.");
            if(layout.generator>=11)
            {
                var claims=new HashSet<string>(StringComparer.Ordinal);
                var positions=new HashSet<DreamPoint>();
                void Claim(int room,string marker,DreamPoint position)
                {
                    if(!claims.Add(room+":"+marker) || !positions.Add(position))
                        throw new InvalidDataException("Dream spawn marker used more than once.");
                }
                Claim(layout.nextRoom,layout.nextMarker,layout.next);Claim(layout.wakeRoom,layout.wakeMarker,layout.wake);
                if(layout.generator>=13) Claim(layout.spawnRoom,layout.spawnMarker,layout.spawn);
                if(content.encounter!=null)Claim(content.encounter.room,content.encounter.marker,content.encounter.position);
                foreach(var find in content.finds)Claim(find.room,find.marker,find.position);
                foreach(var enemy in content.enemies)Claim(enemy.room,enemy.marker,enemy.position);
            }
        }
    }
    internal static class DreamLootPlanner
    {
        internal static DreamFloorContent Generate(DreamFloorLayout layout)
        {
            if (layout.kind != DreamFloorKind.Dungeon) return DreamChallengeCatalog.Current.Generate(layout);
            if (layout.generator >= 9) return DreamAuthoredContent.Generate(layout, DreamSpawnPointCatalog.Current);
            var catalog = DreamLootCatalog.Current;
            var rng = new DreamRandom(unchecked(((ulong)(uint)layout.seed | (ulong)(uint)layout.floor << 32)
                ^ (ulong)catalog.version * 0xD6E8FEB86659FD93UL));
            var rooms = Enumerable.Range(0, layout.rooms.Count)
                .Where(i => DreamFloorPlanner.Definition(layout.rooms[i].room).kind == DreamRoomKind.Room).ToArray();
            if (rooms.Length == 0) throw new InvalidOperationException("New dream floor has no room for loot.");
            var content = new DreamFloorContent { tableVersion = catalog.version, technology = catalog.Tier(layout.floor).level,
                upgradeBaseCost = catalog.upgradeBaseCost };
            void Add(DreamLootCategory category, bool guaranteed)
            {
                var tier = catalog.Tier(layout.floor);
                var item = category == DreamLootCategory.Coins ? null : tier.Pick(category, rng);
                content.finds.Add(new DreamFind { id = "find-" + content.finds.Count, category = category,
                    prefab = item?.prefab ?? "Coins",
                    amount = item == null ? 5 + rng.Next(8) + (tier.level - 1) * 3 : item.minimum + rng.Next(item.maximum - item.minimum + 1),
                    tier = tier.level, guaranteed = guaranteed,
                    room = guaranteed ? rooms[0] : rooms[rng.Next(rooms.Length)] });
            }
            // The random test loot is paused for new floors until authored markers
            // are available. Historical content and independent encounters remain valid.
            if(layout.generator<8)
            {
                if (layout.floor == 1) { Add(DreamLootCategory.Food, true); Add(DreamLootCategory.Weapon, true); }
                int attempts = Math.Min(catalog.maximumFinds - content.finds.Count, Math.Max(2, layout.rooms.Count / 3));
                for (int i = 0; i < attempts; i++)
                {
                    if (rng.Next(10000) >= catalog.additionalChance * 10000) continue;
                    Add(catalog.Category(catalog.Tier(layout.floor), rng), false);
                }
            }
            content.encounter = DreamEncounter.Generate(layout);
            DreamFloorContent.Validate(content, layout);
            return content;
        }
    }
}
