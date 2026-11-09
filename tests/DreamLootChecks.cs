using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamLootChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var catalog = DreamLootCatalog.Current;
        for (int seed = 0; seed < 1000; seed++)
        {
            var layout = DreamFloorPlanner.Generate(seed, 1);
            var content = DreamLootPlanner.Generate(layout);
            check(DreamCodec.Encode(content) == DreamCodec.Encode(DreamLootPlanner.Generate(layout)), "Loot seed " + seed + " is deterministic");
            check(content.finds.Count(f=>f.guaranteed)==2 && content.finds.Count<=catalog.maximumFinds,"First floor seed "+seed+" has both guarantees and bounded loot");
            DreamFloorContent.Validate(content,layout);
            foreach (int floor in new[] { 3, 4, 7, 8, 11, 12, 15, 16, 30 })
            {
                var next = DreamFloorPlanner.Generate(seed, floor); var drops = DreamLootPlanner.Generate(next);
                check(drops.finds.Count<=catalog.maximumFinds && drops.finds.All(f=>!f.guaranteed),"Later authored loot remains bounded at seed "+seed+" floor "+floor);
                DreamFloorContent.Validate(drops,next);
            }
        }
        check(catalog.Tier(10).level == 1 && catalog.Tier(11).level == 2 && catalog.Tier(21).level == 3
            && catalog.Tier(31).level == 4 && catalog.Tier(41).level == 5, "Progression gates stronger equipment in ten-floor blocks");
        foreach (int seed in new[] { -1, int.MinValue, int.MaxValue })
        {
            var edge = DreamLootPlanner.Generate(DreamFloorPlanner.Generate(seed, 1));
            check(edge.finds.Count(f=>f.guaranteed)==2,"Signed seed boundary respects loot guarantees: "+seed);
        }
        using var fixture=typeof(DreamLootChecks).Assembly.GetManifestResourceStream("DreamFloor-v5-SunkenCrypt.json");
        var historical=(DreamFloorLayout)new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(fixture);
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), player = 20, world = 10, slot = 0, seed = historical.seed,
            layout = historical, state = DreamRunState.Active };
        run.content = DreamLootPlanner.Generate(run.layout);
        check(run.content.finds.Count>=2 && run.content.finds.Count(f=>f.guaranteed)==2,"Historical floor loot keeps both original guarantees");
        run.content.encounter = null;
        // Geometry isn't simulated by this runner. These are schema/protocol checks.
        run.content.placed = true;
        foreach (var find in run.content.finds) find.position = run.layout.rooms[find.room].position;
        var point = run.content.finds[0].position;
        check(DreamContentTransactions.Matches(run, 1, 0, 1) && !DreamContentTransactions.Matches(run, 2, 0, 1)
            && !DreamContentTransactions.Matches(run, 1, 1, 1) && !DreamContentTransactions.Matches(run, 1, 0, 0),
            "Content protocol rejects stale floor, sequence and checkpoint");
        check(DreamContentTransactions.Near(run, point, point)
            && !DreamContentTransactions.Near(run, point, DreamFloorPlanner.Add(point, DreamFloorPlanner.P(100, 0, 0))),
            "Content distance guard rejects foreign/far interaction");
        var operation = Guid.NewGuid().ToString("N"); run.content.finds[0].taken = true;
        run.content.operations.Add(operation); run.content.sequence = 1; run.content.lastOperation = operation;
        run.character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 };
        var copy = DreamCodec.Copy(run);
        check(copy.content.finds[0].taken && copy.content.operations.Contains(operation) && copy.content.sequence == 1,
            "Pickup availability and durable operation receipt survive serialization");
        check(DreamContentTransactions.Admit(copy, 1, 0, 1, operation) == DreamContentAdmission.Replay,
            "Duplicate operation after journal reload replays without applying inventory changes");
        var later = Guid.NewGuid().ToString("N");
        check(DreamContentTransactions.Admit(copy, 1, 0, 1, later) == DreamContentAdmission.Reject
            && DreamContentTransactions.Admit(copy, 1, 1, 1, later) == DreamContentAdmission.Apply,
            "New operation needs the latest content sequence");
        copy.content.operations.Add(later); copy.content.sequence++; copy.content.lastOperation = later;
        check(DreamContentTransactions.Admit(copy, 1, 0, 1, operation) == DreamContentAdmission.Replay,
            "Older operation ID remains idempotent after an intervening operation");
        copy.state = DreamRunState.Suspended;
        check(DreamContentTransactions.Admit(copy, 1, 0, 1, operation) == DreamContentAdmission.Reject,
            "Suspended run cannot replay or start inventory operations");
        var directory = Path.Combine(Path.GetTempPath(), "DreamLootChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); var path = Path.Combine(directory, "run");
        try
        {
            DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun);
            var failed = DreamCodec.Copy(run); failed.character.inventory = "BAUG"; failed.content.finds[1].taken = true;
            try { DreamCodec.AtomicWrite(path, failed, _ => throw new IOException("Injected before payment/checkpoint commit")); }
            catch (IOException) { }
            var saved = DreamCodec.Decode<DreamRun>(File.ReadAllText(path));
            check(saved.character.inventory == "AQID" && !saved.content.finds[1].taken && saved.content.sequence == 1,
                "Failed atomic operation retains both previous inventory and find availability");
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
        run.content = null; DreamPersistence.ValidateRun(run);
        check(DreamCodec.Copy(run).content == null, "Historical floor has no retroactive loot migration");
        check(DreamLootPlanner.Generate(DreamArenaPlanner.Generate(17, 5)).challenge != null, "Arena receives a saved challenge instead of dungeon loot");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamLootPlanner).Assembly.Location);
        var server = mod.MainModule.Types.Single(t => t.Name == "DreamRunServer").Methods.Single(m => m.Name == "Receive");
        var calls = server.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.DeclaringType.Name == "DreamContentTransactions" && m.Name == "Admit")
            && calls.Any(m => m.DeclaringType.Name == "DreamContentTransactions" && m.Name == "Apply"),
            "Shipped server routes operations through sequence and inventory validation");
        DreamPersistenceChecks.Run(check); DreamLayoutCompatibilityChecks.Run(check);
    }
}
