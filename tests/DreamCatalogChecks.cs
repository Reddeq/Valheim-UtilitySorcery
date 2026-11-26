using System;using System.IO;using System.Linq;using System.Text.Json.Nodes;using ReddeqsUtilitySorcery.Dreams;
internal static class DreamCatalogChecks
{
    private struct LegacyReference { public string Name => "legacy_room"; }
    private struct CurrentReference { public string name => "current_room"; }
    private struct BothReference { public string Name => "legacy"; public string name => "current"; }
    private struct UnknownReference { public int name => 0; }

    internal static void Run(Action<bool,string> check)
    {
        check(SoftReferenceName<LegacyReference>.Get(new LegacyReference())=="legacy_room",
            "Room name compatibility supports pre-1.0.30 Name");
        check(SoftReferenceName<CurrentReference>.Get(new CurrentReference())=="current_room",
            "Room name compatibility supports Valheim 1.0.30 name");
        check(SoftReferenceName<BothReference>.Get(new BothReference())=="current",
            "Room name compatibility prefers the current getter if both are present");
        bool missing=false;
        try { SoftReferenceName<UnknownReference>.Get(new UnknownReference()); }
        catch(MissingMemberException) { missing=true; }
        check(missing,"Unknown room name APIs fail closed with a diagnostic");

        using var stream=typeof(DreamCatalogChecks).Assembly.GetManifestResourceStream("DreamCatalog-v1.json");
        using var reader=new StreamReader(stream);var root=JsonNode.Parse(reader.ReadToEnd());
        var definitions=DreamCatalogData.Current.Rooms.Concat(DreamEndCaps.Catalog).ToDictionary(d=>d.id);
        check(definitions.Count==28 && DreamFloorPlanner.Catalog.Length==20,"Embedded data retains 20 room definitions and eight native caps");
        foreach(var group in new[]{"rooms","endcaps"})foreach(var node in root[group].AsArray())
        {
            var d=definitions[node["id"].GetValue<string>()];bool Point(DreamPoint p,JsonNode n)=>p.x==n["x"].GetValue<float>() && p.y==n["y"].GetValue<float>() && p.z==n["z"].GetValue<float>();
            check(d.prefab==node["prefab"].GetValue<string>() && d.theme.ToString()==node["theme"].GetValue<string>()
                && d.kind.ToString()==node["kind"].GetValue<string>() && Point(d.size,node["size"])
                && d.weight==node["weight"].GetValue<float>() && d.exitAllowed==node["exitAllowed"].GetValue<bool>()
                && d.rotations.SequenceEqual(node["rotations"].AsArray().Select(n=>n.GetValue<int>())),"Data retains every baseline room field: "+d.id);
            var ports=node["ports"].AsArray();
            check(d.ports.Length==ports.Count && d.ports.Select((p,i)=>Point(p.point,ports[i]["point"]) && p.outward==ports[i]["outward"].GetValue<int>()
                && p.type==ports[i]["type"].GetValue<string>() && p.width==ports[i]["width"].GetValue<float>() && p.height==ports[i]["height"].GetValue<float>()).All(v=>v),
                "Data retains exact connection profiles: "+d.id);
        }
        var available=definitions.Values.Select(d=>d.prefab).ToHashSet();
        void Reject(Action<JsonNode> mutate,string label)
        {
            var bad=root.DeepClone();mutate(bad);
            try {DreamCatalogData.Load(bad.ToJsonString(),available.Contains);}
            catch(Exception e) when(e is System.Runtime.Serialization.SerializationException || e is InvalidDataException || e is FormatException)
            {check(true,label);return;}
            throw new Exception("Bad catalog accepted: "+label);
        }
        Reject(n=>n["rooms"][1]["id"]=n["rooms"][0]["id"].GetValue<string>(),"Duplicate IDs are rejected across catalog entries");
        Reject(n=>n["rooms"][0]["id"]="../escape","Invalid room identifiers fail closed");
        Reject(n=>n["rooms"][0]["prefab"]="unavailable_prefab","Unavailable native source fails the supplied asset-availability check");
        Reject(n=>n["rooms"][0]["size"]["x"]=-1,"Invalid dimensions are rejected");
        Reject(n=>n["rooms"][0]["ports"][0]["point"]["x"]=500,"Connection outside room bounds is rejected");
        Reject(n=>n["rooms"][0]["ports"][0]["outward"]=8,"Noncardinal orientation is rejected");
        Reject(n=>n["rooms"][0]["rotations"][1]=0,"Duplicate permitted rotations are rejected");
        Reject(n=>n["rooms"][0]["weight"]=0,"Nonpositive room weights are rejected");
        Reject(n=>n["rooms"][0].AsObject().Remove("exitAllowed"),"Missing required metadata is rejected");
        var extended=root.DeepClone();var extra=root["rooms"][0].DeepClone();extra["id"]="compatible_variant";extended["rooms"].AsArray().Add(extra);
        check(DreamCatalogData.Load(extended.ToJsonString(),available.Contains).Rooms.Length==7,"A compatible data entry loads without changing generator code or adding native content");
    }
}