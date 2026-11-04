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
        int maximumAttempts=0;
        for(int seed=0;seed<100;seed++)
        {
            var layout=DreamFloorPlanner.Generate(seed,1);
            DreamFloorPlanner.Validate(layout);
            maximumAttempts=Math.Max(maximumAttempts,layout.attempt);
            check(layout.rooms.Count>=6 && layout.rooms.Count<=10, "Seed "+seed+": 6-10 rooms, validated collision-free connected graph and caps");
            check(layout.rooms.Any(r=>DreamFloorPlanner.Definition(r.room).sunken)
                && layout.rooms.Any(r=>!DreamFloorPlanner.Definition(r.room).sunken), "Seed "+seed+": real mixed-theme connection");
            check(DreamFloorPlanner.Depth(layout,layout.exit)>=3,"Seed "+seed+": one distant exit at maximum graph depth");
            check(DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.Generate(seed,1)),"Seed "+seed+": reproducible exact layout");
            check(DreamCodec.Encode(layout).Length<16384,"Seed "+seed+": compact layout stays below 16 KiB");
            var saved=DreamCodec.Copy(layout);DreamFloorPlanner.Validate(saved);
            check(DreamCodec.Encode(saved)==DreamCodec.Encode(layout),"Seed "+seed+": persisted transforms/graph/caps/anchors round-trip exactly");
            var next=DreamFloorPlanner.Generate(seed,2);
            check(DreamCodec.Encode(next)!=DreamCodec.Encode(layout),"Seed "+seed+": next floor participates in generation seed");
        }
        System.Console.WriteLine("100 seeds: maximum successful retry index="+maximumAttempts);
        var sample=DreamFloorPlanner.Generate(77,1);
        void Reject(Action<DreamFloorLayout> mutate,string description)
        {
            var invalid=DreamCodec.Copy(sample);mutate(invalid);
            try {DreamFloorPlanner.Validate(invalid);}
            catch(InvalidDataException) {check(true,description);return;}
            throw new Exception("Invalid layout accepted: "+description);
        }
        var run=new DreamRun {id=Guid.NewGuid().ToString("N"),world=1,player=2,slot=0,seed=77,layout=DreamCodec.Copy(sample),
            state=DreamRunState.Active,character=new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50}};
        var old=DreamCodec.Copy(run);
        DreamRunRules.Advance(run,DreamCodec.Copy(run.character),1);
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
