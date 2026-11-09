using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamArenaChecks
{
    internal static void Run(Action<bool, string> check)
    {
        double total = 0, worst = 0; int largest = 0, minDecorations = int.MaxValue, birches = 0, firs = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            var watch = Stopwatch.StartNew(); var layout = DreamArenaPlanner.Generate(seed, 2); watch.Stop();
            total += watch.Elapsed.TotalMilliseconds; worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
            var terrain = DreamArenaTerrain.Build(layout); terrain.Validate(layout.arena.maxGradient);
            birches += layout.arena.decorations.Count(d => d.prefab == "Birch1"); firs += layout.arena.decorations.Count(d => d.prefab == "FirTree");
            check(terrain.vertices.Length == 3721 && terrain.triangles.Length == 21600 && terrain.vertices.All(v => v.Finite), "Arena " + seed + ": bounded finite terrain, 3721 vertices and 7200 upward safe-slope triangles");
            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i < terrain.triangles.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    int a = terrain.triangles[i + j], b = terrain.triangles[i + (j + 1) % 3];
                    var key = (Math.Min(a, b), Math.Max(a, b)); edges.TryGetValue(key, out int count); edges[key] = count + 1;
                }
            check(edges.Values.All(c => c == 1 || c == 2) && edges.Count(e => e.Value == 1) == 240,
                "Arena " + seed + ": continuous manifold surface; only the outer square has open edges");
            check(layout.arena.markers.Count == 5 && layout.arena.markers.All(m => Math.Abs(terrain.Height(m.position.x, m.position.z)) < .001)
                && Math.Abs(terrain.Height(14, 0)) < .001 && Math.Abs(terrain.Height(0, 14)) < .001,
                "Arena " + seed + ": entry, exit, wake and 32 m central battle pad are flat");
            check(layout.arena.decorations.Count > 30 && layout.arena.decorations.All(d => DreamArenaPlanner.PlacementAllowed(layout.arena, d.position, DreamArenaPlanner.Asset(d.prefab).radius * d.scale))
                && Enumerable.Range(-48, 97).All(z => Math.Abs(terrain.Height(0, z)) < .001), "Arena " + seed + ": decorations leave protected markers and the full entry-to-exit corridor clear");
            var perimeter = layout.arena.perimeter;
            check(perimeter.Length == 5 && perimeter[0].max.z >= perimeter[2].max.z && perimeter[1].max.z >= perimeter[3].min.z
                && perimeter.Take(4).All(b => b.min.y == DreamArenaPlanner.Bottom && b.max.y == DreamArenaPlanner.Top)
                && perimeter[4].min.y == DreamArenaPlanner.Top, "Arena " + seed + ": four overlapping walls and a lid close the allowed volume");
            var encoded = DreamCodec.Encode(layout); largest = Math.Max(largest, encoded.Length); minDecorations = Math.Min(minDecorations, layout.arena.decorations.Count);
            var restored = DreamCodec.Copy(layout); DreamFloorPlanner.Validate(restored);
            check(DreamCodec.Encode(restored) == encoded && DreamCodec.Encode(DreamArenaPlanner.Generate(seed, 2)) == encoded,
                "Arena " + seed + ": typed plan, placements and atmosphere round-trip and regenerate exactly");
            check(terrain.vertices.SequenceEqual(DreamArenaTerrain.Build(restored).vertices) && terrain.triangles.SequenceEqual(DreamArenaTerrain.Build(restored).triangles),
                "Arena " + seed + ": restored mesh is identical");
            check(restored.dungeon == null && restored.rooms == null && restored.caps == null && restored.kind == DreamFloorKind.Arena && restored.version == 2
                && DreamArenaPlanner.Assets.All(a => new[] { "Birch1", "FirTree", "Bush01", "rock4_forest", "rock4_coast" }.Contains(a.id)),
                "Arena " + seed + ": independent arena payload and decoration allowlist, no gameplay content");
            check(layout.bounds.Contains(layout.spawn) && layout.bounds.Contains(layout.next)
                && !layout.bounds.Contains(DreamFloorPlanner.P(55, 0, 0), -.4f)
                && !layout.bounds.Contains(DreamFloorPlanner.P(0, 19, 0), -.4f)
                && !layout.bounds.Contains(DreamFloorPlanner.P(1024, 0, 0), 12),
                "Arena " + seed + ": shared movement/object bounds reject the perimeter, flight above it and another allocated region");
        }
        check(firs < birches, "Misty Meadow uses fewer firs than birches across 100 seeds");
        System.Console.WriteLine($"ARENA_PROFILE seeds=100 plan_average_ms={total / 100:0.###} plan_worst_ms={worst:0.###} payload_max_chars={largest} min_decorations={minDecorations}; pure plan only, not Unity physics/rendering");
        var sample = DreamArenaPlanner.Generate(int.MinValue, 1); DreamFloorPlanner.Validate(sample);
        DreamFloorPlanner.Validate(DreamArenaPlanner.Generate(int.MaxValue, int.MaxValue));
        void Reject(Action<DreamFloorLayout> mutation, string label)
        {
            var invalid = DreamCodec.Copy(sample); mutation(invalid);
            try { DreamFloorPlanner.Validate(invalid); } catch (InvalidDataException) { check(true, label); return; }
            throw new Exception("Invalid arena accepted: " + label);
        }
        Reject(l => l.kind = (DreamFloorKind)9, "Unknown floor kind fails closed");
        Reject(l => l.arena.generator++, "Unknown arena generator fails closed");
        Reject(l => l.arena.preset = "future", "Unknown arena preset fails closed");
        Reject(l => l.version = 1, "Arena data cannot masquerade as legacy schema 1");
        Reject(l => l.rooms = new List<DreamPlacement>(), "Arena rejects incompatible room payload");
        Reject(l => l.arena.markers[0].position.x = float.NaN, "Nonfinite arena marker fails closed");
        Reject(l => l.arena.perimeter[0].max.z -= 1, "Changed or open perimeter fails closed");
        Reject(l => l.arena.atmosphere.fogDensity = float.PositiveInfinity, "Nonfinite atmosphere fails closed");
        Reject(l => l.arena.decorations[0].prefab = "Spawner_Troll", "Unapproved spawner cannot enter arena data");
        Reject(l => l.arena.decorations[0].position.x = 0, "Decoration cannot block the required corridor");
        Reject(l => l.arena.cell = .01f, "Oversized terrain mesh is rejected before allocating it");
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = 1, player = 2, slot = 0, seed = 77,
            state = DreamRunState.Active, confirmed = true, nextFloorKind = DreamFloorKind.Arena,
            layout = DreamFloorPlanner.Generate(77, 1), region = DreamFloorPlanner.P(32, 5000, 32),
            character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 } };
        run.destination = DreamFloorPlanner.Add(run.region, run.layout.spawn); run.character.position = run.destination;
        var old = DreamCodec.Copy(run); DreamRunRules.Advance(run, DreamCodec.Copy(run.character), 1); run.previousFloor = old;
        var restart = DreamCodec.Copy(run); DreamRunRules.RecoverAfterRestart(restart);
        check(restart.layout.kind == DreamFloorKind.Dungeon && restart.nextFloorKind == DreamFloorKind.Arena && restart.character.inventory == "AQID", "Interrupted Dungeon to Arena transition restores previous layout, inventory and scheduled kind");
        run.previousFloor = null; run.state = DreamRunState.Active;
        var journal = new DreamRunJournal { world = 1 }; journal.runs.Add(run); journal.assignments.Add(new DreamAssignment { player = 2, slot = 0, position = run.region });
        var restoredJournal = DreamCodec.Copy(journal); DreamWorldStore.Validate(restoredJournal); DreamRunRules.RecoverAfterRestart(restoredJournal.runs[0]);
        check(restoredJournal.runs[0].layout.kind == DreamFloorKind.Arena && restoredJournal.runs[0].character.inventory == "AQID", "Confirmed arena survives production journal validation and restart recovery as an arena");
        check(run.layout.kind == DreamFloorKind.Arena && run.nextFloorKind == DreamFloorKind.Dungeon && run.rewardFragments == 0, "Arena scheduling is one-shot with no empty-floor rewards");
        var anotherArena = DreamCodec.Copy(run); anotherArena.nextFloorKind = DreamFloorKind.Arena;
        DreamRunRules.Advance(anotherArena, DreamCodec.Copy(anotherArena.character), 2);
        check(anotherArena.layout.kind == DreamFloorKind.Arena && anotherArena.seed != run.seed && anotherArena.nextFloorKind == DreamFloorKind.Dungeon,
            "An explicitly scheduled Arena to Arena transition changes its seed and consumes the assignment");
        old = DreamCodec.Copy(run); DreamRunRules.Advance(run, DreamCodec.Copy(run.character), 2); run.previousFloor = old;
        check(run.layout.kind == DreamFloorKind.Dungeon && run.layout.generator == DreamFloorPlanner.AuthoredGeneratorVersion && run.character.inventory == "AQID", "Arena to Dungeon uses the current generator through shared advancement");
        DreamRunRules.RecoverAfterRestart(run);
        check(run.layout.kind == DreamFloorKind.Arena && run.character.inventory == "AQID", "Interrupted Arena to Dungeon transition recovers the exact arena and temporary inventory");
    }
}
