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
        private static readonly Lazy<DreamCatalogData> current=new Lazy<DreamCatalogData>(ReadEmbedded);
        internal static DreamCatalogData Current => current.Value;
        internal readonly DreamRoomDefinition[] Rooms,EndCaps;
        private readonly Dictionary<string,DreamRoomDefinition> byId;
        private DreamCatalogData(DreamRoomDefinition[] rooms,DreamRoomDefinition[] caps)
        {Rooms=rooms;EndCaps=caps;byId=rooms.ToDictionary(d=>d.id,StringComparer.Ordinal);}
        internal DreamRoomDefinition Room(string id) => id!=null && byId.TryGetValue(id,out var room)?room
            :throw new InvalidDataException("Unavailable dream room: "+id);
        private static DreamCatalogData ReadEmbedded()
        {
            using(var stream=typeof(DreamCatalogData).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.Rooms"))
            {
                if(stream==null)throw new InvalidDataException("Embedded dream room catalog unavailable.");
                using(var reader=new StreamReader(stream))return Load(reader.ReadToEnd());
            }
        }
        internal static DreamCatalogData Load(string json,Func<string,bool> prefabExists=null)
        {
            Catalog dto;
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json)))
                dto=(Catalog)new DataContractJsonSerializer(typeof(Catalog)).ReadObject(stream);
            if(dto==null || dto.version!=1 || dto.rooms==null || dto.rooms.Length==0 || dto.endcaps==null || dto.endcaps.Length==0)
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
                    || (!endcap && (e.size.x<=0 || e.size.z<=0)) || (endcap && !((e.size.x==0)^(e.size.z==0)))
                    || !DreamPoint.FiniteValue(e.weight) || e.weight<=0 || e.weight>10000
                    || e.rotations==null || e.rotations.Length==0 || e.rotations.Any(t=>t<0 || t>3)
                    || e.rotations.Distinct().Count()!=e.rotations.Length || e.ports==null || e.ports.Length==0
                    || endcap && e.ports.Length!=1)
                    throw new InvalidDataException("Invalid/duplicate dream room metadata: "+e?.id);
                var ports=new List<DreamPort>();
                foreach(var port in e.ports)
                {
                    if(port==null || !port.point.Finite || port.outward<0 || port.outward>3 || port.type==null
                        || !DreamPoint.FiniteValue(port.width) || port.width<=0 || !DreamPoint.FiniteValue(port.height) || port.height<=0
                        || Math.Abs(port.point.x)>e.size.x/2+.02f || Math.Abs(port.point.y)>e.size.y/2+.02f || Math.Abs(port.point.z)>e.size.z/2+.02f)
                        throw new InvalidDataException("Invalid dream connection: "+e.id);
                    ports.Add(new DreamPort(port.point.x,port.point.y,port.point.z,port.outward,port.type,port.width,port.height));
                }
                return new DreamRoomDefinition(e.id,e.prefab,theme,e.size,e.weight,ports.ToArray(),kind,e.exitAllowed,e.rotations);
            }
            var rooms=dto.rooms.Select(e=>Read(e,false)).ToArray();var caps=dto.endcaps.Select(e=>Read(e,true)).ToArray();
            if(rooms.Select(r=>r.theme).Any(t=>caps.Count(c=>c.theme==t)!=1))
                throw new InvalidDataException("Each room theme needs exactly one thin native endcap.");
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
            [DataMember(IsRequired=true)] public DreamPoint point {get;set;}
            [DataMember(IsRequired=true)] public int outward {get;set;}
            [DataMember(IsRequired=true)] public string type {get;set;}
            [DataMember(IsRequired=true)] public float width {get;set;}
            [DataMember(IsRequired=true)] public float height {get;set;}
        }
    }
}
