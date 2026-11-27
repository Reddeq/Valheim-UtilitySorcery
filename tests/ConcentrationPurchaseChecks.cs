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
        var fixedSnapshot = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Ability, "shift", null, 0)
            && !rules.Purchase(data, UpgradeKind.Modifier, "shift", "airShift", 0)
            && !rules.SelectPower(data, "shift", null, 1)
            && !rules.Quote(data, UpgradeKind.Ability, "shift").CanPurchase
            && !rules.Quote(data, UpgradeKind.Modifier, "shift", "airShift").CanPurchase
            && SorceryDataCodec.Serialize(data) == fixedSnapshot,
            "Ability and modifier power purchases are unavailable, with no currency mutation");
        rules.TestEconomyEnabled.Value = false;
        check(rules.Quote(data, UpgradeKind.Capacity).CanPurchase, "Purchase: legacy test economy switch cannot disable sorcery progression");
        rules.TestEconomyEnabled.Value = true;
        data.capacityFragmentsSpent = long.MaxValue;
        original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 3) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: spending overflow rejected before balance mutation");
        var loaded = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(loaded);
        check(loaded.fragments == data.fragments && loaded.capacityUpgrades == data.capacityUpgrades && loaded.regenUpgrades == data.regenUpgrades,
            "Purchase: balance and selected lower power survive production save");
    }
}
