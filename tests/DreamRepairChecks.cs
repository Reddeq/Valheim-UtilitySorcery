using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamRepairChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DreamContentTransactions.InventoryDurability(-.69f, true) == 0,
            "Native wear below zero is decoded as broken gear, not a failed fragment pickup");
        check(DreamContentTransactions.InventoryDurability(0, true) == 0
            && DreamContentTransactions.InventoryDurability(31.5f, true) == 31.5f,
            "Transaction normalization preserves zero and positive durability");
        foreach (var input in new[] { (float.NaN, true), (float.PositiveInfinity, true), (float.NegativeInfinity, true), (-1f, false) })
        {
            try { DreamContentTransactions.InventoryDurability(input.Item1, input.Item2); throw new Exception("Invalid durability accepted"); }
            catch (FormatException) { check(true, "Nonfinite or impossible non-wearing durability remains rejected"); }
        }
        check(DreamRepairRules.Value(2, 1, 8) == 36 && DreamRepairRules.Value(2, 3, 8) == 116
            && DreamRepairRules.Value(1, 4, 8) == 130,
            "Item value includes its merchant purchase price and every upgrade to its current quality");
        check(DreamRepairRules.Value(2, 3, 10) == 136,
            "Repair valuation uses the floor's persisted upgrade base cost");
        check(DreamRepairRules.Price(36, 75, 100) == 9 && DreamRepairRules.Price(116, 75, 100) == 29,
            "Repair charges the worn percentage of the quality-adjusted value");
        check(DreamRepairRules.Price(130, 0, 250) == 130 && DreamRepairRules.Price(130, -.5f, 250) == 130,
            "Broken equipment costs its full quality-adjusted value, even after native negative wear");
        check(DreamRepairRules.Price(36, 99.99f, 100) == 1,
            "Fractional repair prices round up to one whole coin");
        check(Enumerable.Range(0, 101).All(wear => DreamRepairRules.Price(100, 100 - wear, 100) == wear),
            "Exact whole-coin repair prices never round up an extra coin through floating-point cancellation");
        check(DreamRepairRules.Price(36, 100, 100) == 0 && DreamRepairRules.Price(36, 110, 100) == 0,
            "Undamaged and over-maximum durability do not create repair charges");
        foreach (var input in new[] { (0f, 0f), (float.NaN, 100f), (0f, float.PositiveInfinity) })
        {
            try { DreamRepairRules.Price(36, input.Item1, input.Item2); throw new Exception("Invalid repair accepted"); }
            catch (FormatException) { check(true, "Invalid repair durability fails before payment"); }
        }
        var item = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData {
            m_useDurability = true, m_maxQuality = 4, m_maxDurability = 100, m_durabilityPerLevel = 50 },
            m_quality = 1, m_stack = 1, m_durability = 25, m_equipped = true, m_variant = 2, m_crafterName = "original" };
        item.m_customData[DreamItemBoundary.ItemTag] = "run"; item.m_customData["other-mod"] = "kept";
        var reference = item; var data = item.m_customData;
        check(DreamContentTransactions.ImproveDuplicate(item) && item.m_quality == 2 && item.m_durability == 37.5f,
            "A duplicate first upgrades the existing ItemData while preserving its durability percentage");
        item.m_quality = 4; item.m_durability = -1;
        int grants = 0;
        var find = new DreamFind { category = DreamLootCategory.Weapon, prefab = "fixture", amount = 1 };
        check(DreamContentTransactions.Reward(find, "loot", item, (_, _) => { grants++; return false; })
            && item.m_quality == 4 && item.m_durability == 250 && grants == 0,
            "A maximum-quality duplicate fully repairs broken gear without adding an item or needing a free slot");
        check(ReferenceEquals(reference, item) && ReferenceEquals(data, item.m_customData) && item.m_equipped
            && item.m_variant == 2 && item.m_crafterName == "original" && item.m_customData["other-mod"] == "kept"
            && item.m_customData[DreamItemBoundary.ItemTag] == "run",
            "Repair preserves equipped references, quality, variant, crafter and foreign metadata");
        check(!DreamContentTransactions.Reward(find, "loot", item, (_, _) => { grants++; return true; }) && grants == 0,
            "A pristine maximum-quality duplicate grants no extra item and cannot consume a find");
        item.m_quality = 1; item.m_durability = 20;
        check(DreamRepairRules.RepairItem(item) && item.m_quality == 1 && item.m_durability == 100,
            "Craftsman repair also restores equipment below maximum quality");
        item.m_shared.m_useDurability = false; item.m_durability = 0;
        check(!DreamRepairRules.RepairItem(item), "Non-wearing items cannot be repaired");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamRepairRules).Assembly.Location);
        var transactions = mod.MainModule.Types.Single(t => t.Name == "DreamContentTransactions");
        var decode = transactions.Methods.Single(m => m.Name == "Decode");
        check(decode.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "InventoryDurability")
            && decode.Body.Instructions.Any(i => i.Operand is string s && s == "Invalid or foreign dream transaction item."),
            "Inventory decoding handles native wear while retaining foreign-item rejection");
        var apply = transactions.Methods.Single(m => m.Name == "Apply");
        check(apply.Body.Instructions.Any(i => i.Operand is string s && s == "repair")
            && apply.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "ImproveDuplicate")
            && apply.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "Pay"),
            "Server transactions support paid craftsman repairs and improve purchased duplicates");
        var receive = mod.MainModule.Types.Single(t => t.Name == "DreamRunServer").Methods.Single(m => m.Name == "Receive");
        check(receive.Body.Instructions.Any(i => i.Operand is string s && s == "repair"),
            "Repair requests enter the existing atomic transaction and replay-receipt path");
    }
}
