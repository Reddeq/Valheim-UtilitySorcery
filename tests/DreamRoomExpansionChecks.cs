using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamRoomExpansionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=DreamFloorPlanner.Catalog;
        check(DreamFloorPlanner.GeneratorVersion==8 && DreamFloorPlanner.CatalogVersion==3,"Native closure roles have a new generator/catalog pair");
        check(catalog.Count(d=>d.sunken)==8 && catalog.Count(d=>!d.sunken)==12,"20 traversable room templates are distinct from eight caps");
        var promoted=new[]{"forestcrypt_EndCap2","forestcrypt_EndCap3","sunkencrypt_new_Endcap1","sunkencrypt_new_Endcap2"};
        check(promoted.All(id=>DreamEndCaps.Catalog.Any(d=>d.id==id) && !catalog.Any(d=>d.id==id)),"All four native caps remain supported as closures rather than walkable rooms");
        foreach(var input in new[]{(-1829642191,6),(-1338558635,1),(1007941296,3)})
        {
            var reported=DreamFloorPlanner.Generate(input.Item1,input.Item2);
            check(reported.rooms.All(r=>!promoted.Contains(r.room)) && reported.caps.All(c=>!string.IsNullOrEmpty(c.template))
                && DreamCodec.Encode(reported)==DreamCodec.Encode(DreamFloorPlanner.Generate(input.Item1,input.Item2)),"Reported seed preserves deterministic rooms and explicit closures: "+input.Item1);
        }
        using(var stream=typeof(DreamRoomExpansionChecks).Assembly.GetManifestResourceStream("DreamFloor-v6-ForestCrypt.json"))
        {
            var old=(DreamFloorLayout)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            DreamFloorPlanner.Validate(old);
            check(old.rooms[8].room=="forestcrypt_EndCap3" && old.generator==6,"Reported historical candidate remains readable without replacing its geometry");
            var invalid=DreamCodec.Copy(old);invalid.generator=DreamFloorPlanner.GeneratorVersion;invalid.catalog=DreamFloorPlanner.CatalogVersion;
            try {DreamFloorPlanner.Validate(invalid);throw new Exception("Endcap accepted as an ordinary room");}
            catch(InvalidDataException) {check(true,"New generation contract rejects closure templates used as rooms");}
        }
#if DREAM_DIAGNOSTICS
        var stairs=Enumerable.Range(0,7).ToDictionary(i=>(i,0),i=>new UnityEngine.Vector3(i*.325f,i*.2f,0));
        stairs.Add((7,0),new UnityEngine.Vector3(7*.325f,2,0));
        stairs.Add((9,0),new UnityEngine.Vector3(9*.325f,1.2f,0));
        var climbed=DreamFloorTraversal.Connected(stairs,(0,0));
        check(climbed.Contains((6,0)) && !climbed.Contains((7,0)) && !climbed.Contains((9,0)),"Local steps reach a 1.2 m platform while blocking a high ledge and a disconnected island");
