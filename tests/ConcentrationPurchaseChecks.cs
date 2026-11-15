using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Progression;

internal static class ConcentrationPurchaseChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "ConcentrationPurchases-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var rules = new LevelProgressionRules(file);
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data); SorceryProgression.Learn(data, "shift");
        SorceryProgression.LearnModifier(data, "shift", "airShift");
        var original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 1) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: insufficient balance leaves whole document untouched");
        data.fragments = 100;
        check(rules.Purchase(data, UpgradeKind.Capacity, null, null, 1) && data.fragments == 98 && data.capacityUpgrades == 1
            && data.regenUpgrades == 0 && data.capacityFragmentsSpent == 2, "Purchase: capacity and spending committed together");
        original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 1) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: replay of old expected level cannot charge twice");
        check(rules.Purchase(data, UpgradeKind.Regeneration, null, null, 2) && data.fragments == 95
            && data.regenFragmentsSpent == 3 && SorceryProgression.MarkLevel(data) == 3, "Purchase: shared Mark level determines next price");
        check(rules.Purchase(data, UpgradeKind.Ability, "shift", null, 0) && data.learnedAbilities[0].level == 1
            && data.learnedAbilities[0].power == 1, "Purchase: maximum selected power follows the next level");
        check(!rules.SelectPower(data, "shift", null, 1) && !rules.SelectPower(data, "shift", null, 2)
            && !rules.SelectPower(data, "shift", null, -1), "Power: only learned powers can be selected");
        check(rules.SelectPower(data, "shift", null, 0), "Power: can return to cheapest version");
        check(!rules.Purchase(data, UpgradeKind.Modifier, "shift", "airShift", 1), "Purchase: Air Shift has no invented upgrades");
        check(!rules.Purchase(data, UpgradeKind.Ability, "telekinesis", null, 0), "Purchase: unlearned ability cannot be upgraded");
        data.learnedAbilities[0].level = SorceryProgression.MaximumElementLevel;
        original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Ability, "shift", null, 2) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: fixed level limit is enforced without a charge");
        rules.TestEconomyEnabled.Value = false;
        check(rules.Quote(data, UpgradeKind.Capacity).CanPurchase, "Purchase: legacy test economy switch cannot disable dream progression");
        rules.TestEconomyEnabled.Value = true;
        data.capacityFragmentsSpent = long.MaxValue;
        original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 3) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: spending overflow rejected before balance mutation");
        var loaded = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(loaded);
        check(loaded.fragments == data.fragments && loaded.learnedAbilities[0].level == 100 && loaded.learnedAbilities[0].power == 0,
            "Purchase: balance and selected lower power survive production save");
    }
}
