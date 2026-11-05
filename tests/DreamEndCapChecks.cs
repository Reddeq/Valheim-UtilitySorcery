using System;
using System.Linq;
using System.IO;
using System.Runtime.Serialization.Json;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamEndCapChecks
{
    internal static void Run(Action<bool,string> check)
    {
        check(DreamEndCaps.Catalog.Length==8 && DreamEndCaps.Catalog.All(c=>c.ports.Length==1 && c.kind==DreamRoomKind.EndCap)
            && DreamEndCaps.Catalog.Count(c=>c.size.x>0 && c.size.z>0)==5,"Eight native closures include all five volumetric endcaps");
        foreach(var definition in DreamFloorPlanner.Catalog)
        for(int turn=0;turn<4;turn++)
        for(int port=0;port<definition.ports.Length;port++)
        foreach(var cap in DreamEndCaps.Catalog.Where(d=>DreamEndCaps.Matches(d,definition,port)))
        {
            var room=new DreamPlacement {room=definition.id,turn=turn,position=DreamFloorPlanner.P(15,7,-31)};
            var placed=DreamEndCaps.Placement(room,port,DreamFloorPlanner.CatalogVersion,cap.id);
            var doorway=DreamFloorPlanner.Port(room,port);
            var delta=DreamFloorPlanner.Sub(DreamFloorPlanner.Add(placed.position,DreamFloorPlanner.Rotate(cap.ports[0].point,placed.turn)),doorway);
            var label=definition.id+" turn="+turn+" port="+port+" cap="+cap.id;
            check(cap.theme==definition.theme && cap.ports[0].type==definition.ports[port].type,"Matching native cap set: "+label);
            check(Math.Abs(delta.x)<.001 && Math.Abs(delta.y)<.001 && Math.Abs(delta.z)<.001,
                "Native endcap aligns exactly with the saved doorway and floor: "+label);
            int outward=(turn+definition.ports[port].outward)%4;
            check((placed.turn+cap.ports[0].outward+2)%4==outward,"Endcap faces inward at the unused port: "+label);
#if DREAM_DIAGNOSTICS
            var samples=DreamEndCaps.Samples(room,port).Select(p=>DreamFloorPlanner.Rotate(DreamFloorPlanner.Sub(p,doorway),-outward)).ToArray();
            check(samples.Length==9 && samples.All(p=>Math.Abs(p.z)<.001 && Math.Abs(p.x)<definition.ports[port].width/2
                && p.y>0 && p.y<definition.ports[port].height),"Closure probes cover the doorway in its local plane: "+label);
#endif
        }
        using var fixture=typeof(DreamEndCapChecks).Assembly.GetManifestResourceStream("DreamFloor-v1.json");
        var saved=(DreamFloorLayout)new DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(fixture);
        var before=DreamCodec.Encode(saved);
        foreach(var cap in saved.caps)DreamEndCaps.Placement(saved.rooms[cap.room],cap.port,saved.catalog);
        check(DreamCodec.Encode(saved)==before,"Native cap replacement preserves saved rooms, caps, anchors and layout versions");
#if DREAM_DIAGNOSTICS
        var bodyProbes=DreamEndCaps.CapsuleSamples(new DreamPort(0,0,0,0),.49f,1.85f).ToArray();
        check(bodyProbes.Length==9 && bodyProbes.All(p=>Math.Abs(p.x)+.49f<=1.0001f && p.y>0 && p.y+1.85f<3),
            "Player closure casts cover fitting lateral and vertical capsule positions");
        check(!DreamEndCaps.CapsuleSamples(new DreamPort(0,0,0,0,width:.5f),.49f,1.85f).Any(),
            "An oversized capsule is not treated as proof of portal closure");
#endif
        var fitting=new DreamFloorLayout();
        fitting.rooms.Add(new DreamPlacement {room="forestcrypt_room1",position=DreamFloorPlanner.P(0,1.5f,0)});
        fitting.rooms.Add(new DreamPlacement {room="forestcrypt_Corridor1",position=DreamFloorPlanner.P(7,1,2)});
        fitting.caps.Add(new DreamCap {room=0,port=0});
        check(DreamEndCaps.Choose(fitting,new DreamRandom(7)) && fitting.caps[0].template=="forestcrypt_EndCap",
            "An occupied cap volume chooses the native thin fallback without moving the doorway");
        var random=new Random(7);
        foreach(var seed in new[]{-230535258,-1015125341,random.Next()})
        {
            var layout=DreamFloorPlanner.Generate(seed,2);
            check(layout.caps.Count>0 && layout.caps.All(c=>DreamEndCaps.Catalog.Any(d=>d.id==DreamEndCaps.Placement(layout.rooms[c.room],c.port,layout.catalog,c.template).room)),
                "Every unused passage has a native closure model for seed "+seed);
        }
    }
}
