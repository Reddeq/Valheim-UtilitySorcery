using System;
using System.IO;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamArenaValidationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        DreamArenaValidationCache.Clear();
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = 1, player = 2, slot = 0, seed = 77,
            layout = DreamArenaPlanner.Generate(77, 1), state = DreamRunState.Active,
            character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 } };
        var timing = DreamPersistenceMetrics.Capture();
        DreamPersistence.ValidateRun(run);
        check(timing.Full == 1, "Cold arena content gets one full validation");
        var original = DreamCodec.Copy(run);
        timing = DreamPersistenceMetrics.Capture();
        for (int i = 0; i < 10; i++) { run = DreamCodec.Copy(run); run.checkpoint++; DreamPersistence.ValidateRun(run); }
        check(timing.Full == 0 && timing.Hits == 10, "Unchanged checkpoint copies reuse verified content without building terrain");
        void Reject(Action<DreamRun> mutation, string label)
        {
            var damaged = DreamCodec.Copy(original); mutation(damaged);
            try { DreamPersistence.ValidateRun(damaged); }
            catch (InvalidDataException) { check(true, label); return; }
            throw new Exception("Damaged cached arena accepted: " + label);
        }
        Reject(r => r.layout.arena.decorations[0].position.y += 1, "Mutation of nested geometry after validation cannot reuse trust");
        Reject(r => { r.seed++; r.layout.seed++; }, "Changed seed requires geometry revalidation and rejects mismatched placements");
        Reject(r => r.layout.arena.generator++, "Unknown generator is rejected before cache lookup");
        Reject(r => r.layout.arena.markers[0].position.x = float.NaN, "Cached layout cannot hide a nonfinite marker");
        Reject(r => r.layout.arena.decorations[0].prefab = "Spawner_Troll", "Cached layout cannot hide an unknown prefab");
        Reject(r => r.layout.arena.perimeter[0].max.z--, "Cached layout cannot hide an open perimeter");
        var modified = DreamCodec.Copy(original); modified.layout.arena.decorations.RemoveAt(0);
        timing = DreamPersistenceMetrics.Capture(); DreamPersistence.ValidateRun(modified);
        check(timing.Full == 1, "A valid changed placement list is fully revalidated");
        timing = DreamPersistenceMetrics.Capture(); DreamPersistence.ValidateRun(original);
        check(timing.Full == 1, "Restoring another saved content under the same run key still requires validation");
        foreach (var field in new[] { "id", "world", "player", "revision" })
        {
            var different = DreamCodec.Copy(original);
            if (field == "id") different.id = Guid.NewGuid().ToString("N");
            if (field == "world") different.world++;
            if (field == "player") different.player++;
            if (field == "revision") different.revision++;
            timing = DreamPersistenceMetrics.Capture(); DreamPersistence.ValidateRun(different);
            check(timing.Full == 1, "Verified content is scoped independently by " + field);
        }
        for (int i = 0; i < 70; i++) { var different = DreamCodec.Copy(original); different.revision = 10 + i; DreamPersistence.ValidateRun(different); }
        check(DreamArenaValidationCache.Count == DreamArenaValidationCache.Capacity, "Validation cache remains bounded across runs and revisions");
        DreamArenaValidationCache.Clear(); timing = DreamPersistenceMetrics.Capture(); DreamPersistence.ValidateRun(DreamCodec.Copy(original));
        check(timing.Full == 1, "A world/process cache reset makes loaded content untrusted again");
        var cache = (System.Collections.IDictionary)typeof(DreamArenaValidationCache).GetField("entries", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        foreach (var entry in cache.Values) entry.GetType().GetField("validated", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(entry, System.Diagnostics.Stopwatch.GetTimestamp() - (long)((DreamArenaValidationCache.LifetimeSeconds + 1) * System.Diagnostics.Stopwatch.Frequency));
        timing = DreamPersistenceMetrics.Capture(); DreamPersistence.ValidateRun(original);
        check(timing.Full == 1 && DreamArenaValidationCache.Count == 1, "Expired successful results are removed and undergo full revalidation");
        var journal = new DreamRunJournal { world = 1 }; journal.runs.Add(original); journal.assignments.Add(new DreamAssignment { player = 2, slot = 0, position = DreamFloorPlanner.P(32, 5000, 32) });
        var restored = DreamCodec.Copy(journal); DreamWorldStore.Validate(restored); DreamRunRules.RecoverAfterRestart(restored.runs[0]);
        check(restored.runs[0].layout.kind == DreamFloorKind.Arena && restored.runs[0].character.inventory == "AQID", "Restart recovery still preserves validated arena and temporary inventory");
        DreamArenaValidationCache.Clear();
    }
}
