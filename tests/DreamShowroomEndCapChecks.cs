using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamShowroomEndCapChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = DreamCatalogData.Current;
        var generation = catalog.GenerationRooms.Select(r => r.id).ToArray();
        foreach (var theme in new[] {Room.Theme.ForestCrypt,Room.Theme.SunkenCrypt})
        {
            var rooms = catalog.Rooms.Where(r => r.theme == theme).OrderBy(r => r.id,StringComparer.Ordinal).ToArray();
            var caps = catalog.EndCaps.Where(r => r.theme == theme).OrderBy(r => r.id,StringComparer.Ordinal).ToArray();
            var gallery = catalog.ShowroomRooms(theme);
            check(gallery.Length == (theme == Room.Theme.ForestCrypt ? 15 : 13)
                && gallery.Select(r => r.id).Distinct().Count() == gallery.Length,
                "Showroom contains every distinct room and endcap for " + theme);
            check(gallery.Take(rooms.Length).SequenceEqual(rooms) && gallery.Skip(rooms.Length).SequenceEqual(caps),
                "Endcaps follow ordinary rooms without changing existing gallery indices: " + theme);
        }
        var data = new DreamSpawnPointCatalog();
        var kinds = Enum.GetNames(typeof(DreamMarkerType));
        foreach (var cap in catalog.EndCaps)
        {
            var originalSize = cap.size;
            var bounds = DreamSpawnPointCatalog.AuthoringBounds(cap);
            // Synthetic authoring fixtures only, never production spawn coordinates.
            // Offset from the zero-width plane to exercise the thin-wall case.
            var position = DreamFloorPlanner.P(cap.size.x == 0 ? .25f : 0,0,cap.size.z == 0 ? .25f : 0);
            var room = new DreamRoomMarkers {id = cap.id}; data.rooms.Add(room);
            for (int mask = 1; mask < 32; mask++)
                room.markers.Add(new DreamSpawnMarkerData {id = "test-"+mask,
                    types = kinds.Where((kind,index) => (mask & (1 << index)) != 0).ToArray(),
                    position = new[] {position.x,position.y,position.z}, yaw = 22.5f});
            check(bounds.Contains(position) && cap.size.Equals(originalSize) && cap.kind == DreamRoomKind.EndCap,
                "Endcap authoring accepts wall surfaces without changing the saved geometry: " + cap.id);
        }
        var json = data.Json(); var loaded = DreamSpawnPointCatalog.Load(json);
        check(loaded.rooms.Count == 8 && loaded.rooms.All(r => r.markers.Count == 31
            && r.markers.All(m => m.yaw == 22.5f && m.Types.Length > 0)),
            "All 31 nonempty marker type combinations survive endcap JSON validation and round-trip");
        check(loaded.Json() == json,"Endcap marker export retains exact identifiers, transforms and type sets");
        foreach (var cap in catalog.EndCaps)
        {
            var invalid = DreamSpawnPointCatalog.Load(json);
            invalid.rooms.Single(r => r.id == cap.id).markers[0].position[0] = 10000;
            try {invalid.Validate();throw new Exception("Out-of-bounds endcap marker accepted.");}
            catch (InvalidDataException) {check(true,"Endcap coordinate safety checks remain bounded: " + cap.id);}
        }
        var normal = catalog.Rooms.First();
        var normalBounds = DreamSpawnPointCatalog.AuthoringBounds(normal);
        check(normalBounds.min.Equals(DreamFloorPlanner.P(-normal.size.x/2,-normal.size.y/2,-normal.size.z/2))
            && normalBounds.max.Equals(DreamFloorPlanner.P(normal.size.x/2,normal.size.y/2,normal.size.z/2)),
            "Ordinary room authoring keeps its existing coordinate bounds");
        var directory = Path.Combine(Path.GetTempPath(),"DreamEndCapMarkers-"+Guid.NewGuid().ToString("N"));
        try
        {
            var workspace = new DreamMarkerWorkspace(directory);
            workspace.Edit(c => c.rooms = loaded.rooms); workspace.Export();
            var restored = new DreamMarkerWorkspace(directory);
            check(restored.Data.Json() == json,"Editor restart retains authored endcap markers");
            restored.SetTypes(loaded.rooms[0].id,"test-1",kinds);
            restored.Export(); restored.Import();
            check(restored.Data.Markers(loaded.rooms[0].id).Single(m => m.id == "test-1").Types.SequenceEqual(kinds),
                "Editing and importing endcap markers permits every existing type without a category filter");
        }
        finally
        {
            if (Directory.Exists(directory))
            {foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory);}
        }
        check(catalog.GenerationRooms.Select(r => r.id).SequenceEqual(generation)
            && catalog.EndCaps.All(r => !catalog.GenerationRooms.Contains(r)),
            "Adding endcaps to the showroom does not promote them into generated rooms");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamSpawnPointCatalog).Assembly.Location);
        var editor = mod.MainModule.Types.Single(t => t.Name == "DreamRoomShowroom");
        var builder = editor.NestedTypes.Single(t => t.Name.StartsWith("<Build>d__",StringComparison.Ordinal));
        check(builder.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand)
            .OfType<MethodReference>().Any(m => m.DeclaringType.Name == "DreamCatalogData" && m.Name == "ShowroomRooms"),
            "The actual gallery builder uses the combined room and endcap catalog");
        check(editor.Methods.Single(m => m.Name == "Add").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.DeclaringType.Name == "DreamSpawnPointCatalog" && m.Name == "AuthoringBounds"),
            "Live placement and exported JSON share the same thin-endcap coordinate rules");
    }
}
