using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamGenerator13Checks
{
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string label)
        {try{action();}catch(InvalidDataException){check(true,label);return;}throw new Exception("FAIL: "+label);}
        var markers=DreamSpawnPointCatalog.Current;markers.Validate();
        check(markers.rooms.Count==10 && markers.Markers("forestcrypt_EndCap3").Any(m=>m.Allows(DreamMarkerType.Exit)&&m.Allows(DreamMarkerType.Loot))
            && !markers.Markers("forestcrypt_room1").Any(m=>m.Allows(DreamMarkerType.Loot)),"Latest ForestCrypt export includes the shared shelf marker and revised room markers");
        var starts=new System.Collections.Generic.HashSet<int>();int encounters=0,capUses=0,expanded=0,maxRooms=0;
        DreamFloorLayout sample=null;DreamFloorContent sampleContent=null;
        foreach(int floor in new[]{1,2,5,6,12,13,20,40,49})
        {
            int trials=floor<=20?20:2,minEnemies=int.MaxValue;
            for(int seed=0;seed<trials;seed++)
            {
                var layout=DreamFloorPlanner.Generate(seed,floor);var content=DreamLootPlanner.Generate(layout);
                DreamFloorPlanner.Validate(layout);DreamFloorContent.Validate(content,layout);
                var start=markers.Points(layout,DreamMarkerType.Enemy).Single(p=>p.room==layout.spawnRoom && p.id==layout.spawnMarker);
                bool valid=layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && layout.spawn.Equals(DreamFloorPlanner.Add(start.position,DreamFloorPlanner.P(0,.2f,0)))
                    && layout.spawnYaw==start.yaw && DreamFloorPlanner.Definition(layout.rooms[layout.spawnRoom].room).kind==DreamRoomKind.Room
                    && content.enemies.Count>=DreamPopulationPlanner.StageFloor(floor) && content.enemies.All(e=>!DreamPopulationPlanner.Reserved(layout,e.room,layout.spawnRoom)
                        && markers.Points(layout,DreamMarkerType.Enemy).Any(p=>p.room==e.room && p.id==e.marker && p.position.Equals(e.position)))
                    && !DreamPopulationPlanner.Reserved(layout,layout.nextRoom,layout.spawnRoom)
                    && !DreamPopulationPlanner.Reserved(layout,layout.wakeRoom,layout.spawnRoom)
                    && DreamSpawnPointCatalog.Separate(layout.next,layout.wake);
                if(content.encounter!=null)
                {
                    int room=content.encounter.room;encounters++;
                    valid &= !content.finds.Any(f=>DreamPopulationPlanner.Reserved(layout,f.room,room))
                        && !content.enemies.Any(e=>DreamPopulationPlanner.Reserved(layout,e.room,room))
                        && !DreamPopulationPlanner.Reserved(layout,layout.nextRoom,room) && !DreamPopulationPlanner.Reserved(layout,layout.wakeRoom,room);
                }
                if(!valid)throw new Exception("Generator 13 invariant failed seed="+seed+" floor="+floor);
                if(seed==0)
                {
                    check(DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.Generate(seed,floor))
                        && DreamCodec.Encode(content)==DreamCodec.Encode(DreamLootPlanner.Generate(layout)),"Deterministic layout and allocation at floor "+floor);
                    var loaded=DreamCodec.Copy(content);foreach(var enemy in loaded.enemies)enemy.dead=true;
                    DreamFloorContent.Validate(loaded,DreamCodec.Copy(layout));
                    check(loaded.enemies.All(e=>e.dead),"Enemy minimum counts saved spawns and never respawns killed enemies: floor "+floor);
                }
                starts.Add(layout.spawnRoom);minEnemies=Math.Min(minEnemies,content.enemies.Count);
                capUses+=(layout.nextRoom>=layout.rooms.Count?1:0)+(layout.wakeRoom>=layout.rooms.Count?1:0)+content.finds.Count(f=>f.room>=layout.rooms.Count);
                if(layout.rooms.Count>30)expanded++;maxRooms=Math.Max(maxRooms,layout.rooms.Count);
                if(floor==5 && seed==0){sample=layout;sampleContent=content;}
            }
            check(minEnemies>=DreamPopulationPlanner.StageFloor(floor),"Minimum population holds for floor "+floor+": minimum="+minEnemies+" trials="+trials);
        }
        check(starts.Count>5 && starts.Any(i=>i>0),"Player starts vary across authored rooms rather than staying in room zero");
        check(encounters>0 && capUses>0,"Real rolls exercise exclusive NPC rooms and shelf loot/exits: NPCs="+encounters+" capUses="+capUses);
        check(expanded==0 && maxRooms<=DreamFloorPlanner.MaximumRooms,"New staged population does not expand room count for enemies");
        var emptyRoll=DreamCodec.Copy(DreamEnemyCatalog.Current);emptyRoll.roomChance=new double[256];
        var filled=DreamCodec.Copy(sampleContent);var legacySample=DreamCodec.Copy(sample);legacySample.generator=13;emptyRoll.Populate(legacySample,markers,filled);
        check(filled.enemies.Count==sample.floor,"Historical zero-roll rules retain their absolute-floor minimum");
        var chance=DreamEnemyCatalog.Current;
        check(Enumerable.Range(1,199).All(f=>chance.MarkerChance(f+1)>chance.MarkerChance(f)),"Enemy marker chance increases through and beyond the old table's last floor");
        Reject(()=>{var bad=DreamCodec.Copy(sampleContent);bad.enemies.RemoveRange(0,bad.enemies.Count-sample.floor+1);DreamFloorContent.Validate(bad,sample);},"Saved floor with fewer originally spawned enemies than its floor number is rejected");
        Reject(()=>{var bad=DreamCodec.Copy(sampleContent);bad.enemies[0].room=sample.spawnRoom;bad.enemies[0].position=DreamFloorPlanner.Sub(sample.spawn,DreamFloorPlanner.P(0,.2f,0));DreamFloorContent.Validate(bad,sample);},"Saved enemy in the player room is rejected");
        // Start in the middle of a chain: root depth must not stand in for the
        // actual route distance from the chosen arrival room.
        var shared=new DreamSpawnPointCatalog {rooms=new System.Collections.Generic.List<DreamRoomMarkers> {
            new DreamRoomMarkers {id="forestcrypt_room1"}}};
        for(int i=0;i<6;i++) shared.rooms[0].markers.Add(new DreamSpawnMarkerData {id="shared_"+i,
            types=Enum.GetNames(typeof(DreamMarkerType)),position=new[]{(i%3-1)*1.25f,-1.5f,(i/3==0?-1f:1f)},yaw=90});
        var chain=new DreamFloorLayout {generator=13,floor=2,spawnRoom=2,spawnMarker="shared_0",
            rooms=Enumerable.Range(0,4).Select(i=>new DreamPlacement {room="forestcrypt_room1",parent=i-1,position=DreamFloorPlanner.P(i*12,0,0)}).ToList()};
        chain.spawn=DreamFloorPlanner.Add(chain.rooms[2].position,DreamFloorPlanner.Add(shared.rooms[0].markers[0].Point,DreamFloorPlanner.P(0,.2f,0)));
        check(shared.PlanExits(chain) && chain.nextRoom==0 && chain.wakeRoom==0,
            "Both exits choose the farthest feasible room by route from a middle-room start");
        bool npcFound=false;
        for(int seed=0;seed<128;seed++)
        {
            chain.seed=seed;var content=DreamAuthoredContent.Generate(chain,shared);
            if(content.encounter==null)continue;npcFound=true;
            int room=content.encounter.room;
            if(room==0 || room==2 || content.finds.Any(f=>f.room==room) || content.enemies.Any(e=>e.room==room))
                throw new Exception("Shared-marker NPC room was not exclusive.");
            Reject(()=>{var bad=DreamCodec.Copy(content.encounter);bad.room=chain.nextRoom;bad.position=chain.next;
                DreamEncounter.Validate(bad,chain,true,5);},"Saved NPC cannot share the exit room");
            break;
        }
        check(npcFound,"Multi-purpose markers still permit an exclusive NPC room after exit and enemy reservations");
        foreach(int version in new[]{8,9,10,11,12})
        {
            var old=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v"+version);DreamPersistence.ValidateRun(old);
            var layout=DreamCodec.Encode(old.layout);var content=DreamCodec.Encode(old.content);
            DreamRunRules.RecoverAfterRestart(old);DreamContentPlacement.Resolve(old);DreamPersistence.ValidateRun(old);
            check(DreamCodec.Encode(old.layout)==layout && DreamCodec.Encode(old.content)==content,"Generator "+version+" retains exact saved positions, population and states after restart");
        }
    }
}
