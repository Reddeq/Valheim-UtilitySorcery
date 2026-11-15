using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamFloorKind { Dungeon, Arena }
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
        internal bool connectable=true;
        internal DreamPort(float x, float y, float z, int direction, string type = "", float width = 2, float height = 3)
        { point = P(x, y, z); outward = direction; this.type = type; this.width=width; this.height=height; }
        internal static DreamPoint P(float x, float y, float z) => new DreamPoint { x = x, y = y, z = z };
    }
    internal enum DreamRoomKind { Corridor, Room, EndCap }
    internal sealed class DreamRoomDefinition
    {
        internal readonly string id,prefab;
        internal readonly Room.Theme theme;
        internal bool sunken => theme==Room.Theme.SunkenCrypt;
        internal readonly DreamPoint size;
        internal readonly DreamPort[] ports;
        internal readonly float weight;
        internal DreamRoomKind kind;
        internal readonly int[] rotations;
        internal bool startAllowed, branchOnly;
        internal bool generationAllowed=true;
        internal int minimumDepth;
        internal float exitOffset=1.2f;
        internal bool Allows(int turn)=>Array.IndexOf(rotations,turn)>=0;
        internal bool exitAllowed = true;
        internal DreamRoomDefinition(string id,string prefab,Room.Theme theme,DreamPoint size,float weight,DreamPort[] ports,
            DreamRoomKind kind,bool exitAllowed,int[] rotations)
        {this.id=id;this.prefab=prefab;this.theme=theme;this.size=size;this.weight=weight;this.ports=ports;
            this.kind=kind;this.exitAllowed=exitAllowed;this.rotations=rotations;}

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
    {
        [DataMember] public int room, port;
        [DataMember(EmitDefaultValue=false)] public string template;
    }
    internal sealed class DreamDungeonLayout
    {
        internal int generator = DreamFloorPlanner.GeneratorVersion, catalog = DreamFloorPlanner.CatalogVersion, exit, rejected, attempt;
        internal List<DreamPlacement> rooms = new List<DreamPlacement>();
        internal List<DreamCap> caps = new List<DreamCap>();
    }
    [DataContract]
    internal sealed class DreamFloorLayout
    {
        // Schema 1 is the unchanged dungeon contract, including historical generators.
        // Schema 2 carries a typed arena payload; room fields must be empty.
        [DataMember(EmitDefaultValue = false)] public DreamFloorKind kind;
        [DataMember(EmitDefaultValue = false)] public DreamArenaLayout arena;
        internal DreamDungeonLayout dungeon = new DreamDungeonLayout();
        [DataMember] public int version = 1, seed, floor;
        // Keep the exact schema-1 member names while storing dungeon generation data
        // separately. Existing planner code and historical saves need no migration.
        private DreamDungeonLayout DungeonData => dungeon ?? (dungeon = new DreamDungeonLayout());
        [DataMember] public int generator { get => dungeon?.generator ?? 0; set => DungeonData.generator = value; }
        [DataMember] public int catalog { get => dungeon?.catalog ?? 0; set => DungeonData.catalog = value; }
        [DataMember] public int exit { get => dungeon?.exit ?? 0; set => DungeonData.exit = value; }
        [DataMember] public int rejected { get => dungeon?.rejected ?? 0; set => DungeonData.rejected = value; }
        [DataMember] public int attempt { get => dungeon?.attempt ?? 0; set => DungeonData.attempt = value; }
        [DataMember] public List<DreamPlacement> rooms { get => dungeon?.rooms; set => DungeonData.rooms = value; }
        [DataMember] public List<DreamCap> caps { get => dungeon?.caps; set => DungeonData.caps = value; }
        [DataMember] public DreamVolume bounds;
        [DataMember] public DreamPoint spawn, next, wake;
        [DataMember(EmitDefaultValue = false)] public int spawnPointVersion;
        [DataMember(EmitDefaultValue = false)] public string spawnPointHash, nextMarker, wakeMarker;
        [DataMember(EmitDefaultValue = false)] public int nextRoom, wakeRoom;
        [DataMember(EmitDefaultValue = false)] public float nextYaw, wakeYaw;
        [DataMember(EmitDefaultValue = false)] public int spawnRoom;
        [DataMember(EmitDefaultValue = false)] public string spawnMarker;
        [DataMember(EmitDefaultValue = false)] public float spawnYaw;
        [DataMember(EmitDefaultValue = false)] public int exitPropVersion;
        [DataMember(EmitDefaultValue = false)] public DreamExitProp nextProp, wakeProp;
        // Generator 15 stores the single encounter decision before room allocation.
        [DataMember(EmitDefaultValue = false)] public int encounterPlan;
        [OnDeserialized]
        private void ReadGenerationData(StreamingContext context)
        {
            if (kind != DreamFloorKind.Arena) return;
            if (generator != 0 || catalog != 0 || exit != 0 || rejected != 0 || attempt != 0 || rooms != null || caps != null)
                throw new InvalidDataException("Arena cannot contain dungeon generation data.");
            dungeon = null;
        }
    }
    // Pure cardinal geometry. The same saved placements are used on every peer.
    internal static class DreamFloorPlanner
    {
        internal const int GeneratorVersion = 8, CatalogVersion = 3;
        internal const int AuthoredGeneratorVersion = 17;
        internal const int MinimumRooms = 18, MaximumRooms = 30;
        internal const int MaximumExpandedRooms = 256;
        // A selection policy for new floors only; historical room data stays intact.
        private static readonly Room.Theme[] NewFloorThemes = { Room.Theme.ForestCrypt };
        private const float SavedAdapterLength = 6;
        internal const float RegionHalfSize = 128;
        internal static DreamRoomDefinition[] Catalog => DreamCatalogData.Current.GenerationRooms;
        internal static DreamRoomDefinition Definition(string id) => DreamCatalogData.Current.Definition(id);
        internal static bool CanStart(DreamRoomDefinition room, int generator) => generator >= 12
            ? room.kind == DreamRoomKind.Room && room.generationAllowed && !room.branchOnly
                && room.minimumDepth == 0 && room.ports.Count(p => p.connectable) >= 2
            : room.startAllowed;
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
        internal static IEnumerable<DreamVolume> WalkVolumes(DreamFloorLayout layout) => layout.rooms.Select(Box)
            .Concat(layout.generator<3 ? Enumerable.Range(1,layout.rooms.Count-1).Select(i=>Link(layout,i)) : Enumerable.Empty<DreamVolume>());
        internal static IEnumerable<DreamVolume> Volumes(DreamFloorLayout layout) => WalkVolumes(layout)
            .Concat(layout.generator>=13 ? layout.caps.Select((c,i)=>DreamPopulationPlanner.Bounds(layout,layout.rooms.Count+i))
                : layout.generator>=8 ? layout.caps.Select(c=>Box(DreamEndCaps.Placement(layout.rooms[c.room],c.port,layout.catalog,c.template))) : Enumerable.Empty<DreamVolume>());
        private static DreamVolume Link(DreamFloorLayout layout, int child)
        {
            var p=layout.rooms[child]; var a=Port(layout.rooms[p.parent],p.parentPort); var b=Port(p,p.port);
            bool alongX = Math.Abs(a.x-b.x)>1;
            return new DreamVolume { min=P(Math.Min(a.x,b.x)-(alongX?0:1.5f),a.y-.25f,Math.Min(a.z,b.z)-(alongX?1.5f:0)),
                max=P(Math.Max(a.x,b.x)+(alongX?0:1.5f),a.y+3.75f,Math.Max(a.z,b.z)+(alongX?1.5f:0)) };
        }
        internal static DreamFloorLayout Generate(int seed,int floor, int encounterPlan = 0) => DreamSpawnPointCatalog.Current.Enabled
            ? GenerateAuthored(seed, floor, DreamSpawnPointCatalog.Current, encounterPlan) : GenerateCore(seed,floor,0);
        internal static DreamFloorLayout GenerateAuthored(int seed, int floor, DreamSpawnPointCatalog markers, int encounterPlan = 0)
        {
            markers.Validate();
            var available=markers.rooms.Where(r=>NewFloorThemes.Contains(Definition(r.id).theme)).ToArray();
            if(!available.Any(r=>Definition(r.id).kind==DreamRoomKind.Room && Definition(r.id).generationAllowed
                    && r.markers.Any(m=>m.Allows(DreamMarkerType.Enemy)))
                || !available.Any(r=>r.markers.Any(m=>m.Allows(DreamMarkerType.Exit)))
                || floor==1 && !available.Any(r=>r.markers.Any(m=>m.Allows(DreamMarkerType.Loot))))
                throw new InvalidOperationException("Dream marker catalog lacks required player, exit or first-floor loot points.");
            if (encounterPlan == 0) encounterPlan = DreamEncounter.Decision(seed, floor, markers);
            return GenerateCore(seed, floor, 0, markers, encounterPlan);
        }
#if DREAM_DIAGNOSTICS
        // Administrator measurements remain separate from each generator's persistence limits.
        internal static DreamFloorLayout MeasurementLayout(int seed,int count)
        {
            if(count!=20 && count!=40)throw new ArgumentOutOfRangeException(nameof(count));
            return GenerateCore(seed,1,count);
        }
#endif
        private static double Weight(DreamFloorLayout layout,DreamPlacement parent,DreamRoomDefinition candidate)
        {
            double weight=candidate.weight;
            if(parent.room==candidate.id)
            {
                weight*=.35;
                if(parent.parent>=0 && layout.rooms[parent.parent].room==candidate.id)weight*=.35;
            }
            return weight;
        }
        private static DreamFloorLayout GenerateCore(int seed,int floor,int measurementCount,DreamSpawnPointCatalog markers=null, int encounterPlan=0)
        {
            int generator = markers == null ? GeneratorVersion : AuthoredGeneratorVersion;
            ulong baseSeed=unchecked(((ulong)(uint)floor<<32)|(uint)seed);
            baseSeed^=unchecked((ulong)generator*0xD6E8FEB86659FD93UL^(ulong)CatalogVersion*0xA0761D6478BD642FUL);
            var themes=Catalog.Select(d=>d.theme).Distinct().Where(t=>markers==null || NewFloorThemes.Contains(t)).ToArray();
            var theme=themes[new DreamRandom(baseSeed).Next(themes.Length)];
            var options=Catalog.Where(d=>d.theme==theme).ToArray();
            int maximumStartMarkers=markers==null?0:options.Where(d=>d.kind==DreamRoomKind.Room)
                .Max(d=>markers.Markers(d.id).Count(m=>m.Allows(DreamMarkerType.Enemy)));
            var starts=options.Where(d=>CanStart(d,generator)).OrderBy(d=>d.id,StringComparer.Ordinal).ToArray();
            if(starts.Length==0)throw new InvalidOperationException("No eligible dream starting room for "+theme+".");
            var entrance=starts[new DreamRandom(baseSeed^0xE7037ED1A0B428DBUL).Next(starts.Length)];
            // Authored exit coverage adds another rejection condition. Keep retries
            // bounded, with a larger data-only budget for the new generation policy.
            int maximumAttempts = generator >= 10 ? 96 : 24;
            int shortPlans=0, rejectedCaps=0, rejectedBounds=0, rejectedMarkers=0, bestRooms=0, extraRooms=0;
            for(int attempt=0;attempt<maximumAttempts;attempt++)
            {
                var rng=new DreamRandom(unchecked(baseSeed+(ulong)attempt*0x9E3779B97F4A7C15UL));
                var result=new DreamFloorLayout {seed=seed,floor=floor,attempt=attempt,generator=generator,encounterPlan=encounterPlan};
                result.rooms.Add(new DreamPlacement {room=entrance.id,turn=entrance.rotations[0],position=P(0,-entrance.ports[0].point.y,0)});
                int target=measurementCount>0?measurementCount:generator>=12?MinimumRooms+rng.Next(MaximumRooms-MinimumRooms+1):6+rng.Next(5);
                if(generator>=13 && generator<16) target=Math.Min(MaximumExpandedRooms,target+extraRooms);
                int mainCount=measurementCount>0?Math.Min(12,target/2+1):Math.Min(target-1,generator>=12?13+rng.Next(7):5+rng.Next(3)),mainDepth=mainCount-1;
                var open=new List<(int room,int port)>();
                void Open(int room,DreamRoomDefinition definition,int port)
                {
                    if(definition.ports[port].connectable) open.Add((room,port));
                    else result.caps.Add(new DreamCap {room=room,port=port});
                }
                for(int p=0;p<entrance.ports.Length;p++)Open(0,entrance,p);
                int stalled=0;
                bool Backtrack()
                {
                    if(generator<12 || result.rooms.Count<=1)return false;
                    int last=result.rooms.Count-1;var removed=result.rooms[last];
                    // The last appended node has no children. Restore only the port
                    // it consumed; no geometry or saved state exists at this stage.
                    open.RemoveAll(p=>p.room==last);result.caps.RemoveAll(c=>c.room==last);
                    open.Add((removed.parent,removed.parentPort));result.rooms.RemoveAt(last);
                    stalled=0;return true;
                }
                for(int tries=0;result.rooms.Count<target && tries<(measurementCount>0?5000:generator>=13?1500+target*20:generator>=12?1500:500) && open.Count>0;tries++)
                {
                    if(generator>=12 && stalled>=32 && Backtrack())continue;
                    stalled++;
                    bool main=result.rooms.Count<mainCount;
                    var eligible=Enumerable.Range(0,open.Count).Where(i=>main ? open[i].room==result.rooms.Count-1
                        : Depth(result,open[i].room)<mainDepth-1).ToArray();
                    if(eligible.Length==0){if(Backtrack())continue;break;}
                    int selected=eligible[rng.Next(eligible.Length)];var source=open[selected];var parent=result.rooms[source.room];
                    var candidates=options.Where(d=>(result.rooms.Count!=1 || d.kind==DreamRoomKind.Room)
                        && Depth(result,source.room)+1>=d.minimumDepth
                        && (!main || !d.branchOnly && (result.rooms.Count==mainCount-1 ? d.exitAllowed : d.ports.Count(p=>p.connectable)>=2))).ToArray();
                    if (generator >= 10)
                    {
                        // Prefer a marker-bearing template as soon as its native role
                        // and depth permit it. Authored exits need not be in the legacy
                        // exitAllowed room (these templates deliberately disallow that role).
                        var existingExits = markers.Points(result,DreamMarkerType.Exit).Where(p=>generator<12 || p.room!=0).ToList();
                        bool hasPair = existingExits.Any(a=>existingExits.Any(b=>DreamSpawnPointCatalog.Separate(a.position,b.position)));
                        if (!hasPair)
                        {
                            var covered = candidates.Where(d => {
                                var points = markers.Markers(d.id).Where(m=>m.Allows(DreamMarkerType.Exit)).ToArray();
                                return existingExits.Count > 0 ? points.Length > 0
                                    : points.Any(a=>points.Any(b=>DreamSpawnPointCatalog.Separate(a.Point,b.Point)));
                            }).ToArray();
                            if (covered.Length > 0) candidates = covered;
                        }
                    }
                    if(candidates.Length==0)break;
                    if(generator>=13 && extraRooms>0 && markers.Points(result,DreamMarkerType.Enemy).Count<(long)floor+maximumStartMarkers)
                    {
                        // Once capacity forced expansion, spend added rooms on
                        // authored enemy slots instead of repeatedly adding empty halls.
                        var populated=candidates.Where(d=>markers.Markers(d.id).Any(m=>m.Allows(DreamMarkerType.Enemy))).ToArray();
                        if(populated.Length>0)candidates=populated;
                    }
                    double ticket=rng.Next(1000000)/1000000.0*candidates.Sum(d=>Weight(result,parent,d));
                    var def=candidates[0];
                    foreach(var option in candidates){ticket-=Weight(result,parent,option);if(ticket<0){def=option;break;}}
                    int port=rng.Next(def.ports.Length);
                    var parentDef=Definition(parent.room);var from=parentDef.ports[source.port];var to=def.ports[port];
                    if(!to.connectable || from.type!=to.type || Math.Abs(from.width-to.width)>.001f || Math.Abs(from.height-to.height)>.001f || Math.Min(from.width,to.width)<1.2f || Math.Min(from.height,to.height)<2){result.rejected++;continue;}
                    int direction=(parent.turn+from.outward)%4,turn=(direction+2-to.outward+4)%4;
                    if(!def.Allows(turn)){result.rejected++;continue;}
                    var placement=new DreamPlacement {room=def.id,turn=turn,position=Sub(Port(parent,source.port),Rotate(to.point,turn)),
                        parent=source.room,parentPort=source.port,port=port};
                    var box=Box(placement);
                    if(!InRegion(box) || result.rooms.Any(r=>Box(r).Intersects(box))){result.rejected++;continue;}
                    result.rooms.Add(placement);int index=result.rooms.Count-1;open.RemoveAt(selected);stalled=0;
                    for(int i=0;i<def.ports.Length;i++)if(i!=port)Open(index,def,i);
                }
                bestRooms=Math.Max(bestRooms,result.rooms.Count);
                if(result.rooms.Count<target){shortPlans++;continue;}
                result.exit=mainCount-1;result.caps.AddRange(open.Select(c=>new DreamCap {room=c.room,port=c.port}));
                result.spawn=P(0,.2f,0);
                var last=result.rooms[result.exit];var localFloor=Definition(last.room).ports[0].point.y;
                result.next=Add(last.position,Rotate(P(0,localFloor+.1f,Definition(last.room).exitOffset),last.turn));
                result.wake=Add(last.position,Rotate(P(0,localFloor+.1f,-Definition(last.room).exitOffset),last.turn));
                if(!DreamEndCaps.Choose(result,rng)){rejectedCaps++;continue;}
                result.bounds=Bounds(result);if(!InRegion(result.bounds)){rejectedBounds++;continue;}
                if(markers!=null && !markers.PlanExits(result))
                {
                    rejectedMarkers++;
                    if(generator>=13 && generator<16)
                    {
                        int deficit=Math.Max(0,floor-DreamPopulationPlanner.EnemyPoints(result,markers).Count);
                        extraRooms=Math.Min(MaximumExpandedRooms-MinimumRooms,extraRooms+Math.Max(2,(deficit+3)/4));
                    }
                    continue;
                }
                if(generator>=10) DreamExitPropCatalog.Current.Plan(result,markers);
                ValidateCore(result,measurementCount>0?measurementCount:generator>=13?MaximumExpandedRooms:generator>=12?MaximumRooms:10);return result;
            }
            throw new InvalidOperationException("Dream floor generation exhausted "+maximumAttempts+" bounded attempts; seed="+seed+" floor="+floor
                +" short="+shortPlans+" caps="+rejectedCaps+" bounds="+rejectedBounds+" markers="+rejectedMarkers+" bestRooms="+bestRooms+".");
        }
        internal static string SeedCheck(DreamFloorLayout layout)
        {
            Validate(layout);
            if (layout.kind == DreamFloorKind.Arena)
            {
                var replay = DreamArenaPlanner.Generate(layout.seed, layout.floor);
                if (layout.exitPropVersion == 0) { replay.exitPropVersion = 0; replay.nextProp = replay.wakeProp = null; }
                return "Arena seed reproduces saved layout=" + (DreamCodec.Encode(replay) == DreamCodec.Encode(layout));
            }
            if (layout.generator == AuthoredGeneratorVersion && layout.exitPropVersion == DreamExitPropCatalog.CandlePresentationVersion)
                return layout.spawnPointHash == DreamSpawnPointCatalog.Current.Fingerprint
                    ? "Authored seed reproduces saved layout=" + (DreamCodec.Encode(GenerateAuthored(layout.seed,layout.floor,DreamSpawnPointCatalog.Current,layout.encounterPlan)) == DreamCodec.Encode(layout))
                    : "Saved authored layout is valid; its marker catalog revision is unavailable.";
            return layout.generator==GeneratorVersion ? "Current seed reproduces saved layout="
                +(DreamCodec.Encode(GenerateCore(layout.seed,layout.floor,0))==DreamCodec.Encode(layout))
                : "Saved layout is valid; generator="+layout.generator+"; regeneration of this historical version is unavailable.";
        }
        internal static int Depth(DreamFloorLayout layout,int room)
        { int depth=0; while(room>0) { room=layout.rooms[room].parent; if(++depth>layout.rooms.Count) throw new InvalidDataException("Cyclic floor graph."); } return depth; }
        internal static bool InRegion(DreamVolume box) => box.min.x>=-RegionHalfSize && box.max.x<=RegionHalfSize
            && box.min.z>=-RegionHalfSize && box.max.z<=RegionHalfSize && box.min.y>=-12 && box.max.y<=20;
        private static DreamVolume Bounds(DreamFloorLayout layout)
        {
            var boxes=Volumes(layout).ToArray();
            return new DreamVolume {min=P(boxes.Min(b=>b.min.x)-1,boxes.Min(b=>b.min.y)-1,boxes.Min(b=>b.min.z)-1),
                max=P(boxes.Max(b=>b.max.x)+1,boxes.Max(b=>b.max.y)+1,boxes.Max(b=>b.max.z)+1)};
        }
        internal static void Validate(DreamFloorLayout layout)
        {
            if (layout?.kind == DreamFloorKind.Arena) { DreamArenaPlanner.Validate(layout); return; }
            if (layout == null || layout.kind != DreamFloorKind.Dungeon || layout.arena != null || layout.dungeon == null)
                throw new InvalidDataException("Unsupported dream floor kind.");
            string content = DreamCodec.Encode(layout);
            if (DreamLayoutValidationCache.Contains(content)) return;
            ValidateCore(layout,layout.generator>=13?MaximumExpandedRooms:layout.generator>=12?MaximumRooms:10);
            DreamLayoutValidationCache.Remember(content);
        }
        private static void ValidateCore(DreamFloorLayout layout,int maximumRooms)
        {
            if(layout==null || layout.version!=1 || (layout.generator<1 || layout.generator>AuthoredGeneratorVersion) || !(layout.generator<=5 ? layout.catalog==1 : layout.generator<=7 ? layout.catalog==2 : layout.catalog==CatalogVersion) || layout.floor<1
                || layout.rooms==null || layout.rooms.Count<(layout.generator>=12?MinimumRooms:6) || layout.rooms.Count>maximumRooms || layout.exit<1 || layout.exit>=layout.rooms.Count
                || layout.caps==null || layout.bounds==null || !layout.bounds.min.Finite || !layout.bounds.max.Finite
                || !layout.spawn.Finite || !layout.next.Finite || !layout.wake.Finite
                || layout.generator >= 15 && (layout.encounterPlan < -1 || layout.encounterPlan == 0 || layout.encounterPlan > 3)) throw new InvalidDataException("Unsupported dream layout.");
            var definitions=DreamCatalogData.ForVersion(layout.catalog);
            foreach(var placement in layout.rooms)
            {
                var definition=definitions.Room(placement?.room);
                // Retired templates remain readable with their exact saved geometry.
                if(layout.generator>=7 && !definition.generationAllowed)
                    throw new InvalidDataException("Retired room in new dream layout: "+definition.id);
            }
            if(layout.catalog>=2 && !CanStart(Definition(layout.rooms[0].room),layout.generator)) throw new InvalidDataException("Invalid start room role.");
            if(layout.generator==12 && !Box(layout.rooms[0]).Contains(layout.spawn)) throw new InvalidDataException("Dream spawn is outside its starting room.");
            if(layout.generator>=13 && (layout.spawnRoom<0 || layout.spawnRoom>=layout.rooms.Count
                || Definition(layout.rooms[layout.spawnRoom].room).kind!=DreamRoomKind.Room
                || !DreamPopulationPlanner.Contains(layout,layout.spawnRoom,layout.spawn)
                || !DreamSpawnPointCatalog.Identifier(layout.spawnMarker) || !DreamPoint.FiniteValue(layout.spawnYaw) || layout.spawnYaw<0 || layout.spawnYaw>=360))
                throw new InvalidDataException("Invalid saved dream player spawn.");
            if(layout.generator<13 && (layout.spawnRoom!=0 || layout.spawnMarker!=null || layout.spawnYaw!=0))
                throw new InvalidDataException("Player marker in a historical dream layout.");
            var used=new HashSet<string>(); var links=new List<DreamVolume>();
            for(int i=0;i<layout.rooms.Count;i++)
            {
                var p=layout.rooms[i]; if(p==null || !p.position.Finite || p.turn<0 || p.turn>3 || !Definition(p.room).Allows(p.turn) || !InRegion(Box(p))) throw new InvalidDataException("Invalid room placement.");
                if(i==0) {if(p.parent!=-1) throw new InvalidDataException("Invalid entrance.");}
                else
                {
                    if(p.parent<0 || p.parent>=i || p.port<0 || p.port>=Definition(p.room).ports.Length
                        || p.parentPort<0 || p.parentPort>=Definition(layout.rooms[p.parent].room).ports.Length
                        || !used.Add(p.parent+":"+p.parentPort) || !used.Add(i+":"+p.port)) throw new InvalidDataException("Invalid room graph.");
                    var parent=layout.rooms[p.parent]; var a=Definition(parent.room).ports[p.parentPort]; var b=Definition(p.room).ports[p.port];
                    var delta=Sub(Port(p,p.port),Port(parent,p.parentPort)); var dir=Direction(parent.turn+a.outward); var gap=layout.generator<3?SavedAdapterLength:0;
                    if(layout.catalog>=2 && (!a.connectable || !b.connectable || Math.Abs(a.width-b.width)>.001f || Math.Abs(a.height-b.height)>.001f
                        || Depth(layout,i)<Definition(p.room).minimumDepth || Definition(parent.room).branchOnly)
                        || a.type!=b.type || (p.turn+b.outward+2)%4!=(parent.turn+a.outward)%4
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
            var capBoxes=new List<DreamVolume>();
            foreach(var cap in layout.caps)
            {
                if(cap==null || cap.room<0 || cap.room>=layout.rooms.Count || cap.port<0 || cap.port>=Definition(layout.rooms[cap.room].room).ports.Length
                    || !used.Add(cap.room+":"+cap.port)) throw new InvalidDataException("Invalid or duplicate cap.");
                if(layout.generator<8)
                {
                    if(cap.template!=null) throw new InvalidDataException("Explicit cap in a historical layout.");
                    continue;
                }
                if(string.IsNullOrEmpty(cap.template)) throw new InvalidDataException("Missing saved endcap template.");
                var box=Box(DreamEndCaps.Placement(layout.rooms[cap.room],cap.port,layout.catalog,cap.template));
                if(!InRegion(box) || layout.rooms.Any(r=>Box(r).Intersects(box)) || capBoxes.Any(b=>b.Intersects(box)))
                    throw new InvalidDataException("Intersecting or out-of-region endcap.");
                capBoxes.Add(box);
            }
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
            var offset=layout.catalog==1?1.2f:Definition(exitRoom.room).exitOffset;
            var expectedNext=Add(exitRoom.position,Rotate(P(0,floorY+.1f,offset),exitRoom.turn));
            var expectedWake=Add(exitRoom.position,Rotate(P(0,floorY+.1f,-offset),exitRoom.turn));
            bool Equal(DreamPoint a,DreamPoint b) => Math.Abs(a.x-b.x)<.01 && Math.Abs(a.y-b.y)<.01 && Math.Abs(a.z-b.z)<.01;
            if(layout.generator<13 && !Equal(layout.spawn,P(0,.2f,0)) || layout.generator<9 && (!Equal(layout.next,expectedNext) || !Equal(layout.wake,expectedWake))
                || !Equal(layout.bounds.min,bounds.min) || !Equal(layout.bounds.max,bounds.max))
                throw new InvalidDataException("Changed saved floor anchors or bounds.");
            if(layout.generator>=9)
            {
                if(layout.spawnPointVersion!=(layout.generator>=11?2:1) || layout.spawnPointHash==null || !System.Text.RegularExpressions.Regex.IsMatch(layout.spawnPointHash,"^[A-F0-9]{64}$")
                    || !DreamSpawnPointCatalog.Identifier(layout.nextMarker) || !DreamSpawnPointCatalog.Identifier(layout.wakeMarker)
                    || layout.nextRoom<0 || layout.nextRoom>=DreamPopulationPlanner.SectionCount(layout) || layout.wakeRoom<0 || layout.wakeRoom>=DreamPopulationPlanner.SectionCount(layout)
                    || layout.generator>=12 && (DreamPopulationPlanner.Reserved(layout,layout.nextRoom,DreamPopulationPlanner.StartRoom(layout))
                        || DreamPopulationPlanner.Reserved(layout,layout.wakeRoom,DreamPopulationPlanner.StartRoom(layout)))
                    || layout.nextRoom==layout.wakeRoom && layout.nextMarker==layout.wakeMarker
                    || !DreamPopulationPlanner.Contains(layout,layout.nextRoom,layout.next) || !DreamPopulationPlanner.Contains(layout,layout.wakeRoom,layout.wake)
                    || !DreamSpawnPointCatalog.Separate(layout.next,layout.wake)
                    || !DreamPoint.FiniteValue(layout.nextYaw) || layout.nextYaw<0 || layout.nextYaw>=360
                    || !DreamPoint.FiniteValue(layout.wakeYaw) || layout.wakeYaw<0 || layout.wakeYaw>=360)
                    throw new InvalidDataException("Invalid saved authored exits.");
            }
            else if(layout.spawnPointVersion!=0 || layout.spawnPointHash!=null || layout.nextMarker!=null || layout.wakeMarker!=null
                || layout.nextRoom!=0 || layout.wakeRoom!=0 || layout.nextYaw!=0 || layout.wakeYaw!=0)
                throw new InvalidDataException("Authored markers in historical layout.");
            DreamExitPropCatalog.ValidateSaved(layout);
        }
    }
}
