using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamEconomyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        int merchants = 0, craftsmen = 0, merchantFloors = 0, craftsmanFloors = 0;
        DreamFloorLayout example = null; DreamFloorContent stock = null;
        for (int seed = 0; seed < 1000; seed++)
        {
            int floor = seed % 20 + 1; var layout = DreamFloorPlanner.Generate(seed, floor);
            bool Eligible(DreamMarkerType kind) => DreamSpawnPointCatalog.Current.Points(layout,kind).Any(p=>floor!=1
                || DreamSpawnPointCatalog.Current.Points(layout,DreamMarkerType.Loot).Where(l=>l.room!=p.room
                    && !l.position.Equals(layout.next) && !l.position.Equals(layout.wake)).Select(l=>l.position).Distinct().Count()>=2);
            if(Eligible(DreamMarkerType.Merchant))merchantFloors++;
            if(Eligible(DreamMarkerType.Craftsman))craftsmanFloors++;
            var content = DreamLootPlanner.Generate(layout); var npc = content.encounter;
            check(DreamCodec.Encode(content) == DreamCodec.Encode(DreamLootPlanner.Generate(layout)), "Encounter seed " + seed + " is deterministic");
            if (npc == null) continue;
            if (npc.kind == DreamEncounterKind.Craftsman)
            { craftsmen++; check(npc.offers.Count == 0, "Craftsman has no merchant stock: " + seed); continue; }
            merchants++;
            check(npc.offers.Count >= 3 && npc.offers.Count <= 5
                && npc.offers.All(o => o.tier <= DreamLootCatalog.Current.Tier(floor).level && o.price > 0)
                && npc.offers.Select(o => o.prefab).Distinct().Count() == npc.offers.Count,
                "Encounter seed " + seed + " has bounded unique tier-appropriate stock");
            if (stock == null) { example = layout; stock = content; }
        }
        check(merchantFloors>0 && Math.Abs(merchants/(double)merchantFloors-DreamLootCatalog.Current.merchantChance)<.07,
            "Merchant roll retains its configured probability on floors with eligible authored markers");
        check(craftsmanFloors>0 && Math.Abs(craftsmen/(double)craftsmanFloors-DreamLootCatalog.Current.craftsmanChance)<.07 && merchants+craftsmen<450,
            "Craftsman roll retains its configured probability on eligible floors with at most one encounter");
        stock.encounter.offers[0].sold = true;
        var saved = DreamCodec.Copy(stock);
        check(saved.encounter.offers[0].sold && !saved.encounter.offers[1].sold
            && DreamCodec.Encode(saved.encounter.offers) == DreamCodec.Encode(stock.encounter.offers),
            "Reconnect preserves exact limited stock, price and sold status");
        saved.encounter.offers[0].price = 0;
        try { DreamFloorContent.Validate(saved, example); throw new Exception("Free forged offer accepted"); }
        catch (InvalidDataException) { check(true, "Invalid merchant offer cannot enter the journal"); }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamContentTransactions).Assembly.Location);
        var transactions = mod.MainModule.Types.Single(t => t.Name == "DreamContentTransactions");
        var pay = transactions.Methods.Single(m => m.Name == "Pay");
        var calls = pay.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(calls, m => m.Name == "Coins") < Array.FindIndex(calls, m => m.Name == "RemoveItem"),
            "Payment checks coin balance before native removal");
        var apply = transactions.Methods.Single(m => m.Name == "Apply");
        calls = apply.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        int grantIndex = Array.FindIndex(calls, m => m.Name == "Grant");
        check(grantIndex >= 0 && Array.FindIndex(calls, grantIndex, m => m.Name == "Pay") > grantIndex,
            "Purchase grants only to a detached inventory after capacity validation and before payment");
        var grant = transactions.Methods.Single(m => m.Name == "Grant");
        calls = grant.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(calls, m => m.Name == "CanAddItem") < Array.FindIndex(calls, m => m.Name == "AddItem"),
            "Purchase uses native inventory capacity check before adding items");
        var manager = mod.MainModule.Types.Single(t => t.Name == "DreamRunManager");
        check(manager.Methods.Single(m => m.Name == "Checkpoint").Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "contentPending"),
            "Pending server operation blocks stale client checkpoint capture");
        var visual = mod.MainModule.Types.Single(t => t.Name == "DreamContentVisual");
        check(!visual.Methods.Concat(visual.NestedTypes.SelectMany(t => t.Methods)).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Instantiate"),
            "NPC rendering never instantiates native trader scripts, AI or sounds");
        DreamLootChecks.Run(check);
    }
}
