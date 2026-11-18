using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Items;
using ReddeqsUtilitySorcery.Progression;

internal static class DreamAwakeningProgressionChecks
{
    private static PlayerSorceryData Fresh() => new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
    internal static void Run(Action<bool, string> check)
    {
        RecipesAndEntry(check);
        Economy(check);
        Bosses(check);
        NativeSkills(check);
        Population(check);
        Migration(check);
    }
    private static void RecipesAndEntry(Action<bool, string> check)
    {
        var dust = EarlyProgressionItems.TremblingDustRecipe();
        check(dust.Enabled && dust.Amount == 4 && dust.CraftingStation == "piece_workbench" && dust.MinStationLevel == 1
            && dust.Requirements.Length == 1 && dust.Requirements[0].Item == SorceryPrefabIds.Items.RunicAntler
            && dust.Requirements[0].Amount == 1, "Dust: one antler, four dust, workbench level one, no Sorcery Dust");
        var potion = DreamPotion.Recipe();
        check(potion.Enabled && potion.Amount == 1 && string.IsNullOrEmpty(potion.CraftingStation)
            && potion.Requirements.Select(r => r.Item).SequenceEqual(new[] { SorceryPrefabIds.Items.TremblingDust, "Mushroom", "Honey" })
            && potion.Requirements.All(r => r.Amount == 1), "Potion: native inventory recipe with three approved ingredients");
        var data = Fresh();
        check(SorceryProgression.AwakenInDream(data) && data.TranceUnlocked && data.FirstAwakeningCompleted
            && data.slots.Count == 1 && data.slots[0].id == 1 && SorceryProgression.Selected(data) == AbilityIds.Shift
            && data.learnedAbilities.Single().level == 0 && data.fragments == 0, "Confirmed awakening: permanent Mark, Trance, zero-level Shift and free assigned slot");
        string before = SorceryDataCodec.Serialize(data);
        check(!SorceryProgression.AwakenInDream(data) && before == SorceryDataCodec.Serialize(data), "Duplicate entry cannot repeat awakening or add slots");
        data = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(data);
        check(data.DreamAwakeningCompleted && !SorceryProgression.AwakenInDream(data), "Awakening persists through production codec");
        using var mod = ModuleDefinition.ReadModule(typeof(SorceryProgression).Assembly.Location);
        var context = mod.Types.Single(t => t.Name == "DreamCharacterContext");
        var create = context.Methods.Single(m => m.Name == "New");
        check(create.Parameters.Last().Name == "allowItemTransfer" && Equals(create.Parameters.Last().Constant, false), "Weak potion creates an empty inventory by default; future transfer capability remains explicit");
        var access = mod.Types.Single(t => t.Name == "TranceAccessService").Methods.Single(m => m.Name == "CanOpenTrance");
        check(access.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "IsDreamInventory"), "Trance access rejects installed dream inventory before the debug bypass");
        var consumption = mod.Types.Single(t => t.Name == "SorceryDust").NestedTypes.Single(t => t.Name == "ConsumeHook").Methods.Single(m => m.Name == "Prefix");
        check(!consumption.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "FirstAwakening" || m.Name == "Awaken"), "Legacy dust consumption has no awakening path");
        var receive = mod.Types.Single(t => t.Name == "DreamRunServer").Methods.Single(m => m.Name == "Receive");
        check(receive.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "noEntryItems")
            && receive.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "NrOfItems"),
            "Server also rejects non-empty initial weak-potion checkpoints while preserving resume checkpoints");
    }
    private static void Economy(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "DreamEconomy-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var rules = new LevelProgressionRules(file);
        var data = Fresh(); SorceryProgression.AwakenInDream(data); data.fragments = 10000;
        SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        foreach (string ability in new[] { AbilityIds.Shift, AbilityIds.Telekinesis })
        {
            foreach (var modifier in new[] { "fourth", "second", "first", "third" })
            {
                const int price = 25;
                long before = data.fragments;
                check(DreamProgressionEconomy.ModifierCost(data, ability) == price
                    && DreamProgressionEconomy.BuyModifier(data, ability, modifier)
                    && data.fragments == before - price
                    && data.learnedModifiers.Last().level == 0
                    && data.learnedModifiers.Last().fragmentsSpent == price,
                    "Fixed modifier price independent of identity: " + ability + "/" + modifier + "=25");
                var saved = SorceryDataCodec.Serialize(data);
                check(!DreamProgressionEconomy.BuyModifier(data, ability, modifier)
                    && SorceryDataCodec.Serialize(data) == saved,
                    "Duplicate modifier purchase is free of side effects");
            }
            var full = SorceryDataCodec.Serialize(data);
            check(DreamProgressionEconomy.ModifierCost(data, ability) == 0
                && !DreamProgressionEconomy.BuyModifier(data, ability, "fifth")
                && SorceryDataCodec.Serialize(data) == full,
                "Modifier limit: a fifth purchase is rejected without spending fragments for " + ability);
        }
        check(DreamProgressionEconomy.SlotCost(data) == 50 && DreamProgressionEconomy.BuySlot(data, 1)
            && DreamProgressionEconomy.SlotCost(data) == 1000 && !DreamProgressionEconomy.BuySlot(data, 1)
            && DreamProgressionEconomy.BuySlot(data, 2) && !DreamProgressionEconomy.BuySlot(data, 3)
            && data.slotFragmentsSpent == 1050 && data.slots.Count == 3,
            "Slot prices: 50, 1000, maximum three and stale purchase rejected");
        check(rules.Quote(data, UpgradeKind.Capacity).Cost == 2 && rules.Purchase(data, UpgradeKind.Capacity, null, null, 1)
            && rules.Quote(data, UpgradeKind.Regeneration).Cost == 3 && rules.Purchase(data, UpgradeKind.Regeneration, null, null, 2)
            && rules.Quote(data, UpgradeKind.Capacity).Cost == 4, "Both Mark upgrades share one price ladder: 2, 3, 4");
        var state = data.learnedAbilities[0];
        check(rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 0) && state.power == 1
            && state.level == 1 && state.fragmentsSpent == 1, "0 to 1 costs one and selected maximum follows the new maximum");
        state.power = 0;
        check(rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 1) && state.power == 0 && state.level == 2,
            "Intentional lower selected power stays unchanged");
        foreach (int level in new[] { 2, 9, 49, 99 })
        {
            state.level = state.power = level;
            check(rules.Quote(data, UpgradeKind.Ability, AbilityIds.Shift).Cost == level + 1
                && rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, level) && state.power == level + 1,
                "Target-level price and maximum follow: " + level + " to " + (level + 1));
        }
        check(!rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 100), "Ability cap prevents level 101");
        data.fragments = 0;
        string unchanged = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 3) && !DreamProgressionEconomy.BuySlot(data, 3)
            && SorceryDataCodec.Serialize(data) == unchanged, "Insufficient funds leave the whole progression unchanged");
        data.fragments = long.MaxValue; data.capacityFragmentsSpent = long.MaxValue;
        unchanged = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 3) && SorceryDataCodec.Serialize(data) == unchanged,
            "Spending overflow is rejected before balance mutation");
        data = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(data);
        check(data.slots.Count == 3 && data.capacityUpgrades == 1 && data.regenUpgrades == 1, "Purchase balances, slots and independent Mark counters survive save/load");
        var poor = Fresh(); SorceryProgression.AwakenInDream(poor);
        unchanged = SorceryDataCodec.Serialize(poor);
        check(!DreamProgressionEconomy.BuyModifier(poor, AbilityIds.Shift, ModifierIds.AirShift)
            && !DreamProgressionEconomy.BuySlot(poor, 1) && unchanged == SorceryDataCodec.Serialize(poor),
            "Insufficient fragment balance blocks new modifiers and slots atomically");
    }
    private static DreamRun BossRun(int floor = 10) => new DreamRun
    {
        id = Guid.NewGuid().ToString("N"), player = 123, floor = floor, revision = 7, confirmed = true,
        state = DreamRunState.Active, layout = DreamArenaPlanner.Generate(42, floor),
        content = new DreamFloorContent { challenge = new DreamChallenge { boss = true, activeWave = 1,
            bossPrefab = floor == 10 ? "Eikthyr" : "gd_king", bossFragments = 10, waves = new List<bool> { false } },
            enemies = new List<DreamEnemy> { new DreamEnemy { id = "boss-1", prefab = floor == 10 ? "Eikthyr" : "gd_king", wave = 1, spawned = true } } }
    };
    private static void Bosses(Action<bool, string> check)
    {
        var data = Fresh(); SorceryProgression.AwakenInDream(data);
        var run = BossRun();
        check(!DreamEnemyLedger.Retire(run, 10, 6, "boss-1") && !DreamEnemyLedger.Retire(run, 20, 7, "boss-1")
            && run.bossVictories == null, "Stale floor/revision cannot confirm a boss victory");
        check(DreamEnemyLedger.Retire(run, 10, 7, "boss-1") && run.content.challenge.completed
            && run.bossVictories.Count == 1 && run.content.fragmentDrops.Single().amount == 10, "Confirmed boss tombstone commits fragments and one persistent victory");
        check(!DreamEnemyLedger.Retire(run, 10, 7, "boss-1") && run.bossVictories.Count == 1, "Repeated boss death cannot create another reward");
        var journal = new DreamRunJournal { world = 1, runs = new List<DreamRun> { run } };
        DreamBossRewards.Collect(journal); DreamBossRewards.Collect(journal);
        journal = DreamCodec.Copy(journal);
        check(journal.bossRewards.Count == 1, "Server outbox survives restart without duplicate collection");
        var reward = journal.bossRewards[0]; DreamBossRewards.Select(reward, true, 0, 0);
        check(DreamRewardService.PrepareBoss(data, reward) && SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) != null
            && data.slots.Count == 1 && data.dreamBossReceipts.Single().skill == 0 && SorceryProgression.Selected(data) == AbilityIds.Shift,
            "First dream Eikthyr unlocks Telekinesis without a skill level, slot or reassignment");
        var legacy = Fresh(); SorceryProgression.AwakenInDream(legacy); SorceryProgression.Learn(legacy, AbilityIds.Telekinesis);
        check(DreamRewardService.PrepareBoss(legacy, reward) && legacy.learnedAbilities.Count == 2
            && legacy.dreamBossReceipts.Single().skill == 0 && legacy.slots.Count == 1,
            "Legacy Telekinesis is retained; its first recorded dream victory does not add a skill, ability or slot");
        string before = SorceryDataCodec.Serialize(data);
        check(!DreamRewardService.PrepareBoss(data, reward) && SorceryDataCodec.Serialize(data) == before, "Replay of confirmed receipt cannot grant permanent progression twice");
        var second = BossRun(); DreamEnemyLedger.Retire(second, 10, 7, "boss-1");
        var repeat = second.bossVictories.Single(); DreamBossRewards.Select(repeat, false, (int)Skills.SkillType.Run, 12);
        check(DreamRewardService.PrepareBoss(data, repeat) && data.dreamBossReceipts.Last().target == 13,
            "A new complete Eikthyr run records a single native skill target");
        var other = BossRun(20); DreamEnemyLedger.Retire(other, 20, 7, "boss-1");
        var elder = other.bossVictories.Single(); DreamBossRewards.Select(elder, false, (int)Skills.SkillType.Swim, 21);
        check(DreamRewardService.PrepareBoss(data, elder) && data.dreamBossReceipts.Last().target == 22,
            "Other dream bosses grant a skill on the first victory");
        var locked = DreamCodec.Copy(elder); DreamBossRewards.Select(elder, false, (int)Skills.SkillType.Run, 80);
        check(DreamCodec.Encode(elder) == DreamCodec.Encode(locked), "Server selection remains immutable on duplicate proposals");
        check(DreamBossRewards.ReplaceMaxed(elder, (int)Skills.SkillType.Swim, (int)Skills.SkillType.Run, 50)
            && !DreamBossRewards.ReplaceMaxed(elder, (int)Skills.SkillType.Swim, (int)Skills.SkillType.Jump, 10)
            && elder.skippedSkills.Single() == (int)Skills.SkillType.Swim && elder.skill == (int)Skills.SkillType.Run,
            "A skill capped during the round trip can be replaced once; replay cannot reroll its replacement");
        elder.acknowledged = true;
        check(!DreamBossRewards.ReplaceMaxed(elder, (int)Skills.SkillType.Run, (int)Skills.SkillType.Jump, 10),
            "Acknowledged skill rewards cannot change selection");
        foreach (var mutate in new Action<DreamRun>[] { r => r.confirmed = false, r => r.state = DreamRunState.Suspended,
            r => r.layout.kind = DreamFloorKind.Dungeon, r => r.content.enemies[0].spawned = false,
            r => r.content.challenge.activeWave = 0 })
        {
            var invalid = BossRun(); mutate(invalid); DreamEnemyLedger.Retire(invalid, 10, 7, "boss-1");
            check(invalid.bossVictories == null, "Unconfirmed/inactive/non-arena/unspawned boss cannot award magic");
        }
        data = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(data);
        check(data.DreamEikthyrDefeated && data.dreamBossReceipts.Count == 3, "Chosen skill and first Eikthyr flag persist across reconnect");
        var historical = BossRun(); historical.content.enemies[0].dead = true; historical.content.challenge.waves[0] = true;
        historical.content.challenge.completed = true;
        var oldJournal = new DreamRunJournal { runs = new List<DreamRun> { historical } };
        DreamBossRewards.Collect(oldJournal);
        check(oldJournal.bossRewards == null, "Completed historical challenges do not mint retroactive permanent rewards");
    }
    private static void NativeSkills(Action<bool, string> check)
    {
        var skills = (Skills)RuntimeHelpers.GetUninitializedObject(typeof(Skills));
        var types = new[] { Skills.SkillType.Run, Skills.SkillType.Swim, (Skills.SkillType)(-123456) };
        skills.m_skills = types.Select(t => new Skills.SkillDef { m_skill = t }).ToList();
        var states = skills.m_skills.ToDictionary(d => d.m_skill, d => new Skills.Skill(d) { m_level = 10, m_accumulator = 7 });
        typeof(Skills).GetField("m_skillData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(skills, states);
        var excluded = new HashSet<Skills.SkillType>(); var counts = types.ToDictionary(t => t, _ => 0);
        for (int seed = 0; seed < 3000; seed++) counts[DreamSkillReward.Choose(skills, seed, excluded).m_info.m_skill]++;
        check(counts.Values.All(n => n > 850 && n < 1150), "Native registry gives equal probability to ordinary and signed custom skill IDs");
        states[types[0]].m_level = 100;
        check(Enumerable.Range(0, 100).All(seed => DreamSkillReward.Choose(skills, seed, excluded).m_info.m_skill != types[0]),
            "Maxed skills are excluded so another eligible skill receives the reward");
        check(DreamSkillReward.TryTarget(skills, (int)types[1], excluded, out float from, out float target)
            && from == 10 && target == 11, "Reward target is derived from the real character level, independent of proposed RPC levels");
        check(DreamSkillReward.Apply(skills, (int)types[1], 11) && states[types[1]].m_level == 11 && states[types[1]].m_accumulator == 7
            && states[types[2]].m_level == 10, "One native skill gains exactly one level, without XP or changes to other skills");
        DreamSkillReward.Apply(skills, (int)types[1], 11);
        check(states[types[1]].m_level == 11, "Interrupted application can retry its absolute target without a second level");
        foreach (var skill in states.Values) skill.m_level = 100;
        check(DreamSkillReward.Choose(skills, 1, excluded) == null, "All skills at native cap produce an explicit empty target");
        states[types[2]].m_level = 99;
        DreamSkillReward.Apply(skills, (int)types[2], 100);
        check(states[types[2]].m_level == Skills.c_MaxSkillLevel, "Native maximum is respected for third-party skills");
    }
    private static void Population(Action<bool, string> check)
    {
        foreach (int floor in new[] { 1, 2, 3, 4, 6, 7, 8, 9, 11, 12, 13, 19, 21, 22, 23, 29, 49 })
        {
            int stage = 1 + (floor - 1) % 10;
            check(DreamPopulationPlanner.StageFloor(floor) == stage
                && Math.Abs(DreamPopulationPlanner.AdditionalChance(floor) - (.20 + .05 * (stage - 1))) < 1e-9,
                "Stage minimum and additional probability reset: floor " + floor);
            int extra = 0, free = 0;
            for (int seed = 0; seed < 8; seed++)
            {
                var layout = DreamFloorPlanner.Generate(seed, floor); var content = DreamLootPlanner.Generate(layout);
                DreamFloorContent.Validate(content, layout);
                if (content.enemies.Count < stage || layout.rooms.Count > DreamFloorPlanner.MaximumRooms
                    || content.enemies.Select(e => e.position).Distinct().Count() != content.enemies.Count)
                    throw new Exception("Invalid staged population: " + floor + "/" + seed);
                var saved = DreamCodec.Encode(content); var copy = DreamCodec.Copy(content);
                int eligible = DreamPopulationPlanner.EnemyPoints(layout, DreamSpawnPointCatalog.Current, content.encounter?.room ?? -1)
                    .Count(p => !content.finds.Any(f => f.position.Equals(p.position)));
                extra += content.enemies.Count - stage; free += eligible - stage;
                check(saved == DreamCodec.Encode(copy), "Saved complete plan survives reload without rerolls: " + floor + "/" + seed);
                foreach (var enemy in copy.enemies) enemy.dead = true;
                DreamFloorContent.Validate(copy, layout);
            }
            double chance = DreamPopulationPlanner.AdditionalChance(floor);
            check(free > 0 && Math.Abs(extra - free * chance) < 5 * Math.Sqrt(free * chance * (1 - chance)),
                "Independent rolls on remaining markers match stage probability: floor " + floor);
        }
        foreach (int floor in new[] { 5, 10, 15, 20 })
        {
            var layout = DreamProgression.Generate(42, floor); var content = DreamLootPlanner.Generate(layout);
            check(layout.kind == DreamFloorKind.Arena && content.challenge != null && content.challenge.boss == (floor % 10 == 0),
                "Special floor retains its existing challenge scenario: " + floor);
        }
        var insufficientLayout = DreamFloorPlanner.Generate(8, 9);
        var insufficient = DreamLootPlanner.Generate(insufficientLayout);
        foreach (var point in DreamPopulationPlanner.EnemyPoints(insufficientLayout, DreamSpawnPointCatalog.Current))
            insufficient.finds.Add(new DreamFind { position = point.position });
        bool rejected = false;
        try { DreamEnemyCatalog.Current.Populate(insufficientLayout, DreamSpawnPointCatalog.Current, insufficient); }
        catch (InvalidOperationException error) { rejected = error.Message.Contains("Insufficient authored enemy capacity"); }
        check(rejected, "Insufficient free Enemy markers produce a diagnostic failure instead of an incomplete floor or stars");
        check(DreamFragments.Chance(1) == 1 && DreamFragments.Chance(9) == 1 && DreamFragments.Chance(10) == 2
            && DreamFragments.Chance(19) == 2 && DreamFragments.Chance(20) == 3 && DreamFragments.Chance(int.MaxValue) == 100,
            "Ordinary fragment chance is floor/10+1 percent with probability cap");
        foreach (int version in new[] { 8, 9, 10, 11, 12 })
        {
            var old = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v" + version);
            var before = DreamCodec.Encode(old.content); DreamPersistence.ValidateRun(old); DreamRunRules.RecoverAfterRestart(old);
            check(before == DreamCodec.Encode(old.content), "Historical floor content retained verbatim: generator " + version);
        }
    }
    private static void Migration(Action<bool, string> check)
    {
        var data = Fresh(); SorceryProgression.AwakenInDream(data); SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        SorceryProgression.LearnModifier(data, AbilityIds.Telekinesis, ModifierIds.Recall); SorceryProgression.AddSlot(data);
        data.version = 5; data.DreamAwakeningCompleted = false; data.DreamEikthyrDefeated = false;
        data.capacityUpgrades = 12; data.regenUpgrades = 7; data.fragments = 135; data.regenFragmentsSpent = 200;
        data.learnedAbilities[1].level = 50; data.learnedAbilities[1].power = 3; data.learnedAbilities[1].fragmentsSpent = 750;
        SorceryProgression.MigrateVersionFive(data); SorceryPersistence.Validate(data);
        check(data.version == 6 && data.DreamAwakeningCompleted && !data.DreamEikthyrDefeated && data.slots.Count == 2
            && data.learnedModifiers.Count == 1 && data.capacityUpgrades == 12 && data.regenUpgrades == 7 && data.fragments == 135
            && data.regenFragmentsSpent == 200 && data.learnedAbilities[1].level == 50 && data.learnedAbilities[1].power == 3
            && data.learnedAbilities[1].fragmentsSpent == 750, "v5 migration preserves all achievements, lower powers, currency and historical spending");
        string before = SorceryDataCodec.Serialize(data); SorceryProgression.MigrateVersionFive(data);
        check(before == SorceryDataCodec.Serialize(data), "v5 migration runs once without compensation or repeat rewards");
    }
}
