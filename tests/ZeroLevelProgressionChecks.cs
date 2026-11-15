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
            && data.learnedAbilities[0].power == 1 && data.fragments == 999 && data.learnedAbilities[0].fragmentsSpent == 1,
            "Zero levels: first purchase is atomic 0 to 1 and follows the maximum");
        check(!rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 0), "Zero levels: replay cannot purchase twice");
        check(!rules.SelectPower(data, AbilityIds.Shift, null, 1) && rules.SelectPower(data, AbilityIds.Shift, null, 0)
            && !rules.SelectPower(data, AbilityIds.Shift, null, 2), "Zero levels: selection includes zero but never exceeds learning");
        check(rules.Purchase(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, 0)
            && data.learnedModifiers[0].level == 1 && data.learnedModifiers[0].power == 1,
            "Zero levels: modifier purchase follows maximum selected power");
        data.learnedModifiers[0].level = 100;
        var modifierBefore = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, 100)
            && SorceryDataCodec.Serialize(data) == modifierBefore, "Zero levels: modifier 101 cannot charge or mutate progression");
        data.learnedAbilities[0].level = 100;
        var before = SorceryDataCodec.Serialize(data);
        check(rules.Quote(data, UpgradeKind.Ability, AbilityIds.Shift).AtLimit
            && !rules.Purchase(data, UpgradeKind.Ability, AbilityIds.Shift, null, 100) && SorceryDataCodec.Serialize(data) == before,
            "Zero levels: 100 cap rejects level 101 without charging");
        SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.AirShift);
        check(rules.Quote(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift).CanPurchase,
            "Zero levels: previously learned Air Shift at zero can purchase upgrades");
        var legacy = SorceryDataCodec.Copy(data); legacy.version = 4;
        legacy.capacityUpgrades = 300000; legacy.regenUpgrades = 200000;
        legacy.learnedAbilities[0].level = 11; legacy.learnedAbilities[0].power = 5;
        foreach (var mod in legacy.learnedModifiers) mod.level = mod.power = 1;
        legacy.MarkVisible = false;
        SorceryProgression.SetParameter(legacy, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, true);
        SorceryProgression.Assign(legacy, 1, AbilityIds.Shift);
        SorceryPersistence.Validate(legacy);
        SorceryProgression.MigrateVersionFour(legacy); SorceryProgression.MigrateVersionFive(legacy); SorceryPersistence.Validate(legacy);
        check(legacy.learnedAbilities[0].level == 10 && legacy.learnedAbilities[0].power == 4 && legacy.fragments == data.fragments
            && legacy.learnedAbilities[0].fragmentsSpent == 1 && legacy.capacityUpgrades == 300000 && legacy.regenUpgrades == 200000,
            "Zero levels: v4 migration preserves purchases, currency and Mark counters");
        check(SorceryProgression.Parameter(legacy, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift)
            && SorceryProgression.Selected(legacy) == AbilityIds.Shift && !SorceryProgression.IsMarkVisible(legacy),
            "Zero levels: migration retains activation, selection and hidden Mark");
        before = SorceryDataCodec.Serialize(legacy); SorceryProgression.MigrateVersionFour(legacy);
        check(before == SorceryDataCodec.Serialize(legacy), "Zero levels: migration only runs once");
        foreach (var oldLevel in new[] { 1, 2, 11, 100, 101 })
        {
            var sample = SorceryDataCodec.Copy(legacy); sample.version = 4;
            sample.learnedAbilities[0].level = sample.learnedAbilities[0].power = oldLevel;
            foreach (var mod in sample.learnedModifiers) mod.level = mod.power = 1;
            var markLevel = SorceryProgression.MarkLevel(sample);
            SorceryPersistence.Validate(sample); SorceryProgression.MigrateVersionFour(sample);
            sample = SorceryDataCodec.Copy(sample); SorceryPersistence.Validate(sample);
            check(sample.learnedAbilities[0].level == oldLevel - 1 && sample.learnedAbilities[0].power == oldLevel - 1
                && sample.fragments == legacy.fragments && SorceryProgression.MarkLevel(sample) == markLevel,
                "Migration: boundary levels preserve the exact number of purchases " + oldLevel);
        }
        var tooHigh = SorceryDataCodec.Copy(legacy); tooHigh.version = 4;
        tooHigh.learnedAbilities[0].level = 102;
        foreach (var mod in tooHigh.learnedModifiers) mod.level = mod.power = 1;
        before = SorceryDataCodec.Serialize(tooHigh);
        var migratedCopy = SorceryDataCodec.Copy(tooHigh);
        SorceryProgression.MigrateVersionFour(migratedCopy);
        var incompatible = false;
        try { SorceryPersistence.Validate(migratedCopy); } catch (FormatException) { incompatible = true; }
        check(incompatible && SorceryDataCodec.Serialize(tooHigh) == before,
            "Migration: legacy purchases beyond new maximum fail without clamping or destroying original payload");
        var old = new PlayerSorceryData { version = 3 }; SorceryProgression.FirstAwakening(old); SorceryProgression.Learn(old, AbilityIds.Telekinesis);
        SorceryProgression.MigrateVersionThree(old); SorceryProgression.MigrateVersionFour(old); SorceryPersistence.Validate(old);
        check(old.learnedAbilities[0].level == 0 && old.learnedAbilities[0].power == 0, "Zero levels: pre-level saves migrate directly to owned zero");
        foreach (var mutate in new Action<PlayerSorceryData>[] { d => d.learnedAbilities[0].level = 101,
            d => d.learnedAbilities[0].power = -1, d => d.learnedAbilities[0].power = 101,
            d => d.learnedModifiers.Find(m => m.id == ModifierIds.AirShift).level = 101,
            d => d.learnedModifiers.Find(m => m.id == ModifierIds.AirShift).power = 1 })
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
