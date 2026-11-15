using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class ConcentrationProgressionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var data = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(data);
        SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift);
        SorceryProgression.SetParameter(data, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, true);
        SorceryProgression.Assign(data, 1, AbilityIds.Shift);
        SorceryProgression.SetMarkVisible(data, false);
        data.highestUnlockedMarkTier = 5;
        data.passiveDefensiveShiftCooldownUntil = 123;
        // Real v3 data has no new level fields; framework deserialization supplies zero.
        var old = SorceryDataCodec.Serialize(data).Replace("\"level\":1,", "").Replace("\"power\":1,", "");
        data = SorceryDataCodec.Deserialize(old, out _);
        SorceryPersistence.Validate(data);
        SorceryProgression.MigrateVersionThree(data);
        SorceryPersistence.Validate(data);
        check(data.version == 4 && data.fragments == 0 && SorceryProgression.MarkLevel(data) == 1,
            "Progression v4: legacy Mark tier never becomes purchased upgrades or fragments");
        check(SorceryProgression.Selected(data) == AbilityIds.Shift && !SorceryProgression.IsMarkVisible(data)
            && data.passiveDefensiveShiftCooldownUntil == 123 && data.TranceUnlocked && data.FirstAwakeningCompleted,
            "Progression v4: migration preserves selection, visibility, cooldown and awakening");
        check(data.learnedAbilities.Count == 2 && data.learnedAbilities.TrueForAll(a => a.level == 1 && a.power == 1)
            && data.learnedModifiers.Count == 1 && data.learnedModifiers[0].level == 1
            && SorceryProgression.Parameter(data, AbilityIds.Shift, ModifierIds.PassiveDefensiveShift),
            "Progression v4: migration preserves learned abilities, modifiers and activation at power one");
        var once = SorceryDataCodec.Serialize(data);
        SorceryProgression.MigrateVersionThree(data);
        check(once == SorceryDataCodec.Serialize(data), "Progression v4: migration is idempotent");
        data.capacityUpgrades = 1;
        check(SorceryProgression.MarkLevel(data) == 2 && SorceryProgression.MaxConcentration(data) == 21
            && SorceryProgression.BaseConcentrationRegen(data) == 1, "Progression v4: independent capacity purchase counter");
        data.capacityUpgrades = 0; data.regenUpgrades = 1;
        check(SorceryProgression.MarkLevel(data) == 2 && SorceryProgression.MaxConcentration(data) == 20
            && SorceryProgression.BaseConcentrationRegen(data) == 1.05f, "Progression v4: independent regeneration purchase counter");
        data.capacityUpgrades = data.regenUpgrades = 5;
        data.fragments = 120; data.capacityFragmentsSpent = 25; data.regenFragmentsSpent = 35;
        data.learnedAbilities[0].level = 7; data.learnedAbilities[0].power = 2; data.learnedAbilities[0].fragmentsSpent = 60;
        data = SorceryDataCodec.Copy(data);
        SorceryPersistence.Validate(data);
        check(SorceryProgression.MarkLevel(data) == 11 && SorceryProgression.MaxConcentration(data) == 25
            && SorceryProgression.BaseConcentrationRegen(data) == 1.25f, "Progression v4: 5+5 improvements survive production codec with level 11");
        check(data.fragments == 120 && data.capacityFragmentsSpent == 25 && data.regenFragmentsSpent == 35
            && data.learnedAbilities[0].level == 7 && data.learnedAbilities[0].power == 2 && data.learnedAbilities[0].fragmentsSpent == 60,
            "Progression v4: balance, purchase history and selected lower power round-trip");
        foreach (var mutate in new Action<PlayerSorceryData>[] { d => d.fragments = -1, d => d.capacityUpgrades = -1,
            d => d.learnedAbilities[0].power = 8, d => d.learnedModifiers[0].level = 0 })
        {
            var invalid = SorceryDataCodec.Copy(data); mutate(invalid);
            var rejected = false;
            try { SorceryPersistence.Validate(invalid); } catch (FormatException) { rejected = true; }
            check(rejected, "Progression v4: corrupt balance/counters/levels/power rejected");
        }
        var fresh = new PlayerSorceryData { version = 4 };
        check(SorceryProgression.MarkLevel(fresh) == 0 && SorceryProgression.MaxConcentration(fresh) == 0 && fresh.fragments == 0,
            "Progression v4: fresh unawakened character has no resource or automatic currency");
        SorceryPersistence.Validate(fresh);
        foreach (var version in new[] { -1, PlayerSorceryData.CurrentVersion + 1, 99 })
        {
            var future = SorceryDataCodec.Copy(fresh); future.version = version;
            var rejected = false;
            try { SorceryPersistence.Validate(future); } catch (FormatException) { rejected = true; }
            check(rejected, "Progression v4: unsupported version cannot be committed " + version);
        }
    }
}
