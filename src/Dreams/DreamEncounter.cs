using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamEncounterKind { Merchant = 0, Craftsman = 1, Campfire = 2 }
    [DataContract]
    internal sealed class DreamOffer
    {
        [DataMember] public string id, prefab;
        [DataMember] public int amount, price, tier;
        [DataMember] public bool sold;
    }
    [DataContract]
    internal sealed class DreamEncounter
    {
        internal const int WorldMerchantGenerator = 17, MaximumOffers = 9;
        [DataMember] public DreamEncounterKind kind;
        [DataMember] public int room;
        [DataMember] public DreamPoint position;
        [DataMember(EmitDefaultValue = false)] public float yaw;
        [DataMember(EmitDefaultValue = false)] public string marker;
        [DataMember] public List<DreamOffer> offers = new List<DreamOffer>();
        internal static DreamEncounter Generate(DreamFloorLayout layout, DreamSpawnPointCatalog markers = null)
        {
            var catalog = DreamLootCatalog.Current;
            var rng = Random(layout, markers);
            var kind = Kind(layout, markers);
            // Preserve the stock/placement RNG position used by historical floors.
            rng.Next(10000);
            if (!kind.HasValue) return null;
            bool guaranteed = layout.generator >= 15 || kind.Value == DreamEncounterKind.Campfire;
            if (guaranteed && markers == null) throw new InvalidOperationException("Dream encounter requires authored NPC markers: " + kind.Value);
            var encounter = new DreamEncounter { kind = kind.Value };
            if (markers != null)
            {
                var points = encounter.kind == DreamEncounterKind.Campfire ? CampfirePoints(layout, markers)
                    : markers.Points(layout, encounter.kind == DreamEncounterKind.Merchant ? DreamMarkerType.Merchant : DreamMarkerType.Craftsman);
                if(layout.generator>=12)points=points.Where(p=>!DreamPopulationPlanner.Reserved(layout,p.room,DreamPopulationPlanner.StartRoom(layout))).ToList();
                if(layout.generator>=13)points=points.Where(p=>!DreamPopulationPlanner.Reserved(layout,p.room,layout.nextRoom)
                    && !DreamPopulationPlanner.Reserved(layout,p.room,layout.wakeRoom)
                    && DreamPopulationPlanner.CanFill(layout,markers,p.room,lootNeeded:DreamAuthoredContent.GuaranteeCount(layout))).ToList();
                if(layout.generator>=11)points=points.Where(p=>!p.position.Equals(layout.next) && !p.position.Equals(layout.wake)).ToList();
                if (layout.generator >= 10)
                {
                    var loot = markers.Points(layout, DreamMarkerType.Loot);
                    // First-floor guarantees take priority over an optional encounter.
                    points = points.Where(p => layout.floor != 1 || loot.Where(l => l.room != p.room
                        && !l.position.Equals(layout.next) && !l.position.Equals(layout.wake))
                        .Select(l => l.position).Distinct().Count() >= 2).ToList();
                    var awayFromExits = points.Where(p => p.room != layout.nextRoom && p.room != layout.wakeRoom).ToList();
                    if (awayFromExits.Count > 0) points = awayFromExits;
                }
                if (points.Count == 0)
                {
                    if (guaranteed) throw new InvalidOperationException("Required dream encounter has no authored room: " + kind.Value);
                    return null;
                }
                var point = points[rng.Next(points.Count)];
                encounter.room = point.room; encounter.position = point.position; encounter.yaw = point.yaw; encounter.marker = point.id;
            }
            else
            {
                var rooms = Enumerable.Range(0, layout.rooms.Count).Where(i => (layout.generator<12 || i!=0)
                    && DreamFloorPlanner.Definition(layout.rooms[i].room).kind == DreamRoomKind.Room
                    && DreamFloorPlanner.Definition(layout.rooms[i].room).size.x >= 8 && DreamFloorPlanner.Definition(layout.rooms[i].room).size.z >= 8).ToArray();
                if (rooms.Length == 0) return null;
                encounter.room = rooms[rng.Next(rooms.Length)];
            }
            if (encounter.kind != DreamEncounterKind.Merchant) return encounter;
            var tier = catalog.Tier(layout.floor);
            encounter.offers = Stock(tier, rng, layout.generator);
            return encounter;
        }
        internal static List<DreamOffer> Stock(DreamLootTier tier, DreamRandom rng, int generator)
        {
            var offers = new List<DreamOffer>();
            var stock = tier.items.Where(i => !i.disabled).OrderBy(i => i.prefab, StringComparer.Ordinal).ToList();
            int historicalCount = 3 + rng.Next(3);
            int count = Math.Min(stock.Count, generator >= WorldMerchantGenerator ? MaximumOffers : historicalCount);
            for (int i = 0; i < count; i++)
            {
                // The first three offers cover food, a weapon and equipment.
                var pool = i < 3 ? stock.Where(entry => entry.Category == (DreamLootCategory)i).ToArray() : stock.ToArray();
                if (pool.Length == 0) pool = stock.ToArray();
                int ticket = rng.Next(pool.Sum(entry => entry.weight)); var item = pool[0];
                foreach (var entry in pool) { ticket -= entry.weight; if (ticket < 0) { item = entry; break; } }
                stock.Remove(item);
                bool food = item.Category == DreamLootCategory.Food;
                offers.Add(new DreamOffer { id = "offer-" + i, prefab = item.prefab, tier = tier.level,
                    amount = item.minimum + rng.Next(item.maximum - item.minimum + 1), price = tier.level * (food ? 6 : 18) });
            }
            return offers;
        }
        private static DreamRandom Random(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
            => markers != null ? markers.Random(layout, DreamSpawnPointCatalog.NpcStream, DreamLootCatalog.Current.version)
                : new DreamRandom(unchecked(((ulong)(uint)layout.seed | (ulong)(uint)layout.floor << 32)
                    ^ (ulong)DreamLootCatalog.Current.version * 0xA0761D6478BD642FUL));
        internal static DreamEncounterKind? Kind(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
            => layout.generator >= 15 && layout.encounterPlan != 0 ? (layout.encounterPlan < 0 ? (DreamEncounterKind?)null
                : (DreamEncounterKind)(layout.encounterPlan - 1)) : Roll(layout, Random(layout, markers));
        internal static int Decision(int seed, int floor, DreamSpawnPointCatalog markers)
        {
            var layout = new DreamFloorLayout { seed = seed, floor = floor, generator = 14 };
            var kind = Roll(layout, Random(layout, markers));
            return kind.HasValue ? (int)kind.Value + 1 : -1;
        }
        private static DreamEncounterKind? Roll(DreamFloorLayout layout, DreamRandom rng)
        {
            var catalog = DreamLootCatalog.Current;
            int roll = rng.Next(10000);
            if (layout.generator >= 14 && layout.floor == 1) return DreamEncounterKind.Campfire;
            if (roll < catalog.merchantChance * 10000) return DreamEncounterKind.Merchant;
            if (roll < (catalog.merchantChance + catalog.craftsmanChance) * 10000) return DreamEncounterKind.Craftsman;
            if (layout.generator >= 14 && roll < (catalog.merchantChance + catalog.craftsmanChance + catalog.campfireChance) * 10000)
                return DreamEncounterKind.Campfire;
            return null;
        }

        internal static List<DreamMarkerPlacement> CampfirePoints(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
            => markers.Points(layout, DreamMarkerType.Merchant).Concat(markers.Points(layout, DreamMarkerType.Craftsman))
                .Where(p => !DreamPopulationPlanner.Reserved(layout, p.room, DreamPopulationPlanner.StartRoom(layout))
                    && !DreamPopulationPlanner.Reserved(layout, p.room, layout.nextRoom)
                    && !DreamPopulationPlanner.Reserved(layout, p.room, layout.wakeRoom)
                    && DreamPopulationPlanner.CanFill(layout, markers, p.room, lootNeeded: DreamAuthoredContent.GuaranteeCount(layout)))
                .GroupBy(p => p.room + ":" + p.id).Select(g => g.First())
                .OrderBy(p => p.room).ThenBy(p => p.id, StringComparer.Ordinal).ToList();

        internal static void Validate(DreamEncounter encounter, DreamFloorLayout layout, bool placed, int technology)
        {
            if (encounter == null) return;
            if (!Enum.IsDefined(typeof(DreamEncounterKind), encounter.kind) || encounter.room < 0 || encounter.room >= DreamPopulationPlanner.SectionCount(layout)
                || layout.generator>=12 && DreamPopulationPlanner.Reserved(layout,encounter.room,DreamPopulationPlanner.StartRoom(layout))
                || layout.generator>=13 && (DreamPopulationPlanner.Reserved(layout,encounter.room,layout.nextRoom)
                    || DreamPopulationPlanner.Reserved(layout,encounter.room,layout.wakeRoom))
                || layout.generator<9 && DreamFloorPlanner.Definition(layout.rooms[encounter.room].room).kind != DreamRoomKind.Room
                || !encounter.position.Finite || placed && (layout.generator>=9
                    ? !DreamPopulationPlanner.Contains(layout,encounter.room,encounter.position)
                    : !DreamContentPlacement.Allowed(layout, encounter.room, encounter.position))
                || !DreamPoint.FiniteValue(encounter.yaw) || encounter.yaw<0 || encounter.yaw>=360
                || layout.generator>=9 && !DreamSpawnPointCatalog.Identifier(encounter.marker)
                || encounter.offers == null || encounter.kind == DreamEncounterKind.Merchant && (encounter.offers.Count < 1 || encounter.offers.Count > MaximumOffers)
                || encounter.kind != DreamEncounterKind.Merchant && encounter.offers.Count != 0
                || encounter.kind == DreamEncounterKind.Campfire && layout.generator < 14
                || encounter.offers.Select(o => o?.id).Distinct().Count() != encounter.offers.Count)
                throw new InvalidDataException("Invalid dream encounter.");
            foreach (var offer in encounter.offers)
                if (offer == null || string.IsNullOrEmpty(offer.id) || offer.id.Length > 32 || string.IsNullOrEmpty(offer.prefab)
                    || offer.prefab.Length > 128 || offer.tier < 1
                    || offer.tier > technology || offer.amount < 1 || offer.amount > 100 || offer.price < 1 || offer.price > 10000)
                    throw new InvalidDataException("Invalid dream merchant stock.");
        }
    }
}
