using System;
using System.Collections.Generic;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Generator 13 allocation rules. Saved transforms never consult today's markers.
    internal static class DreamPopulationPlanner
    {
        private const ulong SpawnStream = 0xB5AD4ECEDA1CE2A9UL;
        internal static int StageFloor(int floor) => 1 + (Math.Max(1, floor) - 1) % 10;
        internal static int Minimum(DreamFloorLayout layout) => layout.generator >= 16 ? StageFloor(layout.floor) : layout.floor;
        internal static double AdditionalChance(int floor) => .20 + .05 * (StageFloor(floor) - 1);
        internal static int StartRoom(DreamFloorLayout layout) => layout.generator >= 13 ? layout.spawnRoom : 0;
        internal static int SectionCount(DreamFloorLayout layout) => layout.rooms.Count + (layout.generator >= 13 ? layout.caps.Count : 0);
        internal static int OwnerRoom(DreamFloorLayout layout, int section) => section < layout.rooms.Count ? section : layout.caps[section-layout.rooms.Count].room;
        internal static DreamPlacement Placement(DreamFloorLayout layout, int section)
        {
            if(section < layout.rooms.Count) return layout.rooms[section];
            var cap=layout.caps[section-layout.rooms.Count];
            return DreamEndCaps.Placement(layout.rooms[cap.room],cap.port,layout.catalog,cap.template);
        }
        internal static bool Contains(DreamFloorLayout layout, int section, DreamPoint point)
        {
            if(section < 0 || section >= SectionCount(layout)) return false;
            var placed=Placement(layout,section);
            var local=DreamFloorPlanner.Rotate(DreamFloorPlanner.Sub(point,placed.position),-placed.turn);
            return DreamSpawnPointCatalog.AuthoringBounds(DreamFloorPlanner.Definition(placed.room)).Contains(local);
        }
        internal static DreamVolume Bounds(DreamFloorLayout layout, int section)
        {
            var placed=Placement(layout,section);
            var bounds=DreamSpawnPointCatalog.AuthoringBounds(DreamFloorPlanner.Definition(placed.room));
            var a=DreamFloorPlanner.Add(placed.position,DreamFloorPlanner.Rotate(bounds.min,placed.turn));
            var b=DreamFloorPlanner.Add(placed.position,DreamFloorPlanner.Rotate(bounds.max,placed.turn));
            return new DreamVolume {min=DreamFloorPlanner.P(Math.Min(a.x,b.x),Math.Min(a.y,b.y),Math.Min(a.z,b.z)),
                max=DreamFloorPlanner.P(Math.Max(a.x,b.x),Math.Max(a.y,b.y),Math.Max(a.z,b.z))};
        }
        internal static bool Reserved(DreamFloorLayout layout, int section, int room) => OwnerRoom(layout,section)==OwnerRoom(layout,room);
        internal static bool IsSpawn(DreamFloorLayout layout, DreamMarkerPlacement point) => layout.generator>=13
            && point.room==layout.spawnRoom && point.id==layout.spawnMarker;
        internal static List<DreamMarkerPlacement> LootPoints(DreamFloorLayout layout, DreamSpawnPointCatalog markers, int npcRoom=-1)
            => markers.Points(layout,DreamMarkerType.Loot).Where(p=>!IsSpawn(layout,p)
                && (npcRoom<0 || !Reserved(layout,p.room,npcRoom))
                && !p.position.Equals(layout.next) && !p.position.Equals(layout.wake))
                .GroupBy(p=>p.position).Select(g=>g.First()).ToList();
        internal static List<DreamMarkerPlacement> EnemyPoints(DreamFloorLayout layout, DreamSpawnPointCatalog markers, int npcRoom=-1)
            => markers.Points(layout,DreamMarkerType.Enemy).Where(p=>!Reserved(layout,p.room,StartRoom(layout))
                && (npcRoom<0 || !Reserved(layout,p.room,npcRoom))
                && !p.position.Equals(layout.next) && !p.position.Equals(layout.wake))
                .GroupBy(p=>p.position).Select(g=>g.First()).ToList();
        internal static bool CanFill(DreamFloorLayout layout, DreamSpawnPointCatalog markers, int npcRoom=-1,
            IEnumerable<DreamPoint> finds=null, int lootNeeded=0)
        {
            var used=new HashSet<DreamPoint>(finds ?? Enumerable.Empty<DreamPoint>());
            var enemies=new HashSet<DreamPoint>(EnemyPoints(layout,markers,npcRoom).Select(p=>p.position).Where(p=>!used.Contains(p)));
            var loot=LootPoints(layout,markers,npcRoom).Where(p=>!used.Contains(p.position)).ToArray();
            int sharedNeeded=Math.Max(0,lootNeeded-loot.Count(p=>!enemies.Contains(p.position)));
            return loot.Length>=lootNeeded && enemies.Count-sharedNeeded>=Minimum(layout);
        }
        internal static int Distance(DreamFloorLayout layout, int from, int to)
        {
            int extra=(from>=layout.rooms.Count?1:0)+(to>=layout.rooms.Count?1:0);
            from=OwnerRoom(layout,from);to=OwnerRoom(layout,to);
            var ancestors=new Dictionary<int,int>();int steps=0;
            for(int node=from;node>=0;node=layout.rooms[node].parent) ancestors.Add(node,steps++);
            steps=0;
            for(int node=to;node>=0;node=layout.rooms[node].parent,steps++)
                if(ancestors.TryGetValue(node,out int depth)) return extra+steps+depth;
            throw new InvalidOperationException("Disconnected dream room graph.");
        }
        internal static bool Plan(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
        {
            var kind = DreamEncounter.Kind(layout, markers);
            bool needsCampfire = kind == DreamEncounterKind.Campfire;
            if(layout.spawnMarker==null)
            {
                // Keep the player's established room-only spawn policy. Every Enemy
                // marker in every placed ordinary room is an eligible arrival anchor.
                var starts=markers.Points(layout,DreamMarkerType.Enemy).Where(p=>p.room<layout.rooms.Count
                    && DreamFloorPlanner.Definition(layout.rooms[p.room].room).kind==DreamRoomKind.Room).ToList();
                if(starts.Count==0) return false;
                var start=starts[markers.Random(layout,SpawnStream).Next(starts.Count)];
                layout.spawnRoom=start.room;layout.spawnMarker=start.id;layout.spawnYaw=start.yaw;
                layout.spawn=DreamFloorPlanner.Add(start.position,DreamFloorPlanner.P(0,.2f,0));
            }
            if(markers.Points(layout,DreamMarkerType.Enemy).Where(p=>!Reserved(layout,p.room,layout.spawnRoom))
                .Select(p=>p.position).Distinct().Count()<Minimum(layout)) return false;
            double SquaredDistance(DreamPoint p)
            {var d=DreamFloorPlanner.Sub(p,layout.spawn);return d.x*d.x+d.y*d.y+d.z*d.z;}
            var rng=markers.Random(layout,DreamSpawnPointCatalog.ExitStream);
            var exits=markers.Points(layout,DreamMarkerType.Exit).Where(p=>!Reserved(layout,p.room,layout.spawnRoom))
                .Select(p=>new {point=p,distance=Distance(layout,layout.spawnRoom,p.room),tie=rng.Next(1000000)})
                .OrderByDescending(p=>p.distance).ThenByDescending(p=>SquaredDistance(p.point.position)).ThenBy(p=>p.tie).Select(p=>p.point).ToList();
            foreach(var next in exits)
            foreach(var wake in exits.Where(p=>DreamSpawnPointCatalog.Separate(next.position,p.position)))
            {
                layout.next=next.position;layout.nextRoom=next.room;layout.nextMarker=next.id;layout.nextYaw=next.yaw;
                layout.wake=wake.position;layout.wakeRoom=wake.room;layout.wakeMarker=wake.id;layout.wakeYaw=wake.yaw;
                if(!CanFill(layout,markers,lootNeeded:DreamAuthoredContent.GuaranteeCount(layout))) continue;
                // A first-floor or rolled campfire must fit alongside loot/enemy
                // guarantees. Try another exit pair/configuration instead of dropping it.
                if(needsCampfire && DreamEncounter.CampfirePoints(layout,markers).Count==0) continue;
                if(layout.generator>=15 && kind.HasValue && !needsCampfire
                    && !markers.Points(layout,kind==DreamEncounterKind.Merchant?DreamMarkerType.Merchant:DreamMarkerType.Craftsman)
                        .Any(p=>!Reserved(layout,p.room,StartRoom(layout)) && !Reserved(layout,p.room,layout.nextRoom)
                            && !Reserved(layout,p.room,layout.wakeRoom)
                            && CanFill(layout,markers,p.room,lootNeeded:DreamAuthoredContent.GuaranteeCount(layout)))) continue;
                layout.spawnPointVersion=2;layout.spawnPointHash=markers.Fingerprint;
                return true;
            }
            return false;
        }
    }
}
