using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamUpgradeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        for (int technology = 1; technology <= 8; technology++)
            for (int quality = 1; quality <= 9; quality++)
            {
                int price = DreamUpgradeRules.Price(technology, quality, 8);
                check(price > 0 && DreamUpgradeRules.Price(technology, quality + 1, 8) > price
                    && (technology == 8 || DreamUpgradeRules.Price(technology + 1, quality, 8) > price),
                    "Upgrade price grows with technology and quality: " + technology + "/" + quality);
            }
        foreach (var input in new[] { (0, 1, 8), (9, 1, 8), (1, 0, 8), (1, 101, 8), (1, 1, 0) })
        {
            try { DreamUpgradeRules.Price(input.Item1, input.Item2, input.Item3); throw new Exception("Invalid price accepted"); }
            catch (ArgumentOutOfRangeException) { check(true, "Invalid upgrade pricing rejected"); }
        }
        // Actual installed ItemData/SharedData and GetMaxDurability, with no game stubs.
        var item = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData {
            m_maxDurability = 100, m_durabilityPerLevel = 50, m_maxQuality = 4 },
            m_quality = 1, m_stack = 1, m_durability = 25, m_variant = 2, m_crafterID = 987, m_crafterName = "fixture" };
        item.m_customData["third.party.property"] = "preserve";
        var reference = item; var data = item.m_customData;
        check(item.GetMaxDurability() == 100 && item.GetMaxDurability(2) == 150, "Installed quality/durability API matches audited native formula");
        check(DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 2 && Math.Abs(item.m_durability - 37.5f) < .00001f,
            "Upgrade preserves the native durability fraction at the new quality");
        check(ReferenceEquals(item, reference) && ReferenceEquals(item.m_customData, data)
            && item.m_customData["third.party.property"] == "preserve" && item.m_variant == 2 && item.m_crafterID == 987 && item.m_crafterName == "fixture",
            "Upgrade mutates the same ItemData without losing custom data, variant or crafter");
        item.m_durability = 0; check(DreamUpgradeRules.UpgradeItem(item) && item.m_durability == 0, "Broken equipment remains broken after quality improvement");
        item.m_durability = item.GetMaxDurability(); check(DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 4 && item.m_durability == item.GetMaxDurability(),
            "Undamaged equipment stays at the new maximum durability");
        float maximumDurability = item.m_durability;
        check(!DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 4 && item.m_durability == maximumDurability,
            "Native maximum-quality item is rejected without mutation");
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, -1f })
        {
            item.m_quality = 1; item.m_durability = bad;
            try { DreamUpgradeRules.UpgradeItem(item); throw new Exception("Invalid durability accepted"); }
            catch (FormatException) { check(item.m_quality == 1 && (float.IsNaN(bad) ? float.IsNaN(item.m_durability) : item.m_durability == bad), "Invalid durability never partially upgrades an item"); }
        }
        check(DreamLootCatalog.Current.Technology("Bow") == 1 && DreamLootCatalog.Current.Technology("THSwordKrom") == 6
            && DreamLootCatalog.Current.Technology("SwordNiedhogg") == 7 && DreamLootCatalog.Current.Technology("SwordGold") == 8
            && DreamLootCatalog.Current.Technology("unregistered_mod_item") == 0, "Carried equipment has explicit technology without expanding the drop tables");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamUpgradeRules).Assembly.Location);
        var upgrade = mod.MainModule.Types.Single(t => t.Name == "DreamUpgradeRules").Methods.Single(m => m.Name == "UpgradeItem");
        check(!upgrade.Body.Instructions.Any(i => i.Operand is MethodReference method && (method.Name == "Clone" || method.Name == "AddItem")),
            "Shipped quality upgrade has no replacement-item/grant path");
        DreamEconomyChecks.Run(check);
    }
}
