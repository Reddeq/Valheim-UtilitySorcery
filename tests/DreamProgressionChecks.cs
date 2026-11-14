using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Progression;

internal static class DreamProgressionChecks
{
    internal static void Loot(Action<bool, string> check)
    {
        var catalog = DreamLootCatalog.Current;
        check(catalog.Tier(1).level == 1 && catalog.Tier(10).level == 1 && catalog.Tier(11).level == 2
            && catalog.Tier(20).level == 2 && catalog.Tier(21).level == 3 && catalog.Tier(31).level == 4 && catalog.Tier(41).level == 5,
            "Tier gates use ten-floor biome blocks");
        check(Math.Abs(catalog.NextChance(1) - .02) < 1e-9 && Math.Abs(catalog.NextChance(5) - .06) < 1e-9
            && Math.Abs(catalog.NextChance(9) - .1) < 1e-9 && catalog.NextChance(1) == catalog.NextChance(11), "Configured next-tier formula resets every ten floors");
        int rareAtNine = 0;
        for (int seed = 0; seed < 1000; seed++) foreach (int floor in new[] { 1, 9, 11, 19 })
        {
            var layout = DreamProgression.Generate(seed, floor); var content = DreamLootPlanner.Generate(layout);
            DreamFloorContent.Validate(content, layout);
            int tier = catalog.Tier(floor).level;
            bool valid = content.nextTierRolled && content.finds.Count(f => f.nextTier) <= 1
                && content.finds.All(f => f.tier == tier + (f.nextTier ? 1 : 0))
                && content.finds.Count(f => f.guaranteed && f.tier == tier && !f.nextTier) == (floor == 1 ? 3 : 2)
                && (content.encounter?.offers.All(o => o.tier == tier && catalog.Tier(floor).items.Any(i => i.prefab == o.prefab)) ?? true);
            check(valid, "Loot, guarantees, rare slot and merchant tier " + floor + "/" + seed);
            if (floor == 9) rareAtNine += content.finds.Count(f => f.nextTier);
            if (seed < 10) check(DreamCodec.Encode(content) == DreamCodec.Encode(DreamLootPlanner.Generate(layout)), "Loot decisions remain deterministic");
        }
        check(rareAtNine >= 60 && rareAtNine <= 140, "One rare roll per floor approximates ten percent at floor nine: " + rareAtNine);
        var patched = DreamCodec.Copy(catalog);
        patched.Apply(DreamLootCatalog.Json<DreamLootPatch>("{\"version\":1,\"tiers\":[{\"id\":\"T1\",\"items\":[{\"prefab\":\"ModSword\",\"category\":\"Weapon\",\"weight\":7,\"minimum\":1,\"maximum\":1,\"optional\":true,\"requiredMod\":\"mod.test\"},{\"prefab\":\"Club\",\"category\":\"Weapon\",\"weight\":99},{\"prefab\":\"AxeStone\",\"category\":\"Weapon\",\"disabled\":true}]}]}"));
        check(patched.tiers[0].items.Single(i => i.prefab == "Club").weight == 99
            && !patched.tiers[0].weapons.Contains("AxeStone") && patched.tiers[0].weapons.Contains("ModSword"), "Patch adds, reweights and disables items");
        int warnings = 0;
        patched.FilterResources(p => p != "ModSword", _ => false, _ => warnings++);
        check(warnings == 1 && !patched.tiers[0].weapons.Contains("ModSword"), "Missing optional mod entry is skipped with a bounded warning");
        var required = DreamCodec.Copy(catalog); string before = DreamCodec.Encode(required);
        try { required.FilterResources(p => p != "Club", _ => true, _ => { }); throw new Exception("Missing required item accepted"); }
        catch (InvalidDataException) { check(DreamCodec.Encode(required) == before, "Missing required vanilla item fails without corrupting the catalog"); }
        var empty = DreamCodec.Copy(catalog);
        foreach (var item in empty.tiers[0].items.Where(i => i.Category == DreamLootCategory.Food)) item.optional = true;
        try { empty.FilterResources(p => !empty.tiers[0].food.Contains(p), _ => true, _ => { }); throw new Exception("Empty guarantee accepted"); }
        catch (InvalidDataException) { check(true, "Optional filtering cannot empty a guaranteed category"); }
        var directory = Path.Combine(Path.GetTempPath(), "DreamPatches-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            string Patch(int weight) => "{\"version\":1,\"tiers\":[{\"id\":\"T1\",\"items\":[{\"prefab\":\"Club\",\"category\":\"Weapon\",\"weight\":" + weight + "}]}]}";
            File.WriteAllText(Path.Combine(directory, "20-last.json"), Patch(20)); File.WriteAllText(Path.Combine(directory, "10-first.json"), Patch(10));
            var ordered = DreamCodec.Copy(catalog); ordered.ApplyDirectory(directory);
            check(ordered.tiers[0].items.Single(i => i.prefab == "Club").weight == 20, "Patch application uses ordinal filename order");
            File.WriteAllText(Path.Combine(directory, "30-invalid.json"), Patch(-1));
            string state = DreamCodec.Encode(ordered);
            try { ordered.Apply(DreamLootCatalog.Json<DreamLootPatch>(Patch(-1))); throw new Exception("Invalid weight accepted"); }
            catch (InvalidDataException) { check(DreamCodec.Encode(ordered) == state, "Invalid patch rolls back the entire file"); }
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
        var extraTier = DreamCodec.Copy(catalog);
        extraTier.Apply(new DreamLootPatch { version = 1, tiers = new System.Collections.Generic.List<DreamLootTierPatch> {
            new DreamLootTierPatch { id = "T6", level = 6, biome = "TestBiome", firstFloor = 51, lastFloor = 60,
                items = catalog.tiers[4].items.Select(item => new DreamLootItemPatch { prefab = item.prefab, category = item.category,
                    weight = item.weight, minimum = item.minimum, maximum = item.maximum }).ToList() } } });
        check(extraTier.Tier(51).level == 6 && extraTier.Next(extraTier.Tier(50)).id == "T6", "Additional data-defined tiers are supported");
    }
    internal static void Floors(Action<bool, string> check)
    {
        for (int seed = 0; seed < 10; seed++) for (int floor = 1; floor <= 20; floor++)
        {
            var layout = DreamProgression.Generate(seed, floor);
            var content = DreamLootPlanner.Generate(layout);
            DreamFloorContent.Validate(content, layout);
            check(layout.kind == (floor % 5 == 0 ? DreamFloorKind.Arena : DreamFloorKind.Dungeon), "Automatic floor kind " + floor + "/" + seed);
            if (floor % 5 != 0)
            {
                check(!DreamProgression.CanExit(layout, content, false) && DreamProgression.CanExit(layout, content, true), "Dungeon permits descent only " + floor + "/" + seed);
                continue;
            }
            var run = new DreamRun { id = Guid.NewGuid().ToString("N"), seed = seed, floor = floor, revision = 1, layout = layout, content = content };
            check(!DreamProgression.CanExit(layout, content, true) && !DreamProgression.CanExit(layout, content, false), "Unfinished trial locks both exits " + floor + "/" + seed);
            var challenge = content.challenge;
            if (floor % 10 == 0)
                check(challenge.boss && challenge.bossPrefab == (floor == 10 ? "Eikthyr" : "gd_king"), "Correct boss prefab at floor " + floor);
            else check(challenge.waves.Count == 3, "Three configured waves at floor " + floor);
            while (!challenge.completed)
            {
                if (challenge.boss) check(!challenge.Start(run, DreamFloorPlanner.P(0, .2f, 0)), "Boss waits when the player occupies its protected spawn pad");
                var player = challenge.boss ? layout.spawn : DreamFloorPlanner.P(0, .2f, 0);
                check(challenge.Start(run, player), "Next wave starts after previous victory");
                check(!challenge.Start(run, player), "A living wave prevents advancing");
                var wave = content.enemies.Where(e => e.wave == challenge.activeWave).ToArray();
                check(wave.All(e => e.spawned && DreamArenaPlanner.Distance(e.position, player) >= (challenge.boss ? 12 : 8))
                    && content.enemies.Where(e => e.wave > challenge.activeWave).All(e => !e.spawned), "Only current wave spawns, safely away from player");
                foreach (var e in wave)
                {
                    check(DreamEnemyLedger.Retire(run, floor, 1, e.id), "Wave enemy death commits once");
                    check(!DreamEnemyLedger.Retire(run, floor, 1, e.id), "Repeated death cannot complete or reward twice");
                    if (ReferenceEquals(e, wave[0]) && wave.Length > 1)
                    {
                        var suspended = DreamCodec.Copy(run); DreamRunRules.RecoverAfterRestart(suspended);
                        check(suspended.content.challenge.activeWave == challenge.activeWave
                            && !suspended.content.challenge.CanStart(suspended.content)
                            && suspended.content.enemies.Single(saved => saved.id == e.id).dead
                            && suspended.content.enemies.Count(saved => saved.wave == challenge.activeWave && !saved.dead) == wave.Length - 1,
                            "Reconnect in the middle of a wave preserves its living and dead members");
                    }
                }
                DreamFloorContent.Validate(content, layout);
                run = DreamCodec.Copy(run); content = run.content; challenge = content.challenge;
                check(challenge.waves[challenge.activeWave - 1], "Reconnect preserves completed wave");
            }
            check(DreamProgression.CanExit(layout, content, true) && DreamProgression.CanExit(layout, content, false), "Victory durably opens both exits");
            if (floor == 5) check(content.fragmentDrops.Single(d => d.id == DreamFragments.WaveRewardId).amount == 10, "Fifth-floor victory leaves exactly ten reward fragments in addition to ordinary death rolls");
            if (floor == 10) check(content.fragmentDrops.Single().amount == 20, "Eikthyr leaves exactly twenty collectible fragments");
            if (floor == 20) check(!DreamFragments.Drops(content).Any(), "Elder has no invented default reward");
        }
        var missing = DreamArenaPlanner.Generate(1, 30);
        try { DreamLootPlanner.Generate(missing); throw new Exception("Missing boss silently accepted"); }
        catch (InvalidDataException e) { check(e.Message.Contains("30"), "Unconfigured future boss fails with a floor diagnostic"); }
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamRunServer).Assembly.Location);
        var server = assembly.MainModule.Types.Single(t => t.Name == "DreamRunServer");
        var calls = server.Methods.Single(m => m.Name == "Receive").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.DeclaringType.Name == "DreamProgression" && m.Name == "CanExit"), "Production RPC handler applies the shared exit policy");
        var death = server.Methods.Single(m => m.Name == "EnemyDied").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(death.Any(m => m.Name == "GetOwner") && death.Any(m => m.Name == "GetFloat") && death.Any(m => m.Name == "Enabled")
            && !death.Any(m => m.DeclaringType.Name == "ZDO" && m.Name == "Set"),
            "Death notification verifies server-observed health and authority without overwriting health from an RPC");
        var deathGuard = assembly.MainModule.Types.Single(t => t.Name == "DreamEnemyDeath");
        var permit = deathGuard.Methods.Single(m => m.Name == "Permit").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().ToArray();
        var ack = deathGuard.Methods.Single(m => m.Name == "Acknowledge").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(permit.Any(f => f.Name == "accepted") && ack.Any(m => m.Name == "GetServerPeer") && ack.Any(m => m.Name == "IsOwner")
            && ack.Any(m => m.Name == "GetHealth"), "Native teardown waits for an authenticated server acknowledgement of the dying owned creature");
        using var native = AssemblyDefinition.ReadAssembly(typeof(SpawnAbility).Assembly.Location);
        var ability = native.MainModule.Types.Single(t => t.Name == "SpawnAbility");
        var iterator = ability.NestedTypes.Single(t => t.Name.StartsWith("<Spawn>"));
        check(iterator.Fields.Any(f => f.Name == "<>4__this" && f.IsPublic) && iterator.Methods.Any(m => m.Name == "MoveNext")
            && ability.Fields.Any(f => f.Name == "m_owner" && f.FieldType.Name == "Character"), "Summon scope matches the installed native coroutine and owner field");
    }
    internal static void Fragments(Action<bool, string> check)
    {
        var layout = DreamFloorPlanner.Generate(195, 1);
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), floor = 100, revision = 1, seed = 17,
            layout = layout, content = DreamLootPlanner.Generate(layout) };
        var enemy = run.content.enemies.First();
        check(DreamFragments.Chance(-1) == 0 && DreamFragments.Chance(1) == 1 && DreamFragments.Chance(5) == 5
            && DreamFragments.Chance(20) == 20 && DreamFragments.Chance(500) == 100, "Fragment probability clamps the floor to 0–100 percent");
        check(DreamEnemyLedger.Retire(run, 100, 1, enemy.id, enemy.position), "Confirmed death records a drop and tombstone together");
        check(!DreamEnemyLedger.Retire(run, 100, 1, enemy.id) && run.content.fragmentDrops.Count == 1,
            "Duplicate death delivery cannot mint another fragment");
        run = DreamCodec.Copy(run);
        check(!DreamEnemyLedger.Retire(run, 100, 1, enemy.id) && run.content.fragmentDrops.Single().amount == 1,
            "Unpicked death reward survives serialization and reconnect without reroll");
        run.content.fragmentDrops[0].taken = true;
        run = DreamCodec.Copy(run);
        check(run.content.fragmentDrops[0].taken, "Pickup receipt survives reconnect");
        int observed = 0;
        run.floor = 20;
        for (int seed = 0; seed < 10000; seed++) { run.seed = seed; observed += DreamFragments.Roll(run, enemy); }
        check(observed > 1800 && observed < 2200, "Independent death seeds approximate the 20 percent chance: " + observed);
        var data = new PlayerSorceryData { fragments = 7 };
        DreamRewardService.Credit(data, run.id, 10); DreamRewardService.Credit(data, run.id, 10);
        check(data.fragments == 17 && data.dreamRewardReceipts.Count == 1, "Repeated settlement preserves the existing permanent balance and credits once");
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamRun).Assembly.Location);
        var types = assembly.MainModule.Types;
        check(!types.Single(t => t.Name == "DreamRun").Fields.Any(f => f.Name == "fragments" || f.Name == "floorClaimed"),
            "No temporary fragment counter or automatic floor reward remains");
        var server = types.Single(t => t.Name == "DreamRunServer");
        var removed = server.Methods.Single(m => m.Name == "EnemyRemoved").Body.Instructions;
        check(removed.Any(i => i.Operand is MethodReference m && m.Name == "GetFloat"), "ZDO destruction requires dead health before issuing a death reward");
        var receive = server.Methods.Single(m => m.Name == "Receive").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(receive.Count(m => m.DeclaringType.Name == "DreamFragments" && m.Name == "ValidateInventory") == 4,
            "Content operations, checkpoints, wake and descent reject forged or rolled back fragment inventories");
    }
}
