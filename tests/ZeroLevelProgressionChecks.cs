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
        check(rules.Purchase(data,UpgradeKind.Capacity,null,null,1) && data.fragments==998 && data.capacityUpgrades==1,
            "Mark capacity remains upgradeable");
        check(rules.Purchase(data,UpgradeKind.Regeneration,null,null,2) && data.fragments==995 && data.regenUpgrades==1,
            "Mark regeneration shares the existing price ladder");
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
        SorceryPersistence.Validate(legacy);
        check(SorceryProgression.FindAbility(legacy,AbilityIds.Shift)!=null
            && SorceryProgression.ModifierLearned(legacy,AbilityIds.Shift,ModifierIds.AirShift),
            "Previously learned unlocks survive old save version conversion");
    }
}
