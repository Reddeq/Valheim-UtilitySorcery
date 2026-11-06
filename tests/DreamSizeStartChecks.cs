using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamSizeStartChecks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string label)
        {try {action();}catch(InvalidDataException){check(true,label);return;}throw new Exception("FAIL: "+label);}
        var room = DreamFloorPlanner.Definition("forestcrypt_room1");
        check(DreamFloorPlanner.CanStart(room,12) && !room.startAllowed
            && !DreamFloorPlanner.CanStart(DreamFloorPlanner.Definition("forestcrypt_Corridor1"),12)
            && DreamFloorPlanner.CanStart(DreamFloorPlanner.Definition("forestcrypt_Corridor1"),11)
            && DreamCatalogData.Current.EndCaps.All(c=>!DreamFloorPlanner.CanStart(c,12)),
            "Versioned starting-room policy preserves historical corridor roles and excludes new corridor/endcap starts");
        int minimum = int.MaxValue, maximum = 0, retry = 0, startLoot = 0, mainMin = int.MaxValue, mainMax = 0;
        long total = 0; var timer = Stopwatch.StartNew();
        var counts = new HashSet<int>(); var depths = new[] {1,2,3,5,10,15,20,30};
        DreamFloorLayout sample = null;
        for (int seed=0;seed<1000;seed++)
        {
            int floor = depths[seed%depths.Length];
            var layout = DreamFloorPlanner.Generate(seed,floor); var content = DreamLootPlanner.Generate(layout);
            DreamFloorPlanner.Validate(layout); DreamFloorContent.Validate(content,layout);
            int depth = DreamFloorPlanner.Depth(layout,layout.exit);
            bool valid = layout.generator == DreamFloorPlanner.AuthoredGeneratorVersion && layout.rooms.Count >= 18 && layout.rooms.Count <= DreamFloorPlanner.MaximumExpandedRooms
                && DreamFloorPlanner.Definition(layout.rooms[layout.spawnRoom].room).kind == DreamRoomKind.Room
                && DreamFloorPlanner.Box(layout.rooms[layout.spawnRoom]).Contains(layout.spawn)
                && !DreamPopulationPlanner.Reserved(layout,layout.nextRoom,layout.spawnRoom) && !DreamPopulationPlanner.Reserved(layout,layout.wakeRoom,layout.spawnRoom)
                && (content.encounter == null || !DreamPopulationPlanner.Reserved(layout,content.encounter.room,layout.spawnRoom))
                && content.enemies.All(e=>!DreamPopulationPlanner.Reserved(layout,e.room,layout.spawnRoom)) && depth>=12 && depth<=18
                && layout.rooms.All(r=>DreamFloorPlanner.Definition(r.room).theme==Room.Theme.ForestCrypt)
                && content.finds.Count<=DreamLootCatalog.Current.maximumFinds;
            if(floor==1) valid &= content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Food)
                && content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Weapon);
            if(seed<100) valid &= DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.Generate(seed,floor))
                && DreamCodec.Encode(content)==DreamCodec.Encode(DreamLootPlanner.Generate(layout));
            if(!valid)throw new Exception("Size/start invariant failed seed="+seed+" floor="+floor);
            var saved = DreamCodec.Copy(layout); DreamFloorPlanner.Validate(saved);
            if(DreamCodec.Encode(saved)!=DreamCodec.Encode(layout))throw new Exception("Layout round-trip changed seed="+seed);
            minimum=Math.Min(minimum,layout.rooms.Count);maximum=Math.Max(maximum,layout.rooms.Count);
            total+=layout.rooms.Count;counts.Add(layout.rooms.Count);retry=Math.Max(retry,layout.attempt);
            mainMin=Math.Min(mainMin,depth);mainMax=Math.Max(mainMax,depth);
            if(content.finds.Any(f=>DreamPopulationPlanner.Reserved(layout,f.room,layout.spawnRoom)))startLoot++;
            sample ??= layout;
        }
        timer.Stop();
        check(minimum==18 && maximum>=30 && maximum<=DreamFloorPlanner.MaximumExpandedRooms && counts.Count>=13,
            "1000 seeds across eight depths: rooms="+minimum+".."+maximum+" mean="+(total/1000d).ToString("F2")
            +" mainDepth="+mainMin+".."+mainMax+" maxRetry="+retry+" elapsed_ms="+timer.ElapsedMilliseconds);
        check(startLoot>0,"Starting rooms remain eligible for authored loot; floors retain their existing find budget");
        foreach(int seed in new[]{-1,int.MinValue,int.MaxValue})
        {
            var layout=DreamFloorPlanner.Generate(seed,1);DreamFloorContent.Validate(DreamLootPlanner.Generate(layout),layout);
            check(layout.rooms.Count>=18 && layout.rooms.Count<=DreamFloorPlanner.MaximumExpandedRooms,"Signed seed boundary keeps the larger valid floor: "+seed);
        }
        Reject(()=>{var bad=DreamCodec.Copy(sample);bad.nextRoom=bad.spawnRoom;bad.next=bad.spawn;DreamFloorPlanner.Validate(bad);},
            "Saved exit in the player starting room is rejected");
        Reject(()=>{var bad=DreamCodec.Copy(sample);bad.generator=11;DreamFloorPlanner.Validate(bad);},
            "Historical generator 11 cannot accept a newly enlarged layout");
        Reject(()=>DreamEncounter.Validate(new DreamEncounter {kind=DreamEncounterKind.Craftsman,room=sample.spawnRoom,position=sample.spawn,marker="test-npc"},
            sample,true,1),"Saved NPC in the player starting room is rejected");

        // Deliberately small allocation-only fixture: repeat the same template so
        // safety must use the placed instance index rather than a template ID.
        var markers = new DreamSpawnPointCatalog {rooms=new List<DreamRoomMarkers> {new DreamRoomMarkers {id=room.id}}};
        int index=0;
        foreach(var point in new[]{(-1f,-1f),(-1f,1f),(1f,-1f),(1f,1f),(0f,-1.5f),(0f,1.5f)})
            markers.rooms[0].markers.Add(new DreamSpawnMarkerData {id="shared-"+index++,types=Enum.GetNames(typeof(DreamMarkerType)),
                position=new[]{point.Item1,.5f,point.Item2},yaw=0});
        var fixture = new DreamFloorLayout {generator=12,floor=2,rooms=new List<DreamPlacement> {
            new DreamPlacement {room=room.id},new DreamPlacement {room=room.id,parent=0,position=DreamFloorPlanner.P(24,0,0)}}};
        var npcKinds = new HashSet<DreamEncounterKind>(); bool cloneEnemy=false, rootLoot=false;
        for(int seed=0;seed<256;seed++)
        {
            fixture.seed=seed;
            if(!markers.PlanExits(fixture))throw new Exception("Repeated room exit allocation failed.");
            var content=DreamAuthoredContent.Generate(fixture,markers);
            if(fixture.nextRoom!=1 || fixture.wakeRoom!=1 || content.encounter?.room==0 || content.enemies.Any(e=>e.room==0))
                throw new Exception("Starting-instance reservation failed.");
            if(content.encounter!=null)npcKinds.Add(content.encounter.kind);
            cloneEnemy|=content.enemies.Any(e=>e.room==1);rootLoot|=content.finds.Any(f=>f.room==0);
        }
        check(npcKinds.Count==2 && cloneEnemy && rootLoot,
            "All-purpose start markers yield loot only, while another instance of that template still permits NPCs, enemies and exits");
        fixture.rooms.RemoveAt(1);
        check(!markers.PlanExits(fixture),"A floor with Exit markers only in its starting room fails instead of using them");
        check(Enumerable.Range(0,128).All(seed=>{fixture.seed=seed;return DreamEncounter.Generate(fixture,markers)==null;}),
            "Merchant and Craftsman rolls cannot use any marker of the starting instance");
        foreach(int version in new[]{8,9,10,11})
        {
            var old=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v"+version);DreamPersistence.ValidateRun(old);
            var layout=DreamCodec.Encode(old.layout);var content=DreamCodec.Encode(old.content);
            DreamRunRules.RecoverAfterRestart(old);DreamContentPlacement.Resolve(old);
            check(old.layout.rooms.Count<=10 && DreamCodec.Encode(old.layout)==layout && DreamCodec.Encode(old.content)==content,
                "Historical generator "+version+" retains its exact size, entry, exits and content on restart");
            var previous=DreamCodec.Copy(old);old.state=DreamRunState.Active;
            var state=old.character==null ? new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50,position=old.destination}
                : DreamCodec.Copy(old.character);
            DreamRunRules.Advance(old,state,old.checkpoint+1);DreamPersistence.ValidateRun(old);
            check(old.layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && old.layout.rooms.Count>=18 && old.layout.rooms.Count<=DreamFloorPlanner.MaximumExpandedRooms
                && DreamFloorPlanner.Definition(old.layout.rooms[old.layout.spawnRoom].room).kind==DreamRoomKind.Room,
                "Only the next new floor adopts the latest generator after historical generator "+version);
            old.previousFloor=previous;DreamRunRules.RecoverAfterRestart(old);DreamPersistence.ValidateRun(old);
            check(DreamCodec.Encode(old.layout)==layout && DreamCodec.Encode(old.content)==content,
                "Interrupted transition restores the original small generator "+version+" floor");
        }
    }
}
