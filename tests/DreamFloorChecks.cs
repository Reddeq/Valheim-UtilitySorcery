using System;
using System.Linq;
using System.IO;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamFloorChecks
{
    internal static void Run(Action<bool,string> check)
    {
        using var mod=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var types=mod.MainModule.Types;
        var geometry=types.Single(t=>t.Name=="DreamGeometry");
        System.Collections.Generic.IEnumerable<Mono.Cecil.TypeDefinition> Nested(Mono.Cecil.TypeDefinition t)
            => new[]{t}.Concat(t.NestedTypes.SelectMany(Nested));
        check(!Nested(geometry).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Select(i=>i.Operand).OfType<Mono.Cecil.MethodReference>().Any(m=>m.Name=="Instantiate"),
            "Sanitization projects components without instantiating a source prefab or its scripts");
        var removed=(System.Collections.Generic.HashSet<string>)typeof(DreamGeometry).GetField("Content",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
        check(new[]{"CreatureSpawner","Container","Pickable","ItemDrop","Destructible","Trap","Vegvisir","Door"}.All(removed.Contains),
            "Native content and closed gameplay doors are filtered before geometry activation");
        var modules=(string[])typeof(DreamParticleProjection).GetField("Modules",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
        check(modules.All(name=>typeof(UnityEngine.ParticleSystem).GetProperty(name)?.CanRead==true)
            && !modules.Contains("collision") && !modules.Contains("trigger") && !modules.Contains("externalForces"),
            "Visual particle modules use real native APIs and exclude gameplay event modules");
        check(types.Single(t=>t.Name=="DreamParticleProjection").Methods.Where(m=>m.HasBody)
            .SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<Mono.Cecil.MethodReference>()
            .All(m=>m.Name!="Instantiate"),"Particle projection never instantiates source GameObjects or scripts");
        var server=types.Single(t=>t.Name=="DreamRunServer");
        check(server.Methods.Single(m=>m.Name=="AtExit").Body.Instructions.Select(i=>i.Operand).OfType<Mono.Cecil.MethodReference>()
            .Any(m=>m.Name=="IsRoot"),"Exit RPC requires the canonical server-issued root, not merely copied tags");
        check(!types.Single(t=>t.Name=="DreamRunUI").Methods.Any(m=>m.Name=="ShowChoice"),
            "Procedural traversal exposes no wake-or-next choice dialog");
        // Pure bounds arithmetic uses a deliberately offset, oversized model; Unity physics
        // still performs the actual collider validation when the floor is built in game.
        var min=DreamFloorPlanner.P(-2,-.4f,-3);var max=DreamFloorPlanner.P(4,5.6f,1);
        var size=DreamFloorPlanner.Sub(max,min);var fit=DreamExitPresentation.FitScale(size);
        var offset=DreamExitPresentation.Offset(min,max,fit);
        check(size.x*fit<=.50001f && size.z*fit<=.50001f && size.y*fit<=1.35001f,
            "Oversized exit geometry fits the bounded crypt interaction footprint with uniform scale");
        check(Math.Abs((min.x+max.x)*.5f*fit+offset.x)<.00001f
            && Math.Abs(min.y*fit+offset.y)<.00001f
            && Math.Abs((min.z+max.z)*.5f*fit+offset.z)<.00001f,
            "Offset native pivots become horizontally centered with their bottom on the floor");
        check(DreamExitPresentation.FitScale(DreamFloorPlanner.P(.2f,1,.1f))==1,
            "Small exit geometry is never enlarged");
        foreach(var bad in new[]{DreamFloorPlanner.P(0,1,0),DreamFloorPlanner.P(1,0,1),DreamFloorPlanner.P(float.NaN,1,1)})
        {
            try {DreamExitPresentation.FitScale(bad);throw new Exception("Invalid marker bounds accepted");}
            catch(ArgumentOutOfRangeException) {check(true,"Invalid exit geometry bounds fail closed");}
        }
        // A 0.98 m body must have a sampled route around both markers in a 2 m passage.
        // The previous 0.65 m grid can miss this narrow but valid strip beside the rune.
        float routeSample=-.325f,body=.49f;
        check(Math.Abs(routeSample)+body<1 && DreamExitPresentation.RuneSide-DreamExitPresentation.Footprint/2-routeSample>body
            && DreamExitPresentation.WakeSide-.125f-routeSample>body,
            "Narrow crypt passage retains a sampled body-width route beside both solid exit markers");
        using var fixture=typeof(DreamFloorChecks).Assembly.GetManifestResourceStream("DreamFloor-v1.json");
        var regression=(DreamFloorLayout)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(fixture);
        DreamFloorPlanner.Validate(regression);
        check(regression.rooms.Count==9 && regression.exit==5 && regression.rooms[5].room=="forestcrypt_Corridor1"
            && regression.rooms[5].turn==3 && Math.Abs(regression.next.x+49.2f)<.001f && Math.Abs(regression.wake.x+46.8f)<.001f,
            "Reported seed retains its exact rotated corridor and persisted exit anchors");
        var changedPolicy=DreamCodec.Copy(regression);changedPolicy.generator=DreamFloorPlanner.GeneratorVersion;changedPolicy.catalog=DreamFloorPlanner.CatalogVersion;
        try {DreamFloorPlanner.Validate(changedPolicy);throw new Exception("New generator accepted mixed sets");}
        catch(InvalidDataException) {check(true,"Current generator rejects mixed-set floors while the saved v1 floor remains readable");}
        var futureGenerator=DreamCodec.Copy(regression);futureGenerator.generator=99;
        try {DreamFloorPlanner.Validate(futureGenerator);throw new Exception("Unknown generator accepted");}
        catch(InvalidDataException) {check(true,"Unknown generator cannot enter the saved floor pipeline");}
        check(DreamCodec.Encode(DreamCodec.Copy(regression))==DreamCodec.Encode(regression),"Existing mixed floor round-trips without regenerated geometry or changed anchors");
        var savedV2=new DreamFloorLayout {generator=2,catalog=1,exit=5,floor=1,spawn=DreamFloorPlanner.P(0,.2f,0),
            next=DreamFloorPlanner.P(90,.1f,1.2f),wake=DreamFloorPlanner.P(90,.1f,-1.2f),
            bounds=new DreamVolume {min=DreamFloorPlanner.P(-7,-3.5f,-6),max=DreamFloorPlanner.P(97,8.5f,6)}};
        for(int i=0;i<6;i++)savedV2.rooms.Add(new DreamPlacement {room="sunkencrypt_new_Corridor1",position=DreamFloorPlanner.P(18*i,2.5f,0),
            parent=i-1,parentPort=i==0?-1:1,port=i==0?-1:0});
        savedV2.caps.Add(new DreamCap {room=0,port=0});savedV2.caps.Add(new DreamCap {room=5,port=1});
        DreamFloorPlanner.Validate(savedV2);
        check(DreamFloorPlanner.Volumes(savedV2).Count()==11 && DreamCodec.Encode(DreamCodec.Copy(savedV2))==DreamCodec.Encode(savedV2),
            "A saved single-set v2 floor retains its six-metre gaps and exact room/adapter volumes");
        var invalidJoin=DreamCodec.Copy(savedV2);invalidJoin.generator=3;
        try {DreamFloorPlanner.Validate(invalidJoin);throw new Exception("Direct joins accepted six-metre gaps");}
        catch(InvalidDataException) {check(true,"Direct-join version rejects a saved six-metre gap without silently moving rooms");}
        int maximumAttempts=0;var selectedThemes=new System.Collections.Generic.HashSet<Room.Theme>();
        var rotations=new System.Collections.Generic.HashSet<int>();
        for(int seed=0;seed<1000;seed++)
        {
            var layout=DreamFloorPlanner.Generate(seed,1);
            DreamFloorPlanner.Validate(layout);
            maximumAttempts=Math.Max(maximumAttempts,layout.attempt);
            check(layout.rooms.Count>=DreamFloorPlanner.MinimumRooms && layout.rooms.Count<=DreamFloorPlanner.MaximumExpandedRooms, "Seed "+seed+": valid room count, collision-free connected graph and caps");
            foreach(var room in layout.rooms)rotations.Add(room.turn);
            check(layout.rooms.Skip(1).All(room=>
            {
                var delta=DreamFloorPlanner.Sub(DreamFloorPlanner.Port(room,room.port),DreamFloorPlanner.Port(layout.rooms[room.parent],room.parentPort));
                return Math.Abs(delta.x)<.001 && Math.Abs(delta.y)<.001 && Math.Abs(delta.z)<.001;
            }),"Seed "+seed+": every native connection meets directly without a gap or bridge");
            check(DreamFloorPlanner.WalkVolumes(layout).Count()==layout.rooms.Count,"Seed "+seed+": walk sampling uses native room volumes, not cap interiors");
            var theme=DreamFloorPlanner.Definition(layout.rooms[0].room).theme;selectedThemes.Add(theme);
            check(layout.rooms.All(r=>DreamFloorPlanner.Definition(r.room).theme==theme), "Seed "+seed+": every room belongs to the selected set");
            check(Math.Abs(layout.rooms[0].position.y+DreamFloorPlanner.Definition(layout.rooms[0].room).ports[0].point.y)<.001,
                "Seed "+seed+": selected entrance floor is aligned to the teleport plane");
            check(DreamFloorPlanner.Depth(layout,layout.exit)>=3,"Seed "+seed+": one distant exit at maximum graph depth");
            check(DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.Generate(seed,1)),"Seed "+seed+": reproducible exact layout");
            check(DreamCodec.Encode(layout).Length<16384,"Seed "+seed+": compact layout stays below 16 KiB");
            var saved=DreamCodec.Copy(layout);DreamFloorPlanner.Validate(saved);
            check(DreamCodec.Encode(saved)==DreamCodec.Encode(layout),"Seed "+seed+": persisted transforms/graph/caps/anchors round-trip exactly");
            var next=DreamFloorPlanner.Generate(seed,2);
            check(DreamCodec.Encode(next)!=DreamCodec.Encode(layout),"Seed "+seed+": next floor participates in generation seed");
        }
        check(rotations.SetEquals(new[]{0,1,2,3}),"Direct native joins cover all four cardinal rotations across 1000 seeds");
        check(selectedThemes.SetEquals(new[]{Room.Theme.ForestCrypt}),"New dungeon selection uses only ForestCrypt across 1000 seeds");
        System.Console.WriteLine("1000 seeds: maximum successful retry index="+maximumAttempts);
        var sample=DreamFloorPlanner.Generate(77,1);
        void Reject(Action<DreamFloorLayout> mutate,string description)
        {
            var invalid=DreamCodec.Copy(sample);mutate(invalid);
            try {DreamFloorPlanner.Validate(invalid);}
            catch(InvalidDataException) {check(true,description);return;}
            throw new Exception("Invalid layout accepted: "+description);
        }
        var run=new DreamRun {id=Guid.NewGuid().ToString("N"),world=1,player=2,slot=0,seed=regression.seed,layout=DreamCodec.Copy(regression),
            state=DreamRunState.Active,character=new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50}};
        var old=DreamCodec.Copy(run);
        DreamRunRules.Advance(run,DreamCodec.Copy(run.character),1);
        check(run.layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && DreamFloorPlanner.WalkVolumes(run.layout).Count()==run.layout.rooms.Count
            && run.id==old.id && run.character.inventory==old.character.inventory,
            "Advancing a saved old floor creates a direct-join floor and preserves run identity and inventory");
        run.previousFloor=old;
        var resumed=DreamCodec.Copy(run);DreamPersistence.ValidateRun(resumed);
        DreamRunRules.RollbackTransition(resumed);
        check(resumed.floor==old.floor && resumed.seed==old.seed && DreamCodec.Encode(resumed.layout)==DreamCodec.Encode(old.layout)
            && resumed.previousFloor==null,"Failed/unacknowledged floor transition restores the previous persisted layout and embodiment");
        Reject(l=>l.catalog++,"Unknown room catalog fails closed without regeneration");
        Reject(l=>l.rooms[1].parent=1,"Cyclic saved graph rejected");
        Reject(l=>l.rooms[1].position=l.rooms[0].position,"Overlapping saved geometry rejected");
        Reject(l=>l.next=l.spawn,"Exit anchor cannot be moved to the entrance");
        Reject(l=>l.caps.Clear(),"Unclosed portals rejected");
        Reject(l=>l.rooms[0].room="missing","Unavailable native room cannot silently change a persisted floor");
        Reject(l=>l.bounds.max=DreamFloorPlanner.P(999,999,999),"Oversized generation rejected");
    }
}
