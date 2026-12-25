using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class ZeroLevelProgressionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "FixedProgression-" + Guid.NewGuid().ToString("N") + ".cfg"), false) { SaveOnConfigSet = false };
        var rules = new LevelProgressionRules(file);
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data);
        data.fragments = 1000;
        check(SorceryProgression.Learn(data,AbilityIds.Shift) && SorceryProgression.LearnModifier(data,AbilityIds.Shift,ModifierIds.AirShift),
            "Abilities and modifiers remain independent permanent unlocks");
        var before = SorceryDataCodec.Serialize(data);
        foreach(var kind in new[] { UpgradeKind.Ability, UpgradeKind.Modifier })
        {
            var modifier = kind == UpgradeKind.Modifier ? ModifierIds.AirShift : null;
            check(!rules.Quote(data,kind,AbilityIds.Shift,modifier).CanPurchase
                && !rules.Purchase(data,kind,AbilityIds.Shift,modifier,0)
                && !rules.SelectPower(data,AbilityIds.Shift,modifier,1)
                && before==SorceryDataCodec.Serialize(data),
                "Retired ability/modifier power is neither purchasable nor selectable");
        }
        check(rules.Purchase(data,UpgradeKind.Capacity,null,null,1) && data.fragments==995 && data.capacityUpgrades==1,
            "Mark capacity remains upgradeable");
        check(rules.Purchase(data,UpgradeKind.Regeneration,null,null,2) && data.fragments==990 && data.regenUpgrades==1,
            "Mark regeneration has its own price ladder");
        var saved=SorceryDataCodec.Copy(data);
        SorceryPersistence.Validate(saved);
        check(SorceryProgression.FindAbility(saved,AbilityIds.Shift)!=null
            && SorceryProgression.ModifierLearned(saved,AbilityIds.Shift,ModifierIds.AirShift)
            && SorceryProgression.MaxConcentration(saved)==21
            && Math.Abs(SorceryProgression.BaseConcentrationRegen(saved)-1.05f)<.0001f,
            "Production codec retains unlocks and Mark economy independently of power");
        var legacy = SorceryDataCodec.Copy(saved); legacy.version=4;
        legacy.learnedAbilities[0].level=11; legacy.learnedAbilities[0].power=7;
        foreach(var mod in legacy.learnedModifiers)mod.level=mod.power=1;
        SorceryPersistence.Validate(legacy);
        SorceryProgression.MigrateVersionFour(legacy);
        SorceryProgression.MigrateVersionFive(legacy);
        check(legacy.version == 6, "v5 migration preserves the historical version boundary");
        SorceryProgression.MigrateVersionSix(legacy);
        SorceryPersistence.Validate(legacy);
        check(SorceryProgression.FindAbility(legacy,AbilityIds.Shift)!=null
            && SorceryProgression.ModifierLearned(legacy,AbilityIds.Shift,ModifierIds.AirShift),
            "Previously learned unlocks survive old save version conversion");

        // A literal public-v6-style document contains removed Dream fields,
        // which the current codec ignores without changing common progression.
        var old = SorceryDataCodec.Copy(saved);
        old.version = 6; old.fragments = 487; old.slotFragmentsSpent = 1050;
        old.capacityFragmentsSpent = 42; old.regenFragmentsSpent = 17;
        SorceryProgression.AddSlot(old); SorceryProgression.AddSlot(old);
        SorceryProgression.Assign(old, 2, AbilityIds.Shift); old.activeSlot = 2;
        SorceryProgression.SetParameter(old, AbilityIds.Shift, ModifierIds.AirShift, true);
        old.MarkVisible = false;
        string originalV6 = SorceryDataCodec.Serialize(old);
        originalV6 = originalV6.Substring(0, originalV6.Length - 1)
            + ",\"DreamAwakeningCompleted\":true,\"DreamEikthyrDefeated\":true,\"dreamRewardReceipts\":[\"0123456789abcdef0123456789abcdef\"]}";
        var converted = SorceryDataCodec.Deserialize(originalV6, out _);
        SorceryPersistence.Validate(converted);
        SorceryProgression.MigrateVersionSix(converted);
        SorceryPersistence.Validate(converted);
        check(converted.version == 7 && converted.fragments == 487
            && converted.capacityFragmentsSpent == 42 && converted.regenFragmentsSpent == 17
            && converted.slotFragmentsSpent == 1050 && converted.capacityUpgrades == old.capacityUpgrades
            && converted.regenUpgrades == old.regenUpgrades && converted.slots.Count == 3
            && converted.activeSlot == 2 && SorceryProgression.Selected(converted) == AbilityIds.Shift
            && SorceryProgression.Parameter(converted, AbilityIds.Shift, ModifierIds.AirShift)
            && converted.MarkVisible == false && SorceryProgression.NeedsOdinEncounter(converted),
            "public v6 preserves common progression and receives one new Odin encounter");
        var backups=new System.Collections.Generic.Dictionary<string,string>();
        SorceryPersistence.PreserveMigrationBackup(backups,originalV6);
        check(backups.TryGetValue(SorcerySaveKeys.ProgressionV6Backup,out var exact) && exact==originalV6,
            "migration keeps exact old JSON, including retired Dream data");
        SorceryPersistence.PreserveMigrationBackup(backups,SorceryDataCodec.Serialize(old));
        SorceryPersistence.PreserveMigrationBackup(backups,SorceryDataCodec.Serialize(converted));
        check(backups.Count==1 && backups[SorcerySaveKeys.ProgressionV6Backup]==originalV6,
            "repeat writes cannot overwrite original migration backup or back up current schema");
        var migratedJson = SorceryDataCodec.Serialize(converted);
        SorceryProgression.MigrateVersionSix(converted);
        check(SorceryDataCodec.Serialize(converted) == migratedJson
            && SorceryPersistence.MigrationBackupKey(6) == SorcerySaveKeys.ProgressionV6Backup,
            "v6 migration is idempotent and uses a distinct original-payload backup key");
        old.OdinEncounterCompleted = true; old.anomaliesCompleted = 12;
        old.lastAnomalyReceipt = "0123456789abcdef0123456789abcdef";
        old.perceptionCategories = 3; old.anomalyDetectorMode = 2;
        SorceryProgression.MigrateVersionSix(old);
        var standalone = SorceryDataCodec.Copy(old);
        check(!SorceryProgression.NeedsOdinEncounter(standalone) && standalone.anomaliesCompleted == 12
            && standalone.lastAnomalyReceipt == old.lastAnomalyReceipt && standalone.perceptionCategories == 3
            && standalone.anomalyDetectorMode == 2,
            "standalone v6 retains Odin receipt, anomaly progression and preferences");
    }
}
