using System;
using System.IO;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamCheckpointCostChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = 100, player = 200, slot = 0, seed = 77,
            layout = DreamArenaPlanner.Generate(77, 1), region = DreamFloorPlanner.P(32, 5000, 32), state = DreamRunState.Active,
            character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 } };
        run.destination = DreamFloorPlanner.Add(run.region, run.layout.spawn); run.character.position = run.destination;
        var archive = new DreamArchive { player = run.player }; archive.runs.Add(run);
        string encoded = DreamCodec.Encode(archive);
        var journal = new DreamRunJournal { world = run.world }; journal.runs.Add(run);
        journal.assignments.Add(new DreamAssignment { player = run.player, slot = 0, position = run.region });
        string path = Path.Combine(Path.GetTempPath(), "Dream-cost-" + Guid.NewGuid().ToString("N"));
        try
        {
            DreamCodec.AtomicWrite(path, journal, DreamWorldStore.Validate);
            var measure = DreamPersistenceMetrics.Capture();
            for (int i = 0; i < 30; i++)
            {
                var candidate = DreamCodec.Copy(run); candidate.checkpoint++;
                var saved = DreamCodec.Decode<DreamArchive>(encoded); DreamPersistence.Validate(saved, run.player);
                encoded = DreamPersistence.PrepareArchive(saved, candidate);
                run = candidate; journal.runs[0] = candidate;
                var transactionBackup = DreamCodec.Copy(journal);
                DreamCodec.AtomicWrite(path, journal, DreamWorldStore.Validate);
            }
            check(DreamCodec.Decode<DreamArchive>(encoded).runs[0].checkpoint == 30, "Production archive and AtomicWrite checkpoint workload preserves state");
            System.Console.WriteLine("CHECKPOINT_COST count=30 " + measure.Report());
        }
        finally { foreach (var file in new[] { path, path + ".tmp", path + ".bak" }) if (File.Exists(file)) File.Delete(file); }
    }
}
