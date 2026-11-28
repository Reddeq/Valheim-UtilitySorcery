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
        check(rules.Quote(data,UpgradeKind.Capacity).Cost==5 && rules.Quote(data,UpgradeKind.Regeneration).Cost==5,
            "Purchase: both independent price ladders begin at five");
        check(rules.Purchase(data, UpgradeKind.Capacity, null, null, 1) && data.fragments == 95 && data.capacityUpgrades == 1
            && data.regenUpgrades == 0 && data.capacityFragmentsSpent == 5, "Purchase: capacity and spending committed together");
        check(rules.Quote(data,UpgradeKind.Capacity).Cost==7 && rules.Quote(data,UpgradeKind.Regeneration).Cost==5,
            "Purchase: increasing capacity does not increase regeneration price");
        original = SorceryDataCodec.Serialize(data);
        check(!rules.Purchase(data, UpgradeKind.Capacity, null, null, 1) && SorceryDataCodec.Serialize(data) == original,
            "Purchase: replay of old expected level cannot charge twice");
        check(rules.Purchase(data, UpgradeKind.Regeneration, null, null, 2) && data.fragments == 90
            && data.regenFragmentsSpent == 5 && SorceryProgression.MarkLevel(data) == 3, "Purchase: independent price ladders preserve total Mark level");
        check(rules.Quote(data,UpgradeKind.Capacity).Cost==7 && rules.Quote(data,UpgradeKind.Regeneration).Cost==7,
            "Purchase: second purchase of either characteristic costs seven");
        var specialized=SorceryDataCodec.Copy(data);
        specialized.capacityUpgrades=10;
        specialized.regenUpgrades=2;
        specialized.capacityFragmentsSpent=42; // preserve actual historical spending, not repriced
        specialized.regenFragmentsSpent=6;
        check(rules.Quote(specialized,UpgradeKind.Capacity).Cost==25
            && rules.Quote(specialized,UpgradeKind.Regeneration).Cost==9
            && rules.Purchase(specialized,UpgradeKind.Regeneration,null,null,13)
            && specialized.regenFragmentsSpent==15 && specialized.capacityFragmentsSpent==42,
            "Purchase: legacy counters determine future prices, historical spending is unchanged");
        check(LevelProgressionRules.CharacteristicCost(int.MaxValue)==4294967299L,
            "Purchase: price arithmetic cannot overflow a 32-bit counter");
        var slots=SorceryDataCodec.Copy(data);
        slots.fragments=300;
        check(SorceryProgressionEconomy.BuySlot(slots,1) && slots.fragments==250
            && SorceryProgressionEconomy.BuySlot(slots,2) && slots.fragments==0
            && slots.slots.Count==3 && slots.slotFragmentsSpent==300,
            "Slot purchases: second costs fifty and third costs two hundred fifty");
        check(!SorceryProgressionEconomy.BuySlot(slots,3),"Slot purchases: maximum remains three");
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
