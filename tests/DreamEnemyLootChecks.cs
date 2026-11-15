using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamEnemyLootChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var catalog = DreamLootCatalog.Current;
        var layout = DreamProgression.Generate(195, 1);
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), seed = 195, floor = 1, revision = 1,
            layout = layout, content = DreamLootPlanner.Generate(layout) };
        var enemy = run.content.enemies.First();
        var totals = new int[6];
        bool valid = true, deterministic = true;
        for (int seed = 0; seed < 100000; seed++)
        {
            run.seed = seed;
            var drop = DreamEnemyLoot.Roll(run, enemy, enemy.position);
            if (drop == null) continue;
            totals[(int)drop.category]++;
            valid &= Allowed(drop, catalog.Tier(1));
            if (seed < 1000) deterministic &= DreamCodec.Encode(drop) == DreamCodec.Encode(DreamEnemyLoot.Roll(run, enemy, enemy.position));
        }
        check(totals.Sum() > 9600 && totals.Sum() < 10400, "Enemy loot approximates the independent ten percent chance: " + totals.Sum());
        check(Math.Abs(totals[(int)DreamLootCategory.Coins] / (double)totals.Sum() - .7) < .025
            && Math.Abs(totals[(int)DreamLootCategory.Food] / (double)totals.Sum() - .2) < .025
            && Math.Abs(totals[(int)DreamLootCategory.Utility] / (double)totals.Sum() - .1) < .025,
            "Successful drops use coin/food/utility weights 7:2:1: " + string.Join("/", new[] { totals[3], totals[0], totals[5] }));
        check(valid && totals[1] == 0 && totals[2] == 0 && totals[4] == 0, "Enemy drops contain enabled current-tier food/utility or native coin quantities only");
        check(deterministic, "Enemy loot roll reproduces the exact prefab, quantity and price after retry");
        foreach (int floor in new[] { 10, 11, 20, 21, 31, 41, 50 })
        {
            run.layout.floor = run.floor = floor;
            var seen = new HashSet<DreamLootCategory>(); valid = true;
            for (int seed = 0; seed < 4000; seed++)
            {
                run.seed = seed;
                var drop = DreamEnemyLoot.Roll(run, enemy, enemy.position);
                if (drop == null) continue;
                seen.Add(drop.category); valid &= Allowed(drop, catalog.Tier(floor));
            }
            check(valid && seen.Count == 3, "All three loot categories use the current tier on floor " + floor);
        }
        // Start again with the unmodified layout; the loops above only inspect pure rolls.
        layout = DreamProgression.Generate(195, 1);
        run = new DreamRun { id = Guid.NewGuid().ToString("N"), floor = 1, revision = 1, layout = layout, content = DreamLootPlanner.Generate(layout) };
        enemy = run.content.enemies.First();
        while (DreamEnemyLoot.Roll(run, enemy, enemy.position) == null) run.seed++;
        string before = DreamCodec.Encode(run);
        int fragments = DreamFragments.Roll(run, enemy);
        var expected = DreamEnemyLoot.Roll(run, enemy, enemy.position);
        var candidate = DreamCodec.Copy(run);
        check(!DreamEnemyLedger.Retire(candidate, 2, 1, enemy.id)
            && !DreamEnemyLedger.Retire(candidate, 1, 2, enemy.id)
            && !DreamEnemyLedger.Retire(candidate, 1, 1, "unknown")
            && DreamCodec.Encode(candidate) == before, "Wrong floor, revision and unknown enemy cannot roll or mutate loot");
        check(DreamEnemyLedger.Retire(candidate, 1, 1, enemy.id), "Accepted death records ordinary loot together with its tombstone");
        check(DreamCodec.Encode(candidate.content.enemyDrops.Single()) == DreamCodec.Encode(expected)
            && DreamFragments.Drops(candidate.content).Sum(d => d.amount) == fragments, "New loot neither replaces nor changes the separate fragment roll");
        DreamFloorContent.Validate(candidate.content, layout);
        check(DreamCodec.Encode(run) == before, "Detached death candidate leaves accepted state untouched until commit");
        var retry = DreamCodec.Copy(run); DreamEnemyLedger.Retire(retry, 1, 1, enemy.id);
        check(DreamCodec.Encode(retry) == DreamCodec.Encode(candidate), "Discarded death candidate retries without rerolling loot");
        string directory = Path.Combine(Path.GetTempPath(), "DreamEnemyLoot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "floor");
        try
        {
            void Validate(DreamRun value) => DreamFloorContent.Validate(value.content, value.layout);
            DreamCodec.AtomicWrite(path, run, Validate);
            Directory.CreateDirectory(path + ".tmp");
            try { DreamCodec.AtomicWrite(path, candidate, Validate); throw new Exception("Blocked journal write succeeded"); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { check(File.ReadAllText(path) == before, "Failed journal write preserves the accepted enemy and loot state on disk"); }
            Directory.Delete(path + ".tmp");
            DreamCodec.AtomicWrite(path, candidate, Validate);
            check(DreamCodec.Decode<DreamRun>(File.ReadAllText(path)).content.enemyDrops.Count == 1,
                "Successful journal retry persists one death drop");
        }
        finally
        {
            if (Directory.Exists(path + ".tmp")) Directory.Delete(path + ".tmp");
            foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }
        run = DreamCodec.Copy(candidate);
        string committed = DreamCodec.Encode(run);
        check(!DreamEnemyLedger.Retire(run, 1, 1, enemy.id) && committed == DreamCodec.Encode(run), "Reload and repeated death cannot mint duplicate loot");
        var dropToTake = run.content.enemyDrops.Single();
        check(DreamFloorContent.AllFinds(run.content).Contains(dropToTake), "Dropped items join the normal pickup and sale lookup");
        int granted = 0;
        check(!DreamContentTransactions.Reward(dropToTake, "loot", null, (_, amount) => { granted += amount; return false; })
            && !dropToTake.taken, "Rejected inventory grant leaves enemy loot available");
        granted = 0;
        check(DreamContentTransactions.Reward(dropToTake, "loot", null, (prefab, amount) => { granted += amount; return prefab == dropToTake.prefab; })
            && granted == dropToTake.amount, "Enemy loot grants exactly the saved quantity through the existing reward path");
        var previous = DreamCodec.Copy(run); previous.content.enemyDrops = null;
        string request = Guid.NewGuid().ToString("N");
        dropToTake.taken = true; run.content.operations.Add(request); run.content.lastOperation = request; run.content.sequence++;
        run = DreamCodec.Copy(run); DreamFloorContent.Validate(run.content, layout);
        check(run.content.enemyDrops.Single().taken
            && DreamPickupFeedback.ConfirmedFind(previous, run, request, "loot", dropToTake.id)?.amount == dropToTake.amount,
            "Taken state survives reload and an unseen death drop still produces authenticated pickup feedback");
        check(DreamPickupFeedback.ConfirmedFind(run, run, request, "loot", dropToTake.id) == null,
            "Replayed loot receipt never repeats pickup feedback");
        check(DreamFloorContent.OperationLimit(run.content) == DreamFloorContent.OperationLimit(previous.content) + 1,
            "Each saved enemy drop reserves one additional pickup operation");
        void Reject(Action<DreamRun> corrupt, string message)
        {
            var bad = DreamCodec.Copy(run); corrupt(bad);
            try { DreamFloorContent.Validate(bad.content, bad.layout); throw new Exception("Corrupt death loot accepted: " + message); }
            catch (InvalidDataException) { check(true, message); }
        }
        Reject(r => r.content.enemies.First().dead = false, "Loot without a dead enemy is rejected");
        Reject(r => r.content.enemyDrops.Add(DreamCodec.Copy(r.content.enemyDrops[0])), "Duplicate enemy loot is rejected");
        Reject(r => r.content.enemyDrops[0].id = "loot-unknown", "Loot for an unknown enemy is rejected");
        Reject(r => r.content.enemyDrops[0].category = DreamLootCategory.Weapon, "Enemy loot cannot masquerade as equipment");
        Reject(r => r.content.enemyDrops[0].amount = 0, "Zero-quantity enemy loot is rejected");
        Reject(r => r.content.enemyDrops[0].position.x = float.NaN, "Nonfinite enemy loot position is rejected");
        Reject(r => r.content.enemyDrops[0].position.x = 100000, "Enemy loot outside its floor is rejected");
        var old = DreamCodec.Copy(previous);
        string oldJson = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(DreamCodec.Encode(old.content).Split('|')[2]));
        check(!oldJson.Contains("enemyDrops") && DreamEnemyLoot.Drops(DreamCodec.Copy(old).content).Count() == 0,
            "Historical saves without the optional enemy drop ledger remain empty");
        foreach (int floor in new[] { 5, 10 })
        {
            var arena = DreamProgression.Generate(123, floor);
            var trial = new DreamRun { id = Guid.NewGuid().ToString("N"), floor = floor, revision = 1, layout = arena, content = DreamLootPlanner.Generate(arena) };
            var target = trial.content.enemies.First();
            check(!DreamEnemyLedger.Retire(trial, floor, 1, target.id) && trial.content.enemyDrops == null,
                "Unspawned wave or boss cannot award ordinary loot on floor " + floor);
            trial.content.challenge.Start(trial, arena.spawn);
            while (DreamEnemyLoot.Roll(trial, target, target.position) == null) trial.seed++;
            check(DreamEnemyLedger.Retire(trial, floor, 1, target.id) && trial.content.enemyDrops.Count == 1,
                "Ordinary loot applies to wave enemies and bosses on floor " + floor);
            DreamFloorContent.Validate(trial.content, arena);
        }
        var emptyUtility = DreamCodec.Copy(catalog);
        foreach (var item in emptyUtility.tiers[0].items.Where(i => i.Category == DreamLootCategory.Utility)) item.disabled = true;
        try { emptyUtility.Validate(); throw new Exception("Empty utility pool accepted"); }
        catch (InvalidDataException) { check(true, "An empty required death-loot pool fails configuration validation before combat"); }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamRun).Assembly.Location);
        foreach (var (type, method) in new[] { ("DreamContentView", "Update"), ("DreamContentTransactions", "Apply"),
            ("DreamPickupFeedback", "ConfirmedFind"), ("DreamConfiguration", "ValidateResources") })
            check(mod.MainModule.Types.Single(t => t.Name == type).Methods.Single(m => m.Name == method).Body.Instructions
                .Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "DreamFloorContent" && m.Name == "AllFinds"),
                type + " includes saved enemy loot in its production path");
    }

    private static bool Allowed(DreamFind drop, DreamLootTier tier)
    {
        if (drop.tier != tier.level || drop.guaranteed || drop.nextTier) return false;
        if (drop.category == DreamLootCategory.Coins)
            return drop.prefab == "Coins" && drop.amount >= 5 + (tier.level - 1) * 3 && drop.amount <= 12 + (tier.level - 1) * 3 && drop.sellPrice == 0;
        var item = tier.Enabled(drop.category).SingleOrDefault(i => i.prefab == drop.prefab);
        return (drop.category == DreamLootCategory.Food || drop.category == DreamLootCategory.Utility)
            && item != null && drop.amount >= item.minimum && drop.amount <= item.maximum;
    }
}
