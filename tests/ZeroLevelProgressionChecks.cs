using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class ZeroLevelProgressionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "ZeroProgression-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var rules = new LevelProgressionRules(file);
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data); data.fragments = 1000;
        check(!rules.Quote(data, UpgradeKind.Ability, AbilityIds.Shift).CanPurchase, "Zero levels: unlearned differs from owned zero");
        SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift);
        check(data.learnedAbilities[0].level == 0 && data.learnedAbilities[0].power == 0
            && data.learnedModifiers[0].level == 0 && data.learnedModifiers[0].power == 0, "Zero levels: learning starts both elements at zero");
        check(rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 0) && data.learnedAbilities[0].level == 1
            && data.learnedAbilities[0].power == 0 && data.fragments == 990 && data.learnedAbilities[0].fragmentsSpent == 10,
            "Zero levels: first purchase is atomic 0 to 1 without changing selected zero");
        check(!rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 0), "Zero levels: replay cannot purchase twice");
        check(rules.SelectPower(data, AbilityIds.Shift, null, 1) && rules.SelectPower(data, AbilityIds.Shift, null, 0)
            && !rules.SelectPower(data, AbilityIds.Shift, null, 2), "Zero levels: selection includes zero but never exceeds learning");
        data.learnedAbilities[0].level = 100;
        var before = SorceryDataCodec.Serialize(data);
        check(rules.Quote(data, UpgradeKind.Ability, AbilityIds.Shift).AtLimit
            && !rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 100) && SorceryDataCodec.Serialize(data) == before,
            "Zero levels: 100 cap rejects level 101 without charging");
        SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.AirShift);
        check(!rules.Quote(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift).CanPurchase,
            "Zero levels: Air Shift remains owned zero without upgrades");
        var legacy = SorceryDataCodec.Copy(data); legacy.version = 4;
        legacy.capacityUpgrades = 300000; legacy.regenUpgrades = 200000;
        legacy.learnedAbilities[0].level = 11; legacy.learnedAbilities[0].power = 5;
        foreach (var mod in legacy.learnedModifiers) mod.level = mod.power = 1;
        legacy.MarkVisible = false;
        SorceryProgression.SetParameter(legacy, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, true);
        SorceryProgression.Assign(legacy, 1, AbilityIds.Shift);
        SorceryPersistence.Validate(legacy);
        SorceryProgression.MigrateVersionFour(legacy); SorceryPersistence.Validate(legacy);
        check(legacy.learnedAbilities[0].level == 10 && legacy.learnedAbilities[0].power == 4 && legacy.fragments == data.fragments
            && legacy.learnedAbilities[0].fragmentsSpent == 10 && legacy.capacityUpgrades == 300000 && legacy.regenUpgrades == 200000,
            "Zero levels: v4 migration preserves purchases, currency and Mark counters");
        check(SorceryProgression.Parameter(legacy, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift)
            && SorceryProgression.Selected(legacy) == AbilityIds.Shift && !SorceryProgression.IsMarkVisible(legacy),
            "Zero levels: migration retains activation, selection and hidden Mark");
        before = SorceryDataCodec.Serialize(legacy); SorceryProgression.MigrateVersionFour(legacy);
        check(before == SorceryDataCodec.Serialize(legacy), "Zero levels: migration only runs once");
        var old = new PlayerSorceryData { version = 3 }; SorceryProgression.FirstAwakening(old); SorceryProgression.Learn(old, AbilityIds.Telekinesis);
        SorceryProgression.MigrateVersionThree(old); SorceryProgression.MigrateVersionFour(old); SorceryPersistence.Validate(old);
        check(old.learnedAbilities[0].level == 0 && old.learnedAbilities[0].power == 0, "Zero levels: pre-level saves migrate directly to owned zero");
        foreach (var mutate in new Action<PlayerSorceryData>[] { d => d.learnedAbilities[0].level = 101,
            d => d.learnedAbilities[0].power = -1, d => d.learnedAbilities[0].power = 101,
            d => d.learnedModifiers.Find(m => m.id == ModifierIds.AirShift).level = 1 })
        {
            var invalid = SorceryDataCodec.Copy(legacy); mutate(invalid); var rejected = false;
            try { SorceryPersistence.Validate(invalid); } catch (FormatException) { rejected = true; }
            check(rejected, "Zero levels: invalid saved level/power rejected");
        }
        legacy.capacityUpgrades = legacy.regenUpgrades = int.MaxValue;
        legacy.fragments = long.MaxValue;
        SorceryPersistence.Validate(legacy);
        check(SorceryProgression.MarkLevel(legacy) == 4294967295L && SorceryProgression.MaxConcentration(legacy) > 0
            && !float.IsInfinity(SorceryProgression.BaseConcentrationRegen(legacy)), "Mark: 64-bit total remains valid at counter type boundaries");
        check(!rules.Quote(legacy, UpgradeKind.Capacity).Limit.HasValue
            && !rules.Purchase(legacy, UpgradeKind.Capacity, null, null, SorceryProgression.MarkLevel(legacy)), "Mark: no game cap; integer counter overflow rejected");
        legacy.regenUpgrades--;
        check(rules.Purchase(legacy, UpgradeKind.Regeneration, null, null, SorceryProgression.MarkLevel(legacy))
            && legacy.regenUpgrades == int.MaxValue, "Mark: other direction remains purchasable beyond 32-bit shared level");
        var loaded = SorceryDataCodec.Copy(legacy); SorceryPersistence.Validate(loaded);
        check(SorceryProgression.MarkLevel(loaded) == 4294967295L, "Mark: large counters round-trip without a hidden gameplay ceiling");
    }
}
