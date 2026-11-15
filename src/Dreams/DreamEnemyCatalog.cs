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
    internal sealed class DreamEnemy
    {
        [DataMember] public string id, marker, prefab;
        [DataMember] public int room;
        [DataMember] public DreamPoint position;
        [DataMember] public float yaw;
        [DataMember] public bool dead;
        [DataMember(EmitDefaultValue = false)] public int wave;
        [DataMember(EmitDefaultValue = false)] public bool spawned;
    }
    [DataContract]
    internal sealed class DreamEnemyEntry
    {
        [DataMember(IsRequired = true)] public string id, prefab;
        [DataMember(IsRequired = true)] public int weight, firstFloor, lastFloor;
    }
    [DataContract]
    internal sealed class DreamEnemyCatalog
    {
        private const ulong SpeciesStream = 0x1D8E4E27C47D124FUL;
        [DataMember(IsRequired = true)] public int version, secondEnemyFirstFloor;
        [DataMember(IsRequired = true)] public double[] roomChance;
        [DataMember(IsRequired = true)] public double secondEnemyChance, secondEnemyGrowth, secondEnemyMaximumChance;
        [DataMember(IsRequired = true)] public List<DreamEnemyEntry> entries;
        private static readonly Lazy<DreamEnemyCatalog> current = new Lazy<DreamEnemyCatalog>(() =>
        {
            using var stream = typeof(DreamEnemyCatalog).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.Enemies");
            using var reader = new StreamReader(stream ?? throw new InvalidDataException("Dream enemy catalog missing."));
            return Load(reader.ReadToEnd());
        });
        internal static DreamEnemyCatalog Current => current.Value;
        internal static DreamEnemyCatalog Load(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var result = (DreamEnemyCatalog)new DataContractJsonSerializer(typeof(DreamEnemyCatalog)).ReadObject(stream);
            result.Validate(); result.entries = result.entries.OrderBy(e => e.id, StringComparer.Ordinal).ToList();
            return result;
        }
        internal void Validate()
        {
            bool Chance(double n) => !double.IsNaN(n) && n >= 0 && n <= 1;
            if (version < 1 || version > 1000000 || secondEnemyFirstFloor < 1 || roomChance == null || roomChance.Length < 1
                || roomChance.Length > 1000 || roomChance.Any(n => !Chance(n))
                || !Chance(secondEnemyChance) || !Chance(secondEnemyGrowth) || !Chance(secondEnemyMaximumChance)
                || secondEnemyChance > secondEnemyMaximumChance || entries == null || entries.Count < 1 || entries.Count > 128
                || entries.Any(e => e == null || !DreamSpawnPointCatalog.Identifier(e.id) || !DreamSpawnPointCatalog.Identifier(e.prefab)
                    || e.weight < 1 || e.weight > 10000 || e.firstFloor < 1 || e.lastFloor != 0 && e.lastFloor < e.firstFloor)
                || entries.Select(e => e.id).Distinct().Count() != entries.Count)
                throw new InvalidDataException("Invalid dream enemy catalog.");
        }
        internal double RoomChance(int floor) => roomChance[Math.Min(Math.Max(1,floor),roomChance.Length)-1];
        internal double MarkerChance(int floor) => floor<=roomChance.Length ? RoomChance(floor)
            : 1-(1-roomChance[roomChance.Length-1])*Math.Pow(.95,floor-roomChance.Length);
        internal double SecondChance(int floor) => floor < secondEnemyFirstFloor ? 0
            : Math.Min(secondEnemyMaximumChance, secondEnemyChance + (floor-secondEnemyFirstFloor)*secondEnemyGrowth);
        internal void Populate(DreamFloorLayout layout, DreamSpawnPointCatalog markers, DreamFloorContent content)
        {
            if(layout.generator>=13) {PopulateMarkers(layout,markers,content);return;}
            content.enemyTableVersion = version; content.enemies = new List<DreamEnemy>();
            var rng = markers.Random(layout, DreamSpawnPointCatalog.EnemyStream, version);
            var species = markers.Random(layout, SpeciesStream, version);
            var allowed = entries.Where(e => e.firstFloor <= layout.floor && (e.lastFloor == 0 || e.lastFloor >= layout.floor))
                .OrderBy(e => e.id, StringComparer.Ordinal).ToArray();
            if (allowed.Length == 0) return;
            var used = new HashSet<DreamPoint>(content.finds.Select(f => f.position)) { layout.next, layout.wake };
            foreach (var room in markers.Points(layout, DreamMarkerType.Enemy)
                .Where(p => p.room != 0 && (content.encounter == null || p.room != content.encounter.room))
                .GroupBy(p => p.room).OrderBy(g => g.Key))
            {
                var pool = room.Where(p => !used.Contains(p.position)).GroupBy(p => p.position).Select(g => g.First()).ToList();
                if (pool.Count == 0 || rng.Next(10000) >= RoomChance(layout.floor)*10000) continue;
                int count = 1 + (layout.floor >= secondEnemyFirstFloor && pool.Count > 1
                    && rng.Next(10000) < SecondChance(layout.floor)*10000 ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    var point = pool[rng.Next(pool.Count)]; pool.Remove(point); used.Add(point.position);
                    int ticket = species.Next(allowed.Sum(e => e.weight));
                    var entry = allowed[0];
                    foreach (var candidate in allowed) { ticket -= candidate.weight; if (ticket < 0) { entry = candidate; break; } }
                    content.enemies.Add(new DreamEnemy { id = "enemy-" + content.enemies.Count, room = point.room,
                        marker = point.id, prefab = entry.prefab, position = point.position, yaw = point.yaw });
                }
            }
        }
        private void PopulateMarkers(DreamFloorLayout layout, DreamSpawnPointCatalog markers, DreamFloorContent content)
        {
            content.enemyTableVersion=version;content.enemies=new List<DreamEnemy>();
            var rng=markers.Random(layout,DreamSpawnPointCatalog.EnemyStream,version);
            var species=markers.Random(layout,SpeciesStream,version);
            var allowed=entries.Where(e=>e.firstFloor<=layout.floor && (e.lastFloor==0 || e.lastFloor>=layout.floor))
                .OrderBy(e=>e.id,StringComparer.Ordinal).ToArray();
            var used=new HashSet<DreamPoint>(content.finds.Select(f=>f.position));
            var points=DreamPopulationPlanner.EnemyPoints(layout,markers,content.encounter?.room??-1)
                .Where(p=>!used.Contains(p.position)).ToList();
            int minimum = DreamPopulationPlanner.Minimum(layout);
            if(allowed.Length==0 || points.Count<minimum)
                throw new InvalidOperationException("Insufficient authored enemy capacity for dream floor "+layout.floor+".");
            void Add(DreamMarkerPlacement point)
            {
                int ticket=species.Next(allowed.Sum(e=>e.weight));var entry=allowed[0];
                foreach(var candidate in allowed) {ticket-=candidate.weight;if(ticket<0){entry=candidate;break;}}
                content.enemies.Add(new DreamEnemy {id="enemy-"+content.enemies.Count,room=point.room,
                    marker=point.id,prefab=entry.prefab,position=point.position,yaw=point.yaw});
            }
            var remaining=new List<DreamMarkerPlacement>();
            if (layout.generator >= 16)
            {
                // Sample the guaranteed subset first, then roll each free marker once.
                for (int i = 0; i < minimum; i++)
                { int index = rng.Next(points.Count); Add(points[index]); points.RemoveAt(index); }
                foreach (var point in points)
                    if (rng.Next(10000) < DreamPopulationPlanner.AdditionalChance(layout.floor) * 10000) Add(point);
                return;
            }
            foreach(var point in points)
                if(rng.Next(10000)<MarkerChance(layout.floor)*10000)Add(point);else remaining.Add(point);
            // Complete the minimum without moving markers or sharing an occupied slot.
            while(content.enemies.Count<layout.floor)
            {int index=rng.Next(remaining.Count);Add(remaining[index]);remaining.RemoveAt(index);}
        }
        // Validate saved decisions without consulting today's balance/species tables.
        internal static void ValidateSaved(DreamFloorContent content, DreamFloorLayout layout)
        {
            if (layout.generator < 10)
            {
                if (content.enemies != null || content.enemyTableVersion != 0) throw new InvalidDataException("Enemies in a historical dream floor.");
                return;
            }
            var enemies = content.enemies;
            // Keep all rejection rules, but identify the failed invariant. A generic
            // message cannot distinguish an allocation conflict from a bad transform.
            string Label(string value) => value==null ? "null" : value.Substring(0,Math.Min(value.Length,128));
            void Reject(string reason, DreamEnemy enemy = null) => throw new InvalidDataException(
                "Invalid saved dream enemies; reason="+reason+" floor="+layout.floor+" seed="+layout.seed
                +" generator="+layout.generator+" spawnRoom="+DreamPopulationPlanner.StartRoom(layout)
                +" npcRoom="+(content.encounter?.room.ToString()??"none")+" count="+(enemies?.Count.ToString()??"null")
                +" markerHash="+layout.spawnPointHash+(enemy==null?"":" enemy="+Label(enemy.id)+" room="+enemy.room+" marker="+Label(enemy.marker)));
            if(content.enemyTableVersion<1 || content.enemyTableVersion>1000000 || enemies==null
                || enemies.Count>(layout.generator>=13?4096:256)) Reject("metadata");
            if(layout.generator>=13 && enemies.Count<DreamPopulationPlanner.Minimum(layout)) Reject("minimum");
            foreach(var enemy in enemies)
            {
                if(enemy==null) Reject("null-enemy");
                if(!DreamSpawnPointCatalog.Identifier(enemy.id) || !DreamSpawnPointCatalog.Identifier(enemy.marker)
                    || !DreamSpawnPointCatalog.Identifier(enemy.prefab)) Reject("identifier",enemy);
                if(enemy.room<0 || enemy.room>=DreamPopulationPlanner.SectionCount(layout)) Reject("room-index",enemy);
                if(layout.generator>=13 ? DreamPopulationPlanner.Reserved(layout,enemy.room,layout.spawnRoom) : enemy.room==0) Reject("start-room",enemy);
                if(content.encounter!=null && (layout.generator>=13 ? DreamPopulationPlanner.Reserved(layout,enemy.room,content.encounter.room)
                    : enemy.room==content.encounter.room)) Reject("npc-room",enemy);
                if(!enemy.position.Finite || !DreamPopulationPlanner.Contains(layout,enemy.room,enemy.position))
                    Reject("position="+enemy.position.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","
                        +enemy.position.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","
                        +enemy.position.z.ToString("R",System.Globalization.CultureInfo.InvariantCulture),enemy);
                if(!DreamPoint.FiniteValue(enemy.yaw) || enemy.yaw<0 || enemy.yaw>=360) Reject("yaw",enemy);
            }
            if(enemies.Select(e=>e.id).Distinct().Count()!=enemies.Count) Reject("duplicate-id");
            if(enemies.Select(e=>e.room+":"+e.marker).Distinct().Count()!=enemies.Count) Reject("duplicate-marker");
            if(enemies.Select(e=>e.position).Distinct().Count()!=enemies.Count) Reject("duplicate-position");
            foreach(var enemy in enemies)
                if(content.finds.Any(f=>f.position.Equals(enemy.position)) || enemy.position.Equals(layout.next) || enemy.position.Equals(layout.wake))
                    Reject("occupied-position",enemy);
            if(layout.generator<13 && enemies.GroupBy(e=>e.room).Any(g=>g.Count()>(layout.floor<4?1:2))) Reject("legacy-room-limit");
        }
    }
}
