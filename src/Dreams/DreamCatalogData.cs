using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamCatalogData
    {
        private static readonly Lazy<DreamCatalogData> current=new Lazy<DreamCatalogData>(()=>ReadEmbedded("UtilitySorcery.Dreams.Rooms"));
        internal static DreamCatalogData Current => current.Value;
        private static readonly Lazy<DreamCatalogData> legacy=new Lazy<DreamCatalogData>(()=>ReadEmbedded("UtilitySorcery.Dreams.RoomsV1"));
        internal static DreamCatalogData Legacy => legacy.Value;
        private static readonly Lazy<DreamCatalogData> previous=new Lazy<DreamCatalogData>(()=>ReadEmbedded("UtilitySorcery.Dreams.RoomsV2"));
        internal static DreamCatalogData Previous => previous.Value;
        internal static DreamCatalogData ForVersion(int version)=>version==1?Legacy:version==2?Previous:version==3?Current
            :throw new InvalidDataException("Unavailable dream catalog: "+version);
        internal readonly DreamRoomDefinition[] Rooms,EndCaps,GenerationRooms;
        internal DreamRoomDefinition[] ShowroomRooms(Room.Theme theme) => Rooms.Concat(EndCaps).Where(r => r.theme == theme)
            .OrderBy(r => r.kind == DreamRoomKind.EndCap).ThenBy(r => r.id,StringComparer.Ordinal).ToArray();
        private readonly Dictionary<string,DreamRoomDefinition> byId;
        private DreamCatalogData(DreamRoomDefinition[] rooms,DreamRoomDefinition[] caps)
        {Rooms=rooms;EndCaps=caps;GenerationRooms=rooms.Where(d=>d.generationAllowed).ToArray();byId=rooms.Concat(caps).ToDictionary(d=>d.id,StringComparer.Ordinal);}
        internal DreamRoomDefinition Definition(string id) => id!=null && byId.TryGetValue(id,out var room)?room
            :throw new InvalidDataException("Unavailable dream room: "+id);
        internal DreamRoomDefinition Room(string id)
        {
            var definition=Definition(id);
            return definition.kind!=DreamRoomKind.EndCap?definition:throw new InvalidDataException("Endcap used as a room: "+id);
        }
        private static DreamCatalogData ReadEmbedded(string resource)
        {
            using(var stream=typeof(DreamCatalogData).Assembly.GetManifestResourceStream(resource))
            {
                if(stream==null)throw new InvalidDataException("Embedded dream room catalog unavailable.");
                DreamCatalogData data;
                using(var reader=new StreamReader(stream))data=Load(reader.ReadToEnd());
                if(resource=="UtilitySorcery.Dreams.Rooms")
                {
                    // Geometry helpers resolve stable IDs without a layout argument.
                    // Refuse changed historical geometry instead of silently migrating it.
                    foreach(var old in Legacy.Rooms.Concat(Legacy.EndCaps).Concat(Previous.Rooms).Concat(Previous.EndCaps))
                    {
                        var definition=data.Rooms.Concat(data.EndCaps).SingleOrDefault(d=>d.id==old.id);
                        if(definition==null || !SameGeometry(old,definition))
                            throw new InvalidDataException("Changed historical dream room: "+old.id);
                    }
                }
                return data;
            }
        }
        private static bool SameGeometry(DreamRoomDefinition a,DreamRoomDefinition b)
        {
            bool Point(DreamPoint p,DreamPoint q)=>p.x==q.x && p.y==q.y && p.z==q.z;
            return a.prefab==b.prefab && a.theme==b.theme && (a.kind==b.kind || a.ports.Length==1 && b.kind==DreamRoomKind.EndCap) && Point(a.size,b.size)
                && a.exitAllowed==b.exitAllowed && a.rotations.SequenceEqual(b.rotations) && a.ports.Length==b.ports.Length
                && a.ports.Select((p,i)=>Point(p.point,b.ports[i].point) && p.outward==b.ports[i].outward
                    && p.type==b.ports[i].type && p.width==b.ports[i].width && p.height==b.ports[i].height).All(v=>v);
        }
        internal static DreamCatalogData Load(string json,Func<string,bool> prefabExists=null)
        {
            Catalog dto;
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
                dto=(Catalog)new DataContractJsonSerializer(typeof(Catalog)).ReadObject(stream);
            if(dto==null || (dto.version<1 || dto.version>3) || dto.rooms==null || dto.rooms.Length==0 || dto.endcaps==null || dto.endcaps.Length==0)
                throw new InvalidDataException("Unsupported dream catalog.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            DreamRoomDefinition Read(Entry e,bool endcap)
            {
                bool Name(string value)=>value!=null && Regex.IsMatch(value,"^[A-Za-z0-9_]+$");
                if(e==null || !Name(e.id) || !ids.Add(e.id) || !Name(e.prefab)
                    || prefabExists!=null && !prefabExists(e.prefab)
                    || !Enum.TryParse(e.theme,out global::Room.Theme theme)
                    || (theme!=global::Room.Theme.ForestCrypt && theme!=global::Room.Theme.SunkenCrypt)
                    || !Enum.TryParse(e.kind,out DreamRoomKind kind) || !Enum.IsDefined(typeof(DreamRoomKind),kind)
                    || (kind==DreamRoomKind.EndCap)!=endcap || !e.size.Finite || e.size.x<0 || e.size.y<=0 || e.size.z<0
                    || (!endcap && (e.size.x<=0 || e.size.z<=0)) || (endcap && (dto.version<3 ? !((e.size.x==0)^(e.size.z==0)) : e.size.x==0 && e.size.z==0))
                    || !DreamPoint.FiniteValue(e.weight) || e.weight<=0 || e.weight>10000
                    || e.rotations==null || e.rotations.Length==0 || e.rotations.Any(t=>t<0 || t>3)
                    || e.rotations.Distinct().Count()!=e.rotations.Length || e.ports==null || e.ports.Length==0
                    || endcap && e.ports.Length!=1 || e.minimumDepth<0 || e.minimumDepth>6
                    || e.exitOffset.HasValue && (!DreamPoint.FiniteValue(e.exitOffset.Value) || e.exitOffset.Value<1.2f || e.exitOffset.Value>8)
                    || e.startAllowed && (endcap || e.branchOnly || e.ports.Length<2)
                    || !endcap && e.ports.Length==1 && dto.version>=2 && !e.branchOnly)
                    throw new InvalidDataException("Invalid/duplicate dream room metadata: "+e?.id);
                var ports=new List<DreamPort>();
                foreach(var port in e.ports)
                {
                    if(port==null || !port.point.Finite || port.outward<0 || port.outward>3 || port.type==null
                        || !DreamPoint.FiniteValue(port.width) || port.width<=0 || !DreamPoint.FiniteValue(port.height) || port.height<=0
                        || Math.Abs(port.point.x)>e.size.x/2+.02f || Math.Abs(port.point.y)>e.size.y/2+.02f || Math.Abs(port.point.z)>e.size.z/2+.02f)
                        throw new InvalidDataException("Invalid dream connection: "+e.id);
                    ports.Add(new DreamPort(port.point.x,port.point.y,port.point.z,port.outward,port.type,port.width,port.height) {connectable=port.connectable??true});
                }
                if(e.startAllowed && (e.generationAllowed==false || ports.Count(p=>p.connectable)<2))
                    throw new InvalidDataException("Start room needs continuing ports: "+e.id);
                return new DreamRoomDefinition(e.id,e.prefab,theme,e.size,e.weight,ports.ToArray(),kind,e.exitAllowed,e.rotations) {generationAllowed=e.generationAllowed??true,startAllowed=e.startAllowed,branchOnly=e.branchOnly,minimumDepth=e.minimumDepth,exitOffset=e.exitOffset??1.2f};
            }
            var rooms=dto.rooms.Select(e=>Read(e,false)).ToArray();var caps=dto.endcaps.Select(e=>Read(e,true)).ToArray();
            if(caps.GroupBy(c=>new {c.theme,c.ports[0].type}).Any(g=>g.Count(c=>c.size.x==0 || c.size.z==0)!=1 || dto.version<3 && g.Count()!=1)
                || rooms.Any(r=>r.ports.Any(p=>!caps.Any(c=>c.theme==r.theme && c.ports[0].type==p.type
                    && c.ports[0].width==p.width && c.ports[0].height==p.height && (c.size.x==0 || c.size.z==0)))))
                throw new InvalidDataException("Each portal profile needs a thin native fallback endcap.");
            if(dto.version>=2 && rooms.Select(r=>r.theme).Distinct().Any(t=>!rooms.Any(r=>r.theme==t && r.startAllowed && r.generationAllowed)))
                throw new InvalidDataException("Each room theme needs an explicit start room.");
            return new DreamCatalogData(rooms,caps);
        }
        [DataContract] private sealed class Catalog
        {
            [DataMember(IsRequired=true)] public int version {get;set;}
            [DataMember(IsRequired=true)] public Entry[] rooms {get;set;}
            [DataMember(IsRequired=true)] public Entry[] endcaps {get;set;}
        }
        [DataContract] private sealed class Entry
        {
            [DataMember] public bool? generationAllowed {get;set;}
            [DataMember] public bool startAllowed {get;set;}
            [DataMember] public bool branchOnly {get;set;}
            [DataMember] public int minimumDepth {get;set;}
            [DataMember] public float? exitOffset {get;set;}
            [DataMember(IsRequired=true)] public string id {get;set;}
            [DataMember(IsRequired=true)] public string prefab {get;set;}
            [DataMember(IsRequired=true)] public string theme {get;set;}
            [DataMember(IsRequired=true)] public string kind {get;set;}
            [DataMember(IsRequired=true)] public DreamPoint size {get;set;}
            [DataMember(IsRequired=true)] public float weight {get;set;}
            [DataMember(IsRequired=true)] public bool exitAllowed {get;set;}
            [DataMember(IsRequired=true)] public int[] rotations {get;set;}
            [DataMember(IsRequired=true)] public Port[] ports {get;set;}
        }
        [DataContract] private sealed class Port
        {
            [DataMember] public bool? connectable {get;set;}
            [DataMember(IsRequired=true)] public DreamPoint point {get;set;}
            [DataMember(IsRequired=true)] public int outward {get;set;}
            [DataMember(IsRequired=true)] public string type {get;set;}
            [DataMember(IsRequired=true)] public float width {get;set;}
            [DataMember(IsRequired=true)] public float height {get;set;}
        }
    }
}