#endif
        check(catalog.Where(d=>d.ports.Length==1).All(d=>d.branchOnly && !d.startAllowed && !d.exitAllowed),"One-port rooms have explicit terminal branch roles");
        check(catalog.Where(d=>d.startAllowed).Select(d=>d.id).Order().SequenceEqual(new[]{"forestcrypt_Corridor1","sunkencrypt_new_Corridor1"}),"Entrance selection uses explicit compatible starts");
        var water=catalog.Single(d=>d.id=="sunkencrypt_new_Room4");
        check(water.ports.Count(p=>p.connectable)==2 && water.ports.Single(p=>!p.connectable).type=="water","Room4 preserves its native water port as a sealed-only connection");
        check(DreamRoomCatalog.LegacyProjection(1) && !DreamRoomCatalog.LegacyProjection(2),"Historical catalog always selects the original projection");
        check(catalog.Single(d=>d.id=="sunkencrypt_new_Room1").exitOffset==3.5f && DreamCatalogData.Legacy.Room("sunkencrypt_new_Room1").exitOffset==1.2f,
            "New Room1 markers avoid podium while historical anchors retain their offset");
        foreach(var path in new[]{"room/torch","room/waterflow (1)","room/podium"})
        {
            check(!DreamRoomProjection.DecorativeChoice(path,0) && DreamRoomProjection.DecorativeChoice(path,100),"Decorative probability boundaries: "+path);
            check(DreamRoomProjection.DecorativeChoice(path,50)==DreamRoomProjection.DecorativeChoice(path,50),"Decorative selection is stable: "+path);
        }
        var choices=Enumerable.Range(0,1000).Count(i=>DreamRoomProjection.DecorativeChoice("room/torch ("+i+")",50));
        check(choices>400 && choices<600,"Stable optional visuals retain a bounded representative distribution");
        var themes=new Dictionary<Room.Theme,int>();var templates=new Dictionary<string,int>();int seeds=0,maxRetry=0;long ticks=0;var usedCaps=new HashSet<string>();
        while(seeds<1000)
        {
            var timer=Stopwatch.StartNew();var layout=DreamFloorPlanner.Generate(seeds++,1);ticks+=timer.ElapsedTicks;
            var theme=DreamFloorPlanner.Definition(layout.rooms[0].room).theme;
            themes[theme]=themes.GetValueOrDefault(theme)+1;maxRetry=Math.Max(maxRetry,layout.attempt);
            DreamFloorPlanner.Validate(layout);
            check(layout.catalog==3 && layout.generator==DreamFloorPlanner.AuthoredGeneratorVersion && DreamCodec.Encode(layout)==DreamCodec.Encode(DreamFloorPlanner.Generate(layout.seed,1)),"Expansion deterministic saved layout seed="+layout.seed);
            check(layout.rooms.Take(layout.exit).All(p=>DreamFloorPlanner.Definition(p.room).ports.Count(q=>q.connectable)>=2)
                && layout.rooms.Skip(1).All(p=>DreamFloorPlanner.Definition(p.room).ports[p.port].connectable),"Expansion never consumes a sealed-only or dead-end intermediate port seed="+layout.seed);
            foreach(var room in layout.rooms)
            {
                templates[room.room]=templates.GetValueOrDefault(room.room)+1;
                var d=DreamFloorPlanner.Definition(room.room);
                check(!d.branchOnly || !layout.rooms.Any(p=>p.parent==layout.rooms.IndexOf(room)),"Terminal room cannot acquire children seed="+layout.seed);
                foreach(int port in Enumerable.Range(0,d.ports.Length).Where(p=>!d.ports[p].connectable))
                    check(layout.caps.Any(c=>c.room==layout.rooms.IndexOf(room) && c.port==port),"Sealed water port has its saved cap seed="+layout.seed);
            }
            foreach(var cap in layout.caps)usedCaps.Add(cap.template);
            check(layout.caps.All(c=>DreamEndCaps.Matches(DreamFloorPlanner.Definition(c.template),DreamFloorPlanner.Definition(layout.rooms[c.room].room),c.port)),"Every saved cap profile matches its doorway seed="+layout.seed);
            var restored=DreamCodec.Copy(layout);DreamFloorPlanner.Validate(restored);
            check(DreamCodec.Encode(restored)==DreamCodec.Encode(layout),"Expansion persistence retains placements, caps, bounds and anchors seed="+layout.seed);
        }
        check(catalog.Where(d=>!d.sunken).All(d=>templates.GetValueOrDefault(d.id)>0),"Every ForestCrypt room participates across 1000 new seeds");
        check(DreamEndCaps.Catalog.Where(d=>!d.sunken).All(d=>usedCaps.Contains(d.id)),"All ForestCrypt native closures participate across the measured seeds");
        foreach(var theme in themes.Keys)
        {
            var used=catalog.Where(d=>d.theme==theme).Select(d=>templates.GetValueOrDefault(d.id)).ToArray();
            check(used.Max()/(double)used.Sum()<.6,"No room exceeds 60 percent of its theme: "+theme);
        }
        System.Console.WriteLine("Expansion: seeds="+seeds+" themes="+string.Join(",",themes.Select(p=>p.Key+":"+p.Value))+" maxRetry="+maxRetry+" generator_ms="+ticks*1000d/Stopwatch.Frequency
            +" templates="+string.Join(",",templates.OrderBy(p=>p.Key).Select(p=>p.Key+":"+p.Value)));
        using(var stream=typeof(DreamCatalogData).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.Rooms"))
        using(var reader=new StreamReader(stream))
        {
            var data=System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd());
            void Reject(Action<System.Text.Json.Nodes.JsonNode> mutate,string label)
            {
                var bad=data.DeepClone();mutate(bad);
                try {DreamCatalogData.Load(bad.ToJsonString());}
                catch(InvalidDataException) {check(true,label);return;}
                throw new Exception("Invalid catalog accepted: "+label);
            }
            Reject(n=>{foreach(var room in n["rooms"].AsArray())room["startAllowed"]=false;},"Catalog rejects a theme without a start role");
            Reject(n=>{foreach(var port in n["rooms"][0]["ports"].AsArray())port["connectable"]=false;},"Catalog rejects a start without continuing ports");
            Reject(n=>n["rooms"].AsArray().First(r=>r["branchOnly"].GetValue<bool>())["branchOnly"]=false,"Catalog rejects an unclassified one-port room");
            Reject(n=>n["rooms"][0]["generationAllowed"]=false,"Catalog rejects a disabled start room");
            Reject(n=>n["rooms"][0]["exitOffset"]=100,"Catalog rejects unbounded exit anchors");
        }
        var sample=DreamFloorPlanner.Generate(0,1);
        foreach(var pair in new[]{(5,3),(6,1),(8,2),(9,3)})
        {
            var bad=DreamCodec.Copy(sample);bad.generator=pair.Item1;bad.catalog=pair.Item2;
            try {DreamFloorPlanner.Validate(bad);throw new Exception("Invalid version pair accepted");}
            catch(InvalidDataException) {check(true,"Unsupported generator/catalog combination rejected: "+pair);}
        }
        void RejectLayout(Action<DreamFloorLayout> mutate,string label)
        {
            var bad=DreamCodec.Copy(sample);mutate(bad);
            try {DreamFloorPlanner.Validate(bad);throw new Exception("Invalid closure accepted: "+label);}
            catch(InvalidDataException) {check(true,label);}
        }
        RejectLayout(l=>l.caps[0].template=null,"New caps require a persisted template ID");
        RejectLayout(l=>l.caps[0].template="forestcrypt_room1","An ordinary room cannot be selected as a closure");
        RejectLayout(l=>l.catalog=2,"New closure data cannot use the historical catalog contract");
        var original=catalog.ToArray();
        try
        {
            Array.Reverse(catalog);
            for(int i=0;i<20;i++)check(DreamFloorPlanner.CanStart(DreamFloorPlanner.Definition(DreamFloorPlanner.Generate(i,1).rooms[0].room),DreamFloorPlanner.AuthoredGeneratorVersion),"Reordered catalog retains the versioned start role");
        }
        finally {Array.Copy(original,catalog,catalog.Length);}
        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamGeometry).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition t)=>new[]{t}.Concat(t.NestedTypes.SelectMany(Nested));
        var projection=mod.MainModule.Types.Single(t=>t.Name=="DreamGeometry");
        var additions=Nested(projection).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Select(i=>i.Operand).OfType<GenericInstanceMethod>().Where(m=>m.Name=="AddComponent").SelectMany(m=>m.GenericArguments).Select(a=>a.Name).ToArray();
        var safe=new[]{"MeshFilter","MeshRenderer","BoxCollider","MeshCollider","SphereCollider","CapsuleCollider","Light","LODGroup"};
        check(additions.All(safe.Contains),"Geometry projection only creates explicit native visual/static components");
    }
}

