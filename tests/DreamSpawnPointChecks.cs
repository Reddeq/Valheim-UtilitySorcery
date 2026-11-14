using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamSpawnPointChecks
{
    internal static void Navigation(Action<bool,string> check)
    {
        // A preflight IsAreaReady rejected locally built landings before native
        // teleport could request their unloaded sectors. Unity physics is not simulated here.
        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        string[] Calls(TypeDefinition type,string method) => type.Methods.Single(m=>m.Name==method)
            .Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().Select(m=>m.Name).ToArray();
        var editor=mod.MainModule.Types.Single(t=>t.Name=="DreamRoomShowroom");
        var teleport=mod.MainModule.Types.Single(t=>t.Name=="DreamTeleportService");
        var navigate=Calls(editor,"Navigate");
        check(!navigate.Contains("IsAreaReady") && !navigate.Contains("SafeSurface")
            && Array.IndexOf(navigate,"SupportedSurface")>=0 && Array.IndexOf(navigate,"SupportedSurface")<Array.IndexOf(navigate,"Begin"),
            "Showroom checks local support before starting teleport without requiring a preloaded destination sector");
        var support=Calls(teleport,"SupportedSurface");
        check(support.Contains("Raycast") && support.Contains("Clear") && !support.Contains("IsAreaReady"),
            "Local landing preflight retains physical support and capsule clearance checks");
        var ordinary=Calls(teleport,"SafeSurface");
        check(Array.IndexOf(ordinary,"IsAreaReady")>=0 && Array.IndexOf(ordinary,"IsAreaReady")<Array.IndexOf(ordinary,"SupportedSurface"),
            "Ordinary safe-surface callers retain destination-area readiness");
        var completion=Calls(teleport,"CheckReadiness");
        check(completion.Contains("IsAreaReady") && completion.Contains("SafeSurface") && Calls(teleport,"Gate").Contains("Ready"),
            "Teleport completion still waits for destination loading and support while protection is held");
    }

    internal static void ToolMaterial(Action<bool,string> check)
    {
        // Regression guard for the shader-stripping failure seen in Player.log.
        // Inspect shipped IL; shader rendering itself requires an in-game check.
        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var editor=mod.MainModule.Types.Single(t=>t.Name=="DreamRoomShowroom");
        var setup=editor.Methods.Single(m=>m.Name=="EnsureTool").Body.Instructions;
        var calls=setup.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m=>m.DeclaringType.Name=="Shader" && m.Name=="Find")
            && calls.Any(m=>m.DeclaringType.Name=="Canvas" && m.Name=="GetDefaultCanvasMaterial"),
            "Marker setup uses the native UI material without a stripped shader-name lookup");
        var allCalls=editor.NestedTypes.Concat(new[]{editor}).SelectMany(t=>t.Methods).Where(m=>m.HasBody)
            .SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(allCalls.Any(m=>m.DeclaringType.Name=="Material" && m.Name==".ctor"
            && m.Parameters.Count==1 && m.Parameters[0].ParameterType.FullName=="UnityEngine.Material")
            && allCalls.Any(m=>m.DeclaringType.Name=="Texture2D" && m.Name=="get_whiteTexture"),
            "Marker colors clone the native material and replace its texture with white");
        var strings=setup.Select(i=>i.Operand).OfType<string>().ToArray();
        check(new[]{"unity_GUIZTestMode","UNITY_UI_CLIP_RECT","UNITY_UI_ALPHACLIP"}.All(strings.Contains),
            "World marker material retains depth testing and removes canvas clipping modes");
    }

    // Mathematical fixtures only. These coordinates are not an authored geometry catalog.
    private static DreamSpawnPointCatalog Fixture()
    {
        var result=new DreamSpawnPointCatalog();
        foreach(var definition in DreamCatalogData.Current.Rooms)
        {
            var room=new DreamRoomMarkers {id=definition.id};result.rooms.Add(room);
            float y=definition.ports[0].point.y+.125f;
            foreach(var input in new[]{("loot_a","Loot",-.25f,-.25f),("loot_b","Loot",.25f,.25f),
                ("loot_c","Loot",-.25f,.25f),("merchant","Merchant",.4f,0f),("craftsman","Craftsman",-.4f,0f),
                ("exit_a","Exit",0f,-1f),("exit_b","Exit",0f,1f),("enemy_a","Enemy",0f,0f),("enemy_b","Enemy",0f,.5f)})
                room.markers.Add(new DreamSpawnMarkerData {id=input.Item1,type=input.Item2,position=new[]{input.Item3,y,input.Item4},yaw=22.5f});
        }
        return DreamSpawnPointCatalog.Load(result.Json());
    }
    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action action,string message)
        {
            try {action();}catch(InvalidDataException){check(true,message);return;}
            catch(InvalidOperationException){check(true,message);return;}
            catch(System.Runtime.Serialization.SerializationException){check(true,message);return;}
            throw new Exception("FAIL: "+message);
        }
        var catalog=Fixture();var json=catalog.Json();
        // The installed Mono-targeted Harmony cannot initialize AccessTools under
        // standalone .NET 8. Inspect the real signatures without executing Unity/Harmony.
        using(var game=AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location))
        {
            var native=game.MainModule.Types.Single(t=>t.Name=="Player");
            check(new[]{"UpdateAvailablePiecesList","SetupPlacementGhost","UpdatePlacementGhost","TryPlacePiece","PlacePiece","RemovePiece","FindHoverObject","AddKnownPiece"}
                .All(name=>native.Methods.Count(m=>m.Name==name)==1)
                && native.Fields.Single(f=>f.Name=="m_placementGhost").FieldType.FullName=="UnityEngine.GameObject",
                "Showroom patch/accessor targets exist uniquely in the installed Player assembly");
        }
        check(DreamSpawnPointCatalog.Current.Enabled && DreamFloorPlanner.Generate(1,1).generator==DreamFloorPlanner.AuthoredGeneratorVersion,"Confirmed production catalog activates the current authored generator");
        catalog.rooms.Reverse();foreach(var room in catalog.rooms)room.markers.Reverse();
        check(catalog.Json()==json,"Canonical JSON ignores room and marker input order");
        var reordered=DreamSpawnPointCatalog.Load(catalog.Json());
        check(reordered.Fingerprint==catalog.Fingerprint,"Stable marker revision fingerprints canonical JSON");
        foreach(var modify in new Action<DreamSpawnPointCatalog>[] {
            c=>c.version=3,c=>c.roomCatalogVersion=2,c=>c.rooms[0].id="unknown_room",
            c=>c.rooms.Add(c.rooms[0]),c=>c.rooms[0].markers.Add(c.rooms[0].markers[0]),
            c=>c.rooms[0].markers[0].id="../marker",c=>c.rooms[0].markers[0].type="ExitNext",
            c=>c.rooms[0].markers[0].type="0",c=>c.rooms[0].markers[0].position=new[]{1f,2f},
            c=>c.rooms[0].markers[0].position[1]=float.NaN,c=>c.rooms[0].markers[0].position[0]=10000,
            c=>c.rooms[0].markers[0].yaw=float.PositiveInfinity,c=>c.rooms[0].markers[0].yaw=360 })
        {var invalid=DreamSpawnPointCatalog.Load(json);modify(invalid);Reject(invalid.Validate,"Invalid catalog metadata/marker rejected");}
        Reject(()=>DreamSpawnPointCatalog.Load("{broken"),"Broken JSON rejected");
        var empty=new DreamSpawnPointCatalog();
        Reject(()=>DreamFloorPlanner.GenerateAuthored(7,1,empty),"Empty authored plan fails rather than falling back to generated positions");
        var noLoot=DreamSpawnPointCatalog.Load(json);
        foreach(var room in noLoot.rooms)room.markers.RemoveAll(m=>m.Kind==DreamMarkerType.Loot);
        Reject(()=>DreamFloorPlanner.GenerateAuthored(7,1,noLoot),"Planning rejects a first floor without guaranteed loot slots");
        var noExit=DreamSpawnPointCatalog.Load(json);
        foreach(var room in noExit.rooms)room.markers.RemoveAll(m=>m.Kind==DreamMarkerType.Exit);
        Reject(()=>DreamFloorPlanner.GenerateAuthored(7,2,noExit),"Planning rejects floors without two exits");
        var point=DreamFloorPlanner.P(.3125f,-1.875f,1.625f);
        for(int turn=0;turn<4;turn++)
        {
            var rotated=DreamFloorPlanner.Rotate(point,turn);
            check(rotated.y==point.y && DreamFloorPlanner.Rotate(rotated,-turn).Equals(point),"Room rotation preserves fractional height and inverse transform: "+turn);
            var definition=catalog.rooms[0];var marker=definition.markers.First(m=>m.Kind==DreamMarkerType.Loot);
            marker.position[1]=-.875f;
            var layout=new DreamFloorLayout {rooms=new List<DreamPlacement> {new DreamPlacement {room=definition.id,position=point,turn=turn}}};
            var placed=catalog.Points(layout,DreamMarkerType.Loot).First(m=>m.id==marker.id);
            check(placed.position.y==point.y-.875f && placed.yaw==(marker.yaw+turn*90)%360
                && placed.position.Equals(DreamFloorPlanner.Add(point,DreamFloorPlanner.Rotate(marker.Point,turn))),"Marker projection preserves elevated surface and yaw at turn "+turn);
        }
        catalog=DreamSpawnPointCatalog.Load(json);
        var counts=new Dictionary<Room.Theme,int>();var encounters=new HashSet<DreamEncounterKind>();
        int seed=0,additional=0,unfilled=0,differentRooms=0;var timer=Stopwatch.StartNew();
        while(seed<1000)
        {
            var layout=DreamFloorPlanner.GenerateAuthored(seed++,1,catalog);
            var theme=DreamFloorPlanner.Definition(layout.rooms[0].room).theme;
            counts[theme]=counts.GetValueOrDefault(theme)+1;
            var content=DreamAuthoredContent.Generate(layout,catalog);
            DreamFloorPlanner.Validate(layout);DreamFloorContent.Validate(content,layout);
            if(layout.nextRoom!=layout.wakeRoom)differentRooms++;
            bool valid=layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && DreamSpawnPointCatalog.Separate(layout.next,layout.wake)
                && DreamPopulationPlanner.Distance(layout,layout.spawnRoom,layout.nextRoom)==catalog.Points(layout,DreamMarkerType.Exit)
                    .Where(p=>!DreamPopulationPlanner.Reserved(layout,p.room,layout.spawnRoom)).Max(p=>DreamPopulationPlanner.Distance(layout,layout.spawnRoom,p.room))
                && content.placed && content.finds.Count(f=>f.guaranteed)==3
                && content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Food && f.tier==1)
                && content.finds.Any(f=>f.guaranteed && f.category==DreamLootCategory.Weapon && f.tier==1)
                && content.finds.All(f=>catalog.Points(layout,DreamMarkerType.Loot).Any(p=>p.room==f.room && p.id==f.marker && p.position.Equals(f.position) && p.yaw==f.yaw))
                && DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.GenerateAuthored(layout.seed,1,reordered))
                && DreamCodec.Encode(content)==DreamCodec.Encode(DreamAuthoredContent.Generate(layout,reordered));
            if(content.encounter!=null)
            {
                var npc=content.encounter;encounters.Add(npc.kind);
                valid &= (npc.kind==DreamEncounterKind.Campfire ? DreamEncounter.CampfirePoints(layout,catalog)
                    : catalog.Points(layout,npc.kind==DreamEncounterKind.Merchant?DreamMarkerType.Merchant:DreamMarkerType.Craftsman))
                    .Any(p=>p.room==npc.room && p.id==npc.marker && p.position.Equals(npc.position) && p.yaw==npc.yaw);
            }
            var loaded=DreamCodec.Copy(layout);DreamFloorPlanner.Validate(loaded);
            valid &= DreamCodec.Encode(layout)==DreamCodec.Encode(loaded);
            content.finds[0].taken=true;
            if(content.encounter?.kind==DreamEncounterKind.Merchant)content.encounter.offers[0].sold=true;
            content.operations.Add(Guid.NewGuid().ToString("N"));content.sequence=1;content.lastOperation=content.operations[0];
            var saved=DreamCodec.Copy(content);DreamFloorContent.Validate(saved,loaded);
            valid &= saved.finds[0].taken && saved.operations.SequenceEqual(content.operations)
                && DreamCodec.Encode(saved)==DreamCodec.Encode(content);
            check(valid,"Authored deterministic transforms, exits, guarantees, NPC and saved content seed="+layout.seed);
            additional+=content.finds.Count(f=>!f.guaranteed);
            unfilled+=catalog.Points(layout,DreamMarkerType.Loot).Count-content.finds.Count;
        }
        timer.Stop();
        check(encounters.SetEquals(new[]{DreamEncounterKind.Campfire}) && additional>0 && unfilled>0 && differentRooms>0,"First-floor campfire, partial loot filling and exits in different rooms occur");
        System.Console.WriteLine("Authored fixture seeds: "+string.Join(", ",counts.Select(p=>p.Key+"="+p.Value))+"; elapsed="+timer.ElapsedMilliseconds+" ms");
        var npcLayout=DreamFloorPlanner.GenerateAuthored(6,5,catalog);
        npcLayout.generator=13; npcLayout.encounterPlan=0;
        var withoutNPC=DreamSpawnPointCatalog.Load(json);
        foreach(var room in withoutNPC.rooms)room.markers.RemoveAll(m=>m.Kind==DreamMarkerType.Merchant || m.Kind==DreamMarkerType.Craftsman);
        check(Enumerable.Range(0,200).All(i=>{npcLayout.seed=i;return DreamEncounter.Generate(npcLayout,withoutNPC)==null;}),"Missing NPC marker omits the optional encounter");
        foreach(int floor in new[]{4,8,16})
        for(int laterSeed=0;laterSeed<20;laterSeed++)
        {
            var later=DreamFloorPlanner.GenerateAuthored(laterSeed,floor,catalog);var content=DreamAuthoredContent.Generate(later,catalog);
            DreamFloorContent.Validate(content,later);
            check(content.finds.Count(f=>f.guaranteed)==2 && content.finds.All(f=>f.tier<=DreamLootCatalog.Current.Tier(floor).level+(f.nextTier?1:0)),"Authored higher-floor loot retains guarantees and technology limits: "+floor+"/"+laterSeed);
        }
        var directory=Path.Combine(Path.GetTempPath(),"DreamMarkerChecks-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var workspace=new DreamMarkerWorkspace(directory);
            workspace.Edit(c=>{c.rooms=catalog.rooms;});workspace.Export();
            string working=File.ReadAllText(workspace.WorkingPath);
            var reopened=new DreamMarkerWorkspace(directory);
            check(reopened.Data.Json()==workspace.Data.Json(),"Editor restart loads exact fractional marker data");
            File.WriteAllText(workspace.ExportPath,"{broken");
            Reject(workspace.Import,"Invalid import rejected before replacement");
            check(workspace.Data.Json()==catalog.Json() && File.ReadAllText(workspace.WorkingPath)==working,"Invalid import preserves memory and durable working file");
            bool failed=false;
            using(var locked=new FileStream(workspace.WorkingPath,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                try {workspace.Edit(c=>c.rooms.Clear());}catch(IOException){failed=true;}
            check(failed && workspace.Data.Json()==catalog.Json() && File.ReadAllText(workspace.WorkingPath)==working,"Failed atomic save leaves previous editor data intact");
            File.WriteAllText(workspace.ExportPath,json);workspace.Import();
            check(workspace.Data.Json()==json && DreamSpawnPointCatalog.Current.Json()!=json,"Editor import cannot replace embedded production catalog");
            File.WriteAllText(workspace.WorkingPath,"{damaged autosave");
            var recovery=new DreamMarkerWorkspace(directory,false);recovery.Import();
            check(recovery.Data.Json()==json && File.ReadAllText(workspace.WorkingPath+".bak")=="{damaged autosave","Explicit import recovers a broken autosave and preserves its backup");
            workspace.SetTypes(workspace.Data.rooms[0].id,workspace.Data.rooms[0].markers[0].id,new[]{"Loot"});
            var initial=workspace.Data.rooms[0].markers[0];var markerRoom=workspace.Data.rooms[0].id;
            foreach(var expected in new[]{"Enemy","Merchant","Craftsman","Exit","Loot"})
            {
                workspace.Cycle(markerRoom,initial.id);
                var actual=workspace.Data.Markers(markerRoom).Single(m=>m.id==initial.id);
                check(actual.Types.SequenceEqual(new[]{expected}) && actual.yaw==initial.yaw && actual.position.SequenceEqual(initial.position),"Persisted marker cycle preserves identity and transform: "+expected);
            }
        }
        finally
        {foreach(var file in Directory.GetFiles(directory))File.Delete(file);Directory.Delete(directory);}
        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var editor=mod.MainModule.Types.Single(t=>t.Name=="DreamRoomShowroom");
        var editorCalls=editor.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!editorCalls.Any(m=>m.DeclaringType.Name=="ZDOMan" || m.DeclaringType.Name=="DreamCharacterContext" || m.DeclaringType.Name=="DreamPersistence"),"Showroom has no ZDO, dream inventory or run-save factories");
        var authored=mod.MainModule.Types.Single(t=>t.Name=="DreamAuthoredContent");
        check(!authored.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>()
            .Any(m=>m.DeclaringType.Name=="Physics" || m.DeclaringType.Name=="DreamRoom"),"Authored runtime content performs no physics or temporary room construction");
        foreach(var patch in editor.NestedTypes.Where(t=>t.Name=="Place" || t.Name=="DirectPlace" || t.Name=="Demolish"))
            check(patch.Methods.Any(m=>m.Name=="Prefix" && m.ReturnType.FullName=="System.Boolean"),"Local build/demolition hook can suppress native side effects: "+patch.Name);
        check(editor.NestedTypes.Any(t=>t.Name=="Discovery"),"Marker discovery has an explicit native recipe-persistence guard");
        var historicalRun=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v8");
        var historical=historicalRun.layout;var historicalContent=historicalRun.content;
        historicalContent.encounter=null;historicalContent.placed=true;
        var oldJson=DreamCodec.Encode(historical);var oldContent=DreamCodec.Encode(historicalContent);
        var oldRun=new DreamRun {id=Guid.NewGuid().ToString("N"),world=12,player=34,slot=0,seed=historical.seed,floor=2,
            region=DreamFloorPlanner.P(32,5000,32),layout=historical,content=historicalContent,state=DreamRunState.Active,confirmed=true,
            character=new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50}};
        oldRun.destination=DreamFloorPlanner.Add(oldRun.region,historical.spawn);oldRun.character.position=oldRun.destination;
        var original=DreamCodec.Copy(oldRun);
        DreamRunRules.RecoverAfterRestart(oldRun);DreamPersistence.ValidateRun(oldRun);DreamContentPlacement.Resolve(oldRun);
        check(oldRun.layout.generator==8 && DreamCodec.Encode(oldRun.layout)==oldJson && DreamCodec.Encode(oldRun.content)==oldContent
            && oldRun.character.inventory=="AQID","Generator 8 restart preserves historical exits, placed content and temporary inventory");
        oldRun.previousFloor=original;DreamRunRules.RollbackTransition(oldRun);
        check(DreamCodec.Encode(oldRun.layout)==oldJson && DreamCodec.Encode(oldRun.content)==oldContent,"Generator 8 rollback retains exact historical floor data");
        var arena=DreamArenaPlanner.Generate(3,1);arena.spawnPointVersion=1;
        Reject(()=>DreamFloorPlanner.Validate(arena),"Dungeon marker metadata cannot leak into an arena save");
        DreamLayoutCompatibilityChecks.Run(check);
        DreamPersistenceChecks.Run(check);
    }
}
