using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Input;

internal static class DreamMultiMarkerChecks
{
    private static readonly string[] rooms={"forestcrypt_Corridor1","forestcrypt_room1","forestcrypt_new_Burialchamber03","forestcrypt_new_BurialChamber02"};
    // Allocation-only fixtures: real room definitions and cardinal transforms,
    // with a small synthetic parent graph; no Unity geometry or fake dependencies.
    private static DreamFloorLayout Layout(int seed=0,int floor=1) => new DreamFloorLayout {
        generator=11,catalog=3,seed=seed,floor=floor,
        rooms=rooms.Select((id,i)=>new DreamPlacement {room=id,position=DreamFloorPlanner.P(i*24,0,0),turn=i%4,parent=i-1}).ToList()
    };
    private static DreamSpawnMarkerData Marker(string id,float x,float z,params string[] types) => new DreamSpawnMarkerData {
        id=id,position=new[]{x,.5f,z},yaw=22.5f,types=types
    };
    private static DreamSpawnPointCatalog Catalog(params DreamSpawnMarkerData[][] markers) => new DreamSpawnPointCatalog {
        rooms=markers.Select((m,i)=>new DreamRoomMarkers {id=rooms[i],markers=m.ToList()}).ToList()
    };
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string name)
        {try {action();}catch(InvalidDataException){check(true,name);return;}throw new Exception("FAIL: "+name);}
        const string legacy="{\"version\":1,\"roomCatalogVersion\":3,\"rooms\":[{\"id\":\"forestcrypt_room1\",\"markers\":[{\"id\":\"old_marker\",\"type\":\"Merchant\",\"position\":[0.3125,-0.875,1.625],\"yaw\":22.5}]}]}";
        var old=DreamSpawnPointCatalog.Load(legacy);var oldMarker=old.rooms[0].markers[0];
        check(old.version==2 && oldMarker.Types.SequenceEqual(new[]{"Merchant"}) && oldMarker.type==null
            && oldMarker.id=="old_marker" && oldMarker.Point.Equals(DreamFloorPlanner.P(.3125f,-.875f,1.625f)) && oldMarker.yaw==22.5f,
            "Schema 1 type migrates to a single allowed type without changing authored transform or ID");
        check(old.Json().Contains("\"types\":[\"Merchant\"]") && !old.Json().Contains("\"type\":"),"Export writes schema 2 arrays without legacy type fields");
        var names=Enum.GetNames(typeof(DreamMarkerType));
        for(int mask=1;mask<32;mask++)
        {
            var types=names.Where((n,i)=>(mask&(1<<i))!=0).ToArray();
            var data=Catalog(new[]{Marker("combination",.3125f,1.625f,types)});
            var json=data.Json();var loaded=DreamSpawnPointCatalog.Load(json);
            check(loaded.rooms[0].markers[0].Types.SequenceEqual(types)
                && names.All(n=>loaded.rooms[0].markers[0].Allows((DreamMarkerType)Enum.Parse(typeof(DreamMarkerType),n))==types.Contains(n)),
                "All nonempty type combinations round-trip: "+mask);
            data.rooms[0].markers[0].types=types.Reverse().ToArray();
            check(data.Json()==json && data.Fingerprint==loaded.Fingerprint,"Type order cannot change serialized catalog or RNG revision: "+mask);
        }
        foreach(var types in new[]{Array.Empty<string>(),new[]{"Loot","Loot"},new[]{"Loot","ExitWake"},new[]{"0"},new string[]{null}})
            Reject(()=>Catalog(new[]{Marker("invalid",0,0,types)}).Validate(),"Empty, repeated or unknown allowed types rejected");
        var ambiguous=Catalog(new[]{Marker("ambiguous",0,0,"Enemy")});ambiguous.rooms[0].markers[0].type="Loot";
        Reject(ambiguous.Validate,"Conflicting legacy type and types are rejected");

        // The farthest Exit/Loot marker must yield to two Exit-only slots so that
        // the remaining two Loot slots can satisfy mandatory first-floor items.
        var constrained=Catalog(new[]{Marker("food_slot",0,0,"Loot")},
            new[]{Marker("exit_a",0,-1,"Exit"),Marker("exit_b",0,1,"Exit")},
            new[]{Marker("far_shared",0,0,"Loot","Exit")});
        for(int seed=0;seed<64;seed++)
        {
            var layout=Layout(seed);check(constrained.PlanExits(layout),"Exit reservation leaves guaranteed loot capacity: "+seed);
            check(layout.nextRoom==1 && layout.wakeRoom==1,"Exit selection skips an infeasible farther shared marker: "+seed);
            var content=DreamAuthoredContent.Generate(layout,constrained);
            check(content.finds.Count==2 && content.finds.All(f=>f.guaranteed) && content.enemies.Count==0,"Mandatory finds consume the remaining slots before optional objects: "+seed);
        }
        var impossible=Catalog(new[]{Marker("a",0,-1,"Loot","Exit"),Marker("b",0,1,"Loot","Exit"),Marker("c",.5f,0,"Loot")});
        check(!impossible.PlanExits(Layout()),"Three overlapping-purpose slots cannot supply two exits and two mandatory finds");
        var npcOnlyLoot=Catalog(new[]{Marker("a",-.5f,0,"Loot","Merchant","Craftsman"),Marker("b",.5f,0,"Loot")},
            new[]{Marker("next",0,-1,"Exit"),Marker("wake",0,1,"Exit")});
        for(int seed=0;seed<128;seed++)
        {
            var layout=Layout(seed);npcOnlyLoot.PlanExits(layout);
            var content=DreamAuthoredContent.Generate(layout,npcOnlyLoot);
            check(content.encounter==null && content.finds.Count(f=>f.guaranteed)==2,"Optional NPC yields its only loot-bearing room to first-floor guarantees: "+seed);
        }
        // Exact requested Merchant/Craftsman/Exit combination: both slots are
        // reserved by exits and cannot also host a rolled NPC on a later floor.
        var sharedNpcExits=Catalog(Array.Empty<DreamSpawnMarkerData>(),new[]{
            Marker("a",0,-1,"Merchant","Craftsman","Exit"),Marker("b",0,1,"Merchant","Craftsman","Exit")});
        for(int seed=0;seed<128;seed++)
        {
            var layout=Layout(seed,5);sharedNpcExits.PlanExits(layout);
            var content=DreamAuthoredContent.Generate(layout,sharedNpcExits);
            check(content.encounter==null,"NPC cannot reuse an already reserved multi-purpose exit: "+seed);
        }

        var all=Catalog(Enumerable.Range(0,4).Select(i=>Enumerable.Range(0,6)
            .Select(m=>Marker("shared_"+m,(m%3-1)*.8f,m<3?-1:1,names)).ToArray()).ToArray());
        var reversed=DreamSpawnPointCatalog.Load(all.Json());reversed.rooms.Reverse();
        foreach(var room in reversed.rooms){room.markers.Reverse();foreach(var marker in room.markers)Array.Reverse(marker.types);}
        var npcKinds=new HashSet<DreamEncounterKind>();int enemies=0;DreamFloorLayout sampleLayout=null;DreamFloorContent sample=null;
        foreach(int floor in new[]{1,5})
        for(int seed=0;seed<256;seed++)
        {
            var layout=Layout(seed,floor);if(!all.PlanExits(layout))throw new Exception("All-purpose allocation failed");
            var content=DreamAuthoredContent.Generate(layout,all);DreamFloorContent.Validate(content,layout);
            var keys=new HashSet<string>();var positions=new HashSet<DreamPoint>();
            bool valid=true;
            void Claim(int room,string id,DreamPoint position,DreamMarkerType type)
            {
                valid &= keys.Add(room+":"+id) && positions.Add(position)
                    && all.Markers(layout.rooms[room].room).Single(m=>m.id==id).Allows(type);
            }
            Claim(layout.nextRoom,layout.nextMarker,layout.next,DreamMarkerType.Exit);Claim(layout.wakeRoom,layout.wakeMarker,layout.wake,DreamMarkerType.Exit);
            if(content.encounter!=null)
            {
                var npc=content.encounter;npcKinds.Add(npc.kind);
                Claim(npc.room,npc.marker,npc.position,npc.kind==DreamEncounterKind.Merchant?DreamMarkerType.Merchant:DreamMarkerType.Craftsman);
                valid &= content.finds.All(f=>f.room!=npc.room) && content.enemies.All(e=>e.room!=npc.room);
            }
            foreach(var find in content.finds)Claim(find.room,find.marker,find.position,DreamMarkerType.Loot);
            foreach(var enemy in content.enemies){Claim(enemy.room,enemy.marker,enemy.position,DreamMarkerType.Enemy);valid &= enemy.room!=0;}
            enemies+=content.enemies.Count;
            if(floor==1)valid &= content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Food)
                && content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Weapon);
            var second=Layout(seed,floor);reversed.PlanExits(second);
            valid &= DreamCodec.Encode(content)==DreamCodec.Encode(DreamAuthoredContent.Generate(second,reversed));
            var replay=DreamCodec.Copy(content);DreamEnemyCatalog.Current.Populate(layout,reversed,replay);
            valid &= DreamCodec.Encode(content)==DreamCodec.Encode(replay);
            check(valid,"One actual purpose per marker, reserved NPC room, safe start room and deterministic selection: "+floor+"/"+seed);
            if(sample==null && content.encounter==null && content.enemies.Count>0){sample=content;sampleLayout=layout;}
        }
        check(npcKinds.Count==2 && enemies>0,"Both NPC kinds and enemies occur without reusing reserved multi-purpose markers");
        var duplicate=DreamCodec.Copy(sample);duplicate.finds[0].room=sampleLayout.nextRoom;duplicate.finds[0].marker=sampleLayout.nextMarker;
        duplicate.finds[0].position=DreamFloorPlanner.Add(sampleLayout.rooms[sampleLayout.nextRoom].position,DreamFloorPlanner.P(.123f,.6f,.456f));
        Reject(()=>DreamFloorContent.Validate(duplicate,sampleLayout),"Saved marker identity cannot be reused even with a different saved position");
        sample.finds[0].taken=true;sample.enemies[0].dead=true;
        sample.operations.Add("abcdef1234567890abcdef1234567890");sample.sequence=1;sample.lastOperation=sample.operations[0];
        var restored=DreamCodec.Copy(sample);DreamFloorContent.Validate(restored,sampleLayout);
        check(DreamCodec.Encode(restored)==DreamCodec.Encode(sample),"Selected purposes, object prefabs, pickups, deaths and receipts persist without another roll");

        var directory=Path.Combine(Path.GetTempPath(),"DreamMultiMarkers-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"spawn_points.working.json");File.WriteAllText(path,legacy);
            var workspace=new DreamMarkerWorkspace(directory);
            check(File.ReadAllText(path)==legacy && workspace.Data.version==2,"Opening a legacy autosave migrates in memory without rewriting the user's file");
            workspace.SetTypes("forestcrypt_room1","old_marker",new[]{"Merchant","Craftsman","Exit"});workspace.Export();
            var marker=new DreamMarkerWorkspace(directory).Data.rooms[0].markers[0];
            check(marker.Label=="Merchant / Craftsman / Exit" && marker.id==oldMarker.id && marker.yaw==oldMarker.yaw && marker.Point.Equals(oldMarker.Point),
                "Multi-selection autosaves and restarts with unchanged authoring identity and transform");
            var before=File.ReadAllText(path);
            Reject(()=>workspace.SetTypes("forestcrypt_room1","old_marker",Array.Empty<string>()),"Workspace refuses deselecting every type");
            check(File.ReadAllText(path)==before,"Invalid empty selection cannot replace a durable autosave");
            workspace.Cycle("forestcrypt_room1","old_marker");
            check(workspace.Data.rooms[0].markers[0].Types.SequenceEqual(new[]{"Craftsman"}),"Short press after a multi-selection returns to the next single type");
            File.WriteAllText(workspace.ExportPath,legacy);workspace.Import();
            check(workspace.Data.rooms[0].markers[0].Types.SequenceEqual(new[]{"Merchant"}),"Import accepts a legacy one-type JSON without replacing marker identity");
            File.WriteAllText(workspace.ExportPath,legacy.Replace("\"type\":\"Merchant\"","\"types\":[]"));
            var saved=workspace.Data.Json();Reject(workspace.Import,"Empty types in imported JSON rejected");
            check(workspace.Data.Json()==saved,"Failed multi-type import retains the current editor workspace");
        }
        finally{foreach(var file in Directory.GetFiles(directory))File.Delete(file);Directory.Delete(directory);}
        var gesture=new AbilityHoldGesture();gesture.Press(0,DreamSpawnMarker.HoldSeconds);
        check(gesture.Tick(true,true,.2f)==AbilityGestureAction.None && gesture.Tick(false,true,.25f)==AbilityGestureAction.Tap
            && gesture.Tick(false,true,.3f)==AbilityGestureAction.None,"Short press produces one cycle only after release");
        gesture.Press(1,DreamSpawnMarker.HoldSeconds);
        check(gesture.Tick(true,true,1.6f)==AbilityGestureAction.Hold && gesture.Tick(true,true,1.8f)==AbilityGestureAction.None
            && gesture.Tick(false,true,1.9f)==AbilityGestureAction.None,"Holding opens one menu and never produces a tap cycle");
        gesture.Press(2,DreamSpawnMarker.HoldSeconds);gesture.Reset();
        check(gesture.Tick(false,true,2.2f)==AbilityGestureAction.None,"Closing/cancelling an editor gesture cannot cycle a marker");
        var historical=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v10");DreamPersistence.ValidateRun(historical);
        var oldLayout=DreamCodec.Encode(historical.layout);var oldContent=DreamCodec.Encode(historical.content);
        var previous=DreamCodec.Copy(historical);
        DreamRunRules.RecoverAfterRestart(historical);DreamContentPlacement.Resolve(historical);DreamPersistence.ValidateRun(historical);
        check(historical.layout.generator==10 && historical.content.version==2 && historical.layout.spawnPointVersion==1
            && DreamCodec.Encode(historical.layout)==oldLayout && DreamCodec.Encode(historical.content)==oldContent
            && historical.content.encounter.offers[0].sold && historical.content.finds[0].taken && historical.content.enemies[0].dead,
            "Real generator 10 restart preserves exact single-purpose decisions, sold stock, pickup and death state");
        historical.state=DreamRunState.Active;
        DreamRunRules.Advance(historical,DreamCodec.Copy(historical.character),historical.checkpoint+1);
        check(historical.layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && historical.content.version==4 && historical.layout.spawnPointVersion==2,"Only the next newly generated floor adopts current multi-purpose rules");
        historical.previousFloor=previous;DreamRunRules.RollbackTransition(historical);DreamPersistence.ValidateRun(historical);
        check(DreamCodec.Encode(historical.layout)==oldLayout && DreamCodec.Encode(historical.content)==oldContent,"Rollback retains the exact historical generator 10 floor");
    }
}
