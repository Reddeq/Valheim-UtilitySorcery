using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamBalanceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var catalog = DreamLootCatalog.Current;
        check(catalog.markerFillChance == .2 && catalog.weights.SequenceEqual(new[] { 30, 5, 5, 35, 5, 20 })
            && catalog.sellValueRatio == .5 && catalog.minimumSellCoins == 1, "Approved Excel targets are used by the shipped catalog");
        check(catalog.tiers[0].items.Count == 30 && catalog.tiers[0].items.Count(i => !i.disabled) == 28
            && catalog.tiers[0].items.Single(i => i.prefab == "BoarJerky").disabled
            && catalog.tiers[0].items.Single(i => i.prefab == "Resin").disabled, "Six approved Meadows additions and two T1 exclusions");
        var patched = DreamCodec.Copy(catalog);
        patched.Apply(DreamLootCatalog.Json<DreamLootPatch>("{\"version\":1,\"tiers\":[{\"id\":\"T1\",\"items\":[{\"prefab\":\"Club\",\"category\":\"Weapon\",\"sellPrice\":17}]}]}"));
        check(patched.SellPrice("Club", DreamLootCategory.Weapon, 1) == 17, "External item patches support explicit whole-find sale prices");
        var noAmmo = DreamCodec.Copy(catalog);
        foreach(var entry in noAmmo.tiers[0].items.Where(i=>i.Category==DreamLootCategory.Ammunition))entry.optional=true;
        try { noAmmo.FilterResources(p=>!noAmmo.tiers[0].Items(DreamLootCategory.Ammunition).Contains(p),_=>true,_=>{});throw new Exception("Empty ammunition guarantee accepted"); }
        catch(InvalidDataException){check(true,"Optional resource filtering cannot empty the mandatory ammunition category");}
        var rng = new DreamRandom(12345);
        int[] categories = new int[6];
        for (int i = 0; i < 100000; i++) categories[(int)catalog.Category(catalog.tiers[0], rng)]++;
        check(categories.Select((n, i) => Math.Abs(n - 1000 * catalog.weights[i]) < 6 * Math.Sqrt(100000 * catalog.weights[i] / 100d * (1 - catalog.weights[i] / 100d))).All(b => b),
            "100000 weighted category draws match the approved distribution");
        foreach (int tier in Enumerable.Range(1, 5)) foreach (DreamLootCategory category in Enum.GetValues(typeof(DreamLootCategory)))
        {
            var find = new DreamFind { prefab = category == DreamLootCategory.Coins ? "Coins" : "test", category = category, tier = tier, amount = 1 };
            int price = DreamContentTransactions.Sale(find); find.amount = 100;
            check(price == (category == DreamLootCategory.Coins ? 0 : tier * (category == DreamLootCategory.Food ? 3 : 9))
                && DreamContentTransactions.Sale(find) == price, "Whole-find sale price, category/tier " + category + "/" + tier);
        }
        check(DreamContentTransactions.Sale(new DreamFind { prefab = DreamFragments.Prefab, category = DreamLootCategory.Utility, tier = 1 }) == 0,
            "Knowledge fragments cannot be sold");
        var priced = new DreamFind { prefab = "Stone", category = DreamLootCategory.Utility, tier = 1, amount = 1, sellPrice = 7 };
        check(DreamContentTransactions.Sale(DreamCodec.Copy(priced)) == 7, "Saved per-find price survives reload and overrides later balance changes");
        var item = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData(), m_quality = 1, m_durability = 40, m_equipped = true, m_stack = 1, m_crafterName = "Original" };
        item.m_shared.m_maxQuality = 3; item.m_shared.m_maxDurability = 100; item.m_shared.m_durabilityPerLevel = 50;
        item.m_customData[DreamItemBoundary.ItemTag] = "run"; item.m_customData["other-mod"] = "preserved";
        check(DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 2 && Math.Abs(item.m_durability - 60) < .001
            && item.m_equipped && item.m_crafterName == "Original" && item.m_customData["other-mod"] == "preserved", "Native quality upgrade preserves durability percentage, equipped state and metadata");
        check(DreamUpgradeRules.UpgradeItem(item) && item.m_quality == 3 && !DreamUpgradeRules.UpgradeItem(item)
            && item.m_quality == 3, "Repeated upgrades stop at native maximum");
        var notUpgradeable = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData() }; notUpgradeable.m_shared.m_maxQuality = 1;
        check(!DreamUpgradeRules.UpgradeItem(notUpgradeable), "Non-upgradeable equipment cannot consume a duplicate find");
        var coin = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData { m_name = "$item_coins", m_maxStackSize = 999, m_maxQuality = 1 }, m_stack = 1 };
        var inventory = new Inventory("Sale check", null, 1, 1);
        var sale = new DreamFind { prefab = "Stone", category = DreamLootCategory.Utility, tier = 1, amount = 30, sellPrice = 9 };
        int grants = 0;
        bool Grant(string prefab, int amount)
        {
            grants++;
            if (prefab != "Coins" || amount != 9) throw new Exception("Sale granted an item or wrong coin amount");
            return DreamContentTransactions.GrantItem(inventory, "1234567890abcdef1234567890abcdef", coin, amount);
        }
        check(DreamContentTransactions.Reward(sale, "sell", null, Grant) && inventory.GetAllItems().Single().m_stack == 9
            && grants == 1 && !sale.taken, "Sale grants exactly the whole-find price into a real native inventory, leaving consumption to the atomic caller");
        var full = new Inventory("Full inventory", null, 1, 1);
        var gear = new ItemDrop.ItemData { m_shared = new ItemDrop.ItemData.SharedData { m_name = "gear", m_maxStackSize = 1, m_maxQuality = 4, m_maxDurability = 100, m_durabilityPerLevel = 50 }, m_stack = 1, m_quality = 1, m_durability = 50, m_equipped = true };
        full.GetAllItems().Add(gear);
        check(!DreamContentTransactions.Reward(sale, "sell", null, (p, n) => DreamContentTransactions.GrantItem(full, "1234567890abcdef1234567890abcdef", coin, n))
            && full.NrOfItems() == 1 && !sale.taken, "Full coin capacity rejects sale without consuming the find");
        int gearGrants = 0;
        var weapon = new DreamFind { prefab = "weapon", category = DreamLootCategory.Weapon, amount = 1, tier = 1 };
        check(DreamContentTransactions.Reward(weapon, "loot", gear, (p, n) => { gearGrants++; return false; })
            && gear.m_quality == 2 && gear.m_equipped && full.NrOfItems() == 1 && gearGrants == 0, "Duplicate upgrades in a full inventory without requesting or creating another item");
        gear.m_quality = 4;
        gear.m_durability = gear.GetMaxDurability();
        check(!DreamContentTransactions.Reward(weapon, "loot", gear, (p, n) => { gearGrants++; return true; })
            && gearGrants == 0 && !weapon.taken, "Undamaged maximum-quality duplicate grants neither another item nor automatic money");

        Schedule(check);
        Floors(check);
        Protocol(check);
        DreamLayoutCompatibilityChecks.Run(check);
        DreamPersistenceChecks.Run(check);
    }

    private static void Schedule(Action<bool, string> check)
    {
        int creditedRandom = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            var run = new DreamRun { seed = unchecked(seed * -1640531527), floor = 1 };
            for (int floor = 1; floor <= 50; floor++)
            {
                run.floor = floor;
                int plan = DreamEncounterSchedule.Plan(run);
                var stateBefore = DreamCodec.Encode(run.encounters);
                var restored = DreamCodec.Copy(run);
                if (DreamEncounterSchedule.Plan(restored) != plan || DreamCodec.Encode(restored.encounters) != stateBefore)
                    throw new Exception("Encounter plan changed after save seed=" + seed + " floor=" + floor);
                if (DreamProgression.Milestone(floor))
                {
                    if (plan != -1 || floor % 10 == 0 && run.encounters.seen != 7) throw new Exception("Missing encounter before arena/block end " + seed + "/" + floor);
                }
                else
                {
                    if (floor == 1 && plan != 3) throw new Exception("First-floor fire not credited");
                    if (plan > 0 && floor < run.encounters.deadlines[plan - 1] && (run.encounters.seen & (1 << (plan - 1))) == 0) creditedRandom++;
                    run.content = plan < 0 ? new DreamFloorContent() : new DreamFloorContent { encounter = new DreamEncounter { kind = (DreamEncounterKind)(plan - 1) } };
                    DreamEncounterSchedule.Record(run);
                    if (run.encounters.seen == 7 && floor % 10 < 9 && floor != 1)
                    {
                        var next = DreamCodec.Copy(run); next.floor++;
                        if (!DreamProgression.Milestone(next.floor) && next.floor / 10 == floor / 10
                            && DreamEncounterSchedule.Plan(next) != DreamEncounter.Decision(next.seed, next.floor, DreamSpawnPointCatalog.Current))
                            throw new Exception("Already credited encounters forced a duplicate");
                    }
                }
                DreamEncounterSchedule.Validate(run);
                run.seed = unchecked(run.seed * 1664525 + 1013904223);
            }
        }
        check(creditedRandom > 0, "1000 runs across five ten-floor blocks: all NPC types, arena exclusions, early random credit, deterministic save/load and no redundant forces; early random=" + creditedRandom);
        var legacy = new DreamRun { floor = 18, seed = 123 };
        check(legacy.encounters == null, "Historical saves do not require encounter state");
        DreamEncounterSchedule.Plan(legacy);
        check(legacy.encounters.startedFloor == 18, "Legacy partial block starts from the next generated floor without rewriting past floors");
        legacy = new DreamRun { floor = 18, seed = 123, layout = new DreamFloorLayout { floor = 17 },
            content = new DreamFloorContent { encounter = new DreamEncounter { kind = DreamEncounterKind.Merchant } } };
        DreamEncounterSchedule.Plan(legacy);
        check((legacy.encounters.seen & 1) != 0, "Adoption credits the known last encounter from the historical saved floor");
        var previous = DreamCodec.Copy(legacy);
        legacy.previousFloor = previous; legacy.floor = 19; legacy.encounters = new DreamEncounterSchedule { block=1,seen=7,startedFloor=18,deadlines=new[]{11,12,13} };
        DreamRunRules.RollbackTransition(legacy);
        check(DreamCodec.Encode(legacy.encounters)==DreamCodec.Encode(previous.encounters), "Transition rollback restores the exact previous NPC schedule and credits");
    }

    private static void Floors(Action<bool, string> check)
    {
        var markers = DreamSpawnPointCatalog.Current;
        var catalog = DreamLootCatalog.Current;
        double chance = catalog.markerFillChance, rare = catalog.nextTierBaseChance, step = catalog.nextTierStepChance;
        int draws = 0, filled = 0, moreThanFour = 0, rareFinds = 0;
        try
        {
            // A controlled authored catalog separates Enemy/Loot points, so every
            // free Loot marker has the same measurable independent opportunity.
            var independent = DreamSpawnPointCatalog.Load(markers.Json());
            foreach (var room in independent.rooms)
                foreach (var marker in room.markers.Where(m => m.Allows(DreamMarkerType.Enemy) && m.Allows(DreamMarkerType.Loot)))
                    marker.types = marker.Types.Where(t => t != "Loot").ToArray();
            independent.Validate();
            catalog.nextTierBaseChance = 0; catalog.nextTierStepChance = 0;
            for (int seed = 0; seed < 1000; seed++)
            {
                int floor = seed % 50 + 1; if (DreamProgression.Milestone(floor)) floor--;
                int plan = floor == 1 ? 3 : seed % 4 == 3 ? -1 : seed % 3 + 1;
                var layout = DreamFloorPlanner.GenerateAuthored(unchecked(seed * -1640531527), floor, independent, plan);
                var content = DreamAuthoredContent.Generate(layout, independent);
                DreamFloorContent.Validate(content, layout);
                if (content.finds.Count(f => f.guaranteed) != (floor == 1 ? 3 : 2)
                    || !content.finds.Any(f => f.guaranteed && f.category == DreamLootCategory.Ammunition && f.tier == content.technology)
                    || !content.finds.Any(f => f.guaranteed && (f.category == DreamLootCategory.Weapon || f.category == DreamLootCategory.Equipment) && f.tier == content.technology)
                    || floor == 1 && content.encounter?.kind != DreamEncounterKind.Campfire
                    || (content.encounter == null ? -1 : (int)content.encounter.kind + 1) != plan)
                    throw new Exception("New floor invariant seed=" + seed + " floor=" + floor);
                draws += DreamPopulationPlanner.LootPoints(layout, independent, content.encounter?.room ?? -1).Count - content.finds.Count(f => f.guaranteed);
                filled += content.finds.Count(f => !f.guaranteed);
                if (content.finds.Count > 4) moreThanFour++;
                if (seed % 100 == 0)
                {
                    if (DreamCodec.Encode(DreamAuthoredContent.Generate(layout, independent)) != DreamCodec.Encode(content)
                        || DreamCodec.Encode(DreamCodec.Copy(content)) != DreamCodec.Encode(content)) throw new Exception("Content rerolled");
                    catalog.markerFillChance = 0;
                    var empty = DreamAuthoredContent.Generate(layout, independent);
                    if (empty.finds.Any(f => !f.guaranteed)) throw new Exception("Zero fill added random loot");
                    catalog.markerFillChance = 1;
                    var full = DreamAuthoredContent.Generate(layout, independent);
                    if (full.finds.Count != DreamPopulationPlanner.LootPoints(layout, independent, full.encounter?.room ?? -1).Count)
                        throw new Exception("Full fill skipped an eligible marker");
                    catalog.markerFillChance = chance;
                }
            }
            check(moreThanFour > 0 && Math.Abs(filled - draws * chance) < 6 * Math.Sqrt(draws * chance * (1 - chance)),
                "1000 authored floors, tiers 1–5: all guarantees/encounter plans/collisions valid; independent marker fill=" + filled + "/" + draws + "; >4 finds=" + moreThanFour);
            catalog.nextTierBaseChance = rare; catalog.nextTierStepChance = step;
            for (int seed = 0; seed < 100; seed++)
            {
                int floor = seed % 4 * 10 + 9;
                var layout = DreamFloorPlanner.Generate(seed, floor);
                var content = DreamLootPlanner.Generate(layout);
                DreamFloorContent.Validate(content, layout);
                rareFinds += content.finds.Count(f => f.nextTier);
                if (content.finds.Count(f => f.nextTier) > 1 || content.finds.Any(f => f.nextTier && f.guaranteed)) throw new Exception("Rare find consumed guarantee");
            }
            check(rareFinds > 0, "Installed marker catalog: separate next-tier roll preserves guarantees, unique markers and enemy capacity; rare finds=" + rareFinds);
        }
        finally { catalog.markerFillChance = chance; catalog.nextTierBaseChance = rare; catalog.nextTierStepChance = step; }
        var sample = DreamFloorPlanner.Generate(7, 1);
        var missing = DreamSpawnPointCatalog.Load(markers.Json());
        foreach (var room in missing.rooms) room.markers.RemoveAll(m => m.Allows(DreamMarkerType.Merchant) || m.Allows(DreamMarkerType.Craftsman));
        check(!DreamPopulationPlanner.Plan(DreamCodec.Copy(sample), missing), "Required NPC without markers rejects the layout instead of dropping the encounter");
    }

    private static void Protocol(Action<bool, string> check)
    {
        var layout = DreamFloorPlanner.Generate(1, 2);
        var content = DreamLootPlanner.Generate(layout);
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), player = 1, world = 1, slot = 0, seed = layout.seed, floor = 2,
            layout = layout, content = content, state = DreamRunState.Active };
        var request = Guid.NewGuid().ToString("N");
        var candidate = DreamCodec.Copy(run);
        candidate.content.finds[0].taken = true; candidate.content.operations.Add(request); candidate.content.sequence++; candidate.content.lastOperation = request;
        check(DreamContentTransactions.Admit(candidate, 2, 0, 1, request) == DreamContentAdmission.Replay
            && DreamContentTransactions.Admit(candidate, 2, 0, 1, Guid.NewGuid().ToString("N")) == DreamContentAdmission.Reject,
            "Sale/pickup/upgrade share a durable idempotent operation ledger and reject stale competing requests");
        string path = Path.Combine(Path.GetTempPath(), "dream-balance-" + Guid.NewGuid().ToString("N"));
        try
        {
            DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun);
            try { DreamCodec.AtomicWrite(path, candidate, _ => throw new IOException("Injected persistence failure")); }
            catch (IOException) { }
            var saved = DreamCodec.Decode<DreamRun>(File.ReadAllText(path));
            check(!saved.content.finds[0].taken && saved.content.sequence == 0, "Failed persistence leaves the find and previous inventory checkpoint untouched");
        }
        finally { foreach (var file in new[] { path, path + ".tmp", path + ".bak" }) if (File.Exists(file)) File.Delete(file); }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamContentTransactions).Assembly.Location);
        var types = mod.MainModule.Types;
        var duplicate = types.Single(t => t.Name == "DreamContentTransactions").Methods.Single(m => m.Name == "Duplicate");
        check(duplicate.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "GetAllItems"),
            "Duplicate lookup includes the complete native inventory and equipped items");
        var interact = types.Single(t => t.Name == "DreamFindInteraction").Methods.Single(m => m.Name == "Interact");
        check(interact.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Count(m => m.Name == "GetKey") == 2
            && interact.Body.Instructions.Any(i => i.Operand as string == "sell"), "Shipped interaction checks both Shift keys and routes sales to the server");
        var apply = types.Single(t => t.Name == "DreamContentTransactions").Methods.Single(m => m.Name == "Apply");
        var calls = apply.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.Name == "Duplicate") && calls.Any(m => m.Name == "CanUpgrade") && calls.Any(m => m.Name == "Reward")
            && calls.Any(m => m.Name == "SaveInventory"), "Server operation resolves duplicates and sales in the detached inventory before saving find consumption");
    }
}
