using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    [DataContract]
    internal sealed class DreamVolume
    {
        [DataMember] public DreamPoint min, max;
        internal bool Contains(DreamPoint p, float margin = 0) => p.x >= min.x - margin && p.x <= max.x + margin
            && p.y >= min.y - margin && p.y <= max.y + margin && p.z >= min.z - margin && p.z <= max.z + margin;
        internal bool Intersects(DreamVolume b, float inset = 0.05f) => min.x < b.max.x - inset && max.x > b.min.x + inset
            && min.y < b.max.y - inset && max.y > b.min.y + inset && min.z < b.max.z - inset && max.z > b.min.z + inset;
    }
    internal sealed class DreamPort
    {
        internal readonly DreamPoint point;
        internal readonly int outward;
        internal readonly string type;
        internal readonly float width, height;
        internal DreamPort(float x, float y, float z, int direction, string type = "", float width = 2, float height = 3)
        { point = P(x, y, z); outward = direction; this.type = type; this.width=width; this.height=height; }
        internal static DreamPoint P(float x, float y, float z) => new DreamPoint { x = x, y = y, z = z };
    }
    internal enum DreamRoomKind { Corridor, Room }
    internal sealed class DreamRoomDefinition
    {
        internal readonly string id;
        internal readonly Room.Theme theme;
        internal bool sunken => theme==Room.Theme.SunkenCrypt;
        internal readonly DreamPoint size;
        internal readonly DreamPort[] ports;
        internal readonly float weight;
        internal DreamRoomKind kind;
        internal bool allowQuarterTurns = true;
        internal bool exitAllowed = true;
        internal DreamRoomDefinition(string id, Room.Theme theme, float x, float y, float z, float weight, params DreamPort[] ports)
        { this.id = id; this.theme = theme; size = DreamPort.P(x, y, z); this.ports = ports; this.weight = weight;
          kind = ports.Length>3?DreamRoomKind.Room:DreamRoomKind.Corridor; }
    }
    [DataContract]
    internal sealed class DreamPlacement
    {
        [DataMember] public string room;
        [DataMember] public DreamPoint position;
        [DataMember] public int turn, parent = -1, parentPort = -1, port = -1;
    }
    [DataContract]
    internal sealed class DreamCap
    { [DataMember] public int room, port; }
    [DataContract]
    internal sealed class DreamFloorLayout
    {
        [DataMember] public int version = 1, generator = DreamFloorPlanner.GeneratorVersion, catalog = DreamFloorPlanner.CatalogVersion, seed, floor, exit, rejected, attempt;
        [DataMember] public List<DreamPlacement> rooms = new List<DreamPlacement>();
        [DataMember] public List<DreamCap> caps = new List<DreamCap>();
        [DataMember] public DreamVolume bounds;
        [DataMember] public DreamPoint spawn, next, wake;
    }
    // Pure cardinal geometry. The same saved placements are used on every peer.
    internal static class DreamFloorPlanner
    {
        internal const int GeneratorVersion = 3, CatalogVersion = 1;
        private const float SavedAdapterLength = 6;
        internal const float RegionHalfSize = 128;
        internal static readonly DreamRoomDefinition[] Catalog =
        {
            new DreamRoomDefinition("forestcrypt_Corridor1", Room.Theme.ForestCrypt, 4,5,8,1,
                new DreamPort(0,-1,4,0), new DreamPort(0,-1,-4,2), new DreamPort(-2,-1,0,3)),
            new DreamRoomDefinition("forestcrypt_Corridor3", Room.Theme.ForestCrypt, 8,5,10,1,
                new DreamPort(0,-1,5,0), new DreamPort(2,-1,-5,2), new DreamPort(-4,-1,-1,3)),
            new DreamRoomDefinition("sunkencrypt_new_Corridor1", Room.Theme.SunkenCrypt, 12,10,10,5,
                new DreamPort(-6,-2.5f,0,3), new DreamPort(6,-2.5f,0,1)),
            new DreamRoomDefinition("forestcrypt_room1", Room.Theme.ForestCrypt, 8,6,8,1,
                new DreamPort(4,-1.5f,2,1), new DreamPort(-4,-1.5f,0,3), new DreamPort(0,-1.5f,4,0)) {kind=DreamRoomKind.Room},
            new DreamRoomDefinition("sunkencrypt_new_Room1", Room.Theme.SunkenCrypt, 12,10,12,1,
                new DreamPort(-6,-2.5f,0,3), new DreamPort(6,-2.5f,0,1), new DreamPort(0,-2.5f,6,0), new DreamPort(0,-2.5f,-6,2)),
            new DreamRoomDefinition("sunkencrypt_new_Corridor2", Room.Theme.SunkenCrypt, 12,10,8,0.5f,
                new DreamPort(-6,-2.5f,0,3), new DreamPort(6,-2.5f,0,1))
        };
        internal static DreamRoomDefinition Definition(string id) => Catalog.SingleOrDefault(r => r.id == id)
            ?? throw new InvalidDataException("Unavailable dream room: " + id);
        internal static DreamPoint P(float x, float y, float z) => DreamPort.P(x,y,z);
        internal static DreamPoint Add(DreamPoint a, DreamPoint b) => P(a.x+b.x,a.y+b.y,a.z+b.z);
        internal static DreamPoint Sub(DreamPoint a, DreamPoint b) => P(a.x-b.x,a.y-b.y,a.z-b.z);
        internal static DreamPoint Rotate(DreamPoint p, int turn)
        {
            switch ((turn % 4 + 4) % 4) { case 0: return p; case 1: return P(p.z,p.y,-p.x);
                case 2: return P(-p.x,p.y,-p.z); default: return P(-p.z,p.y,p.x); }
        }
        internal static DreamPoint Direction(int turn) => Rotate(P(0,0,1),turn);
        internal static DreamPoint Port(DreamPlacement p, int port) => Add(p.position,Rotate(Definition(p.room).ports[port].point,p.turn));
        internal static DreamVolume Box(DreamPlacement p)
        {
            var s = Definition(p.room).size;
            if (p.turn % 2 != 0) s = P(s.z,s.y,s.x);
            return new DreamVolume { min=P(p.position.x-s.x/2,p.position.y-s.y/2,p.position.z-s.z/2),
                max=P(p.position.x+s.x/2,p.position.y+s.y/2,p.position.z+s.z/2) };
        }
        internal static IEnumerable<DreamVolume> Volumes(DreamFloorLayout layout) => layout.rooms.Select(Box)
            .Concat(layout.generator<3 ? Enumerable.Range(1,layout.rooms.Count-1).Select(i=>Link(layout,i)) : Enumerable.Empty<DreamVolume>());
        private static DreamVolume Link(DreamFloorLayout layout, int child)
        {
            var p=layout.rooms[child]; var a=Port(layout.rooms[p.parent],p.parentPort); var b=Port(p,p.port);
            bool alongX = Math.Abs(a.x-b.x)>1;
            return new DreamVolume { min=P(Math.Min(a.x,b.x)-(alongX?0:1.5f),a.y-.25f,Math.Min(a.z,b.z)-(alongX?1.5f:0)),
                max=P(Math.Max(a.x,b.x)+(alongX?0:1.5f),a.y+3.75f,Math.Max(a.z,b.z)+(alongX?1.5f:0)) };
        }
        private sealed class Rng
        {
            private uint state;
            internal Rng(int seed) { state=unchecked((uint)seed)|1u; }
            internal int Next(int n) { state^=state<<13; state^=state>>17; state^=state<<5; return (int)(state%(uint)n); }
        }
        internal static DreamFloorLayout Generate(int seed, int floor)
        {
            int baseSeed=unchecked(seed ^ floor*73856093 ^ GeneratorVersion*19349663 ^ CatalogVersion*1640531513);
            var themes=Catalog.Select(d=>d.theme).Distinct().ToArray();
            var theme=themes[new Rng(baseSeed).Next(themes.Length)];
            var options=Catalog.Where(d=>d.theme==theme).ToArray();
            var entrance=options[0];
            for(int attempt=0;attempt<24;attempt++)
            {
                var rng=new Rng(unchecked(baseSeed ^ attempt*83492791));
                var result=new DreamFloorLayout {seed=seed,floor=floor,attempt=attempt};
                result.rooms.Add(new DreamPlacement {room=entrance.id,position=P(0,-entrance.ports[0].point.y,0)});
                int target=6+rng.Next(5);
                var open=new List<(int room,int port)>();
                for(int p=0;p<entrance.ports.Length;p++) open.Add((0,p));
                for(int tries=0;result.rooms.Count<target && tries<500 && open.Count>0;tries++)
                {
                    int selected=rng.Next(open.Count); var source=open[selected]; var parent=result.rooms[source.room];
                    double ticket=rng.Next(1000000)/1000000.0*options.Sum(d=>d.weight);
                    var def=options[0];
                    foreach(var option in options) { ticket-=option.weight; if(ticket<0) {def=option;break;} }
                    int port=rng.Next(def.ports.Length);
                    var parentDef=Definition(parent.room); var from=parentDef.ports[source.port]; var to=def.ports[port];
                    if(from.type!=to.type || Math.Min(from.width,to.width)<1.2f || Math.Min(from.height,to.height)<2) {result.rejected++;continue;}
                    int direction=(parent.turn+from.outward)%4;
                    int turn=(direction+2-to.outward+4)%4;
                    if(!def.allowQuarterTurns && turn!=0) {result.rejected++;continue;}
                    var point=Port(parent,source.port);
                    var placement=new DreamPlacement {room=def.id,turn=turn,position=Sub(point,Rotate(to.point,turn)),
                        parent=source.room,parentPort=source.port,port=port};
                    var box=Box(placement);
                    if(!InRegion(box) || result.rooms.Any(r=>Box(r).Intersects(box))) {result.rejected++;continue;}
                    result.rooms.Add(placement); int index=result.rooms.Count-1;
                    open.RemoveAt(selected);
                    for(int i=0;i<def.ports.Length;i++) if(i!=port) open.Add((index,i));
                }
                if(result.rooms.Count<target) continue;
                int depth=0;
                for(int i=1;i<result.rooms.Count;i++)
                { int d=Depth(result,i); if(d>depth && Definition(result.rooms[i].room).exitAllowed) {depth=d;result.exit=i;} }
                if(depth<3) continue;
                result.caps=open.Select(c=>new DreamCap {room=c.room,port=c.port}).ToList();
                result.spawn=P(0,0.2f,0);
                var last=result.rooms[result.exit]; var localFloor=Definition(last.room).ports[0].point.y;
                result.next=Add(last.position,Rotate(P(0,localFloor+0.1f,1.2f),last.turn));
                result.wake=Add(last.position,Rotate(P(0,localFloor+0.1f,-1.2f),last.turn));
                result.bounds=Bounds(result);
                if(!InRegion(result.bounds))continue;
                Validate(result); return result;
            }
            throw new InvalidOperationException("Dream floor generation exhausted 24 bounded attempts.");
        }
        internal static int Depth(DreamFloorLayout layout,int room)
        { int depth=0; while(room>0) { room=layout.rooms[room].parent; if(++depth>10) throw new InvalidDataException("Cyclic floor graph."); } return depth; }
        private static bool InRegion(DreamVolume box) => box.min.x>=-RegionHalfSize && box.max.x<=RegionHalfSize
            && box.min.z>=-RegionHalfSize && box.max.z<=RegionHalfSize && box.min.y>=-12 && box.max.y<=20;
        private static DreamVolume Bounds(DreamFloorLayout layout)
        {
            var boxes=Volumes(layout).ToArray();
            return new DreamVolume {min=P(boxes.Min(b=>b.min.x)-1,boxes.Min(b=>b.min.y)-1,boxes.Min(b=>b.min.z)-1),
                max=P(boxes.Max(b=>b.max.x)+1,boxes.Max(b=>b.max.y)+1,boxes.Max(b=>b.max.z)+1)};
        }
        internal static void Validate(DreamFloorLayout layout)
        {
            if(layout==null || layout.version!=1 || (layout.generator<1 || layout.generator>GeneratorVersion) || layout.catalog!=CatalogVersion || layout.floor<1
                || layout.rooms==null || layout.rooms.Count<6 || layout.rooms.Count>10 || layout.exit<1 || layout.exit>=layout.rooms.Count
                || layout.caps==null || layout.bounds==null || !layout.bounds.min.Finite || !layout.bounds.max.Finite
                || !layout.spawn.Finite || !layout.next.Finite || !layout.wake.Finite) throw new InvalidDataException("Unsupported dream layout.");
            var used=new HashSet<string>(); var links=new List<DreamVolume>();
            for(int i=0;i<layout.rooms.Count;i++)
            {
                var p=layout.rooms[i]; if(p==null || !p.position.Finite || p.turn<0 || p.turn>3 || !InRegion(Box(p))) throw new InvalidDataException("Invalid room placement.");
                if(i==0) {if(p.parent!=-1) throw new InvalidDataException("Invalid entrance.");}
                else
                {
                    if(p.parent<0 || p.parent>=i || p.port<0 || p.port>=Definition(p.room).ports.Length
                        || p.parentPort<0 || p.parentPort>=Definition(layout.rooms[p.parent].room).ports.Length
                        || !used.Add(p.parent+":"+p.parentPort) || !used.Add(i+":"+p.port)) throw new InvalidDataException("Invalid room graph.");
                    var parent=layout.rooms[p.parent]; var a=Definition(parent.room).ports[p.parentPort]; var b=Definition(p.room).ports[p.port];
                    var delta=Sub(Port(p,p.port),Port(parent,p.parentPort)); var dir=Direction(parent.turn+a.outward); var gap=layout.generator<3?SavedAdapterLength:0;
                    if(a.type!=b.type || (p.turn+b.outward+2)%4!=(parent.turn+a.outward)%4
                        || Math.Abs(delta.x-dir.x*gap)>.02 || Math.Abs(delta.y)>.02 || Math.Abs(delta.z-dir.z*gap)>.02)
                        throw new InvalidDataException("Incompatible room connection.");
                    if(layout.generator<3)
                    {
                        var link=Link(layout,i);
                        for(int j=0;j<layout.rooms.Count;j++) if(j!=i && j!=p.parent && Box(layout.rooms[j]).Intersects(link))
                            throw new InvalidDataException("Adapter intersects a room.");
                        if(links.Any(l=>l.Intersects(link))) throw new InvalidDataException("Intersecting adapters.");
                        links.Add(link);
                    }
                }
                for(int j=0;j<i;j++) if(Box(p).Intersects(Box(layout.rooms[j]))) throw new InvalidDataException("Intersecting rooms.");
            }
            foreach(var cap in layout.caps)
                if(cap==null || cap.room<0 || cap.room>=layout.rooms.Count || cap.port<0 || cap.port>=Definition(layout.rooms[cap.room].room).ports.Length
                    || !used.Add(cap.room+":"+cap.port)) throw new InvalidDataException("Invalid or duplicate cap.");
            if(used.Count!=layout.rooms.Sum(p=>Definition(p.room).ports.Length) || Depth(layout,layout.exit)<3
                || !Definition(layout.rooms[layout.exit].room).exitAllowed
                || Depth(layout,layout.exit)!=Enumerable.Range(0,layout.rooms.Count).Where(i=>Definition(layout.rooms[i].room).exitAllowed).Max(i=>Depth(layout,i))
                || (layout.generator==1 ? layout.rooms.Select(p=>Definition(p.room).theme).Distinct().Count()<2 : layout.rooms.Any(p=>Definition(p.room).theme!=Definition(layout.rooms[0].room).theme)))
                throw new InvalidDataException("Incomplete, invalid-theme or unreachable floor.");
            var bounds=Bounds(layout);
            if(!layout.bounds.Contains(bounds.min) || !layout.bounds.Contains(bounds.max) || !InRegion(layout.bounds)
                || !layout.bounds.Contains(layout.spawn) || !layout.bounds.Contains(layout.next) || !layout.bounds.Contains(layout.wake))
                throw new InvalidDataException("Invalid floor bounds or anchors.");
            var exitRoom=layout.rooms[layout.exit];
            var floorY=Definition(exitRoom.room).ports[0].point.y;
            var expectedNext=Add(exitRoom.position,Rotate(P(0,floorY+.1f,1.2f),exitRoom.turn));
            var expectedWake=Add(exitRoom.position,Rotate(P(0,floorY+.1f,-1.2f),exitRoom.turn));
            bool Equal(DreamPoint a,DreamPoint b) => Math.Abs(a.x-b.x)<.01 && Math.Abs(a.y-b.y)<.01 && Math.Abs(a.z-b.z)<.01;
            if(!Equal(layout.spawn,P(0,.2f,0)) || !Equal(layout.next,expectedNext) || !Equal(layout.wake,expectedWake)
                || !Equal(layout.bounds.min,bounds.min) || !Equal(layout.bounds.max,bounds.max))
                throw new InvalidDataException("Changed saved floor anchors or bounds.");
        }
    }
}
