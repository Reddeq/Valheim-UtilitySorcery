using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamWorldMerchantChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var nativeInput = typeof(Player).GetMethod("TakeInput", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var customInput = typeof(Jotunn.Managers.GUIManager).GetMethod("IsInputBlocked", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        check(Delegate.CreateDelegate(typeof(Func<Player, bool>), nativeInput) != null
            && Delegate.CreateDelegate(typeof(Func<bool>), customInput) != null,
            "Installed native and custom GUI read-only input gates bind without consuming a button");
        check(DreamFloorPlanner.AuthoredGeneratorVersion == DreamEncounter.WorldMerchantGenerator,
            "Only newly authored floors adopt the world-merchant generation revision");
        foreach (var tier in DreamLootCatalog.Current.tiers)
        {
            var stock = DreamEncounter.Stock(tier, new DreamRandom(195), 17);
            check(stock.Count == Math.Min(9, tier.items.Count(i => !i.disabled))
                && stock.Select(o => o.prefab).Distinct().Count() == stock.Count && stock.Select(o => o.id).Distinct().Count() == stock.Count,
                "New merchant has up to nine distinct available items in tier " + tier.level);
            check(stock.All(o => o.tier == tier.level && !o.sold && o.price == tier.level
                * (tier.items.Single(i => i.prefab == o.prefab).Category == DreamLootCategory.Food ? 6 : 18)),
                "Stock retains technology, price and unsold rules for tier " + tier.level);
            check(stock.Take(3).Select(o => tier.items.Single(i => i.prefab == o.prefab).Category)
                .SequenceEqual(new[] { DreamLootCategory.Food, DreamLootCategory.Weapon, DreamLootCategory.Equipment }),
                "The first three offers still cover food, weapons and equipment");
            foreach (int version in new[] { 13, 14, 15, 16 })
            {
                var old = DreamEncounter.Stock(tier, new DreamRandom(195), version);
                var replay = DreamEncounter.Stock(tier, new DreamRandom(195), version);
                check(old.Count >= 3 && old.Count <= 5 && DreamCodec.Encode(old) == DreamCodec.Encode(replay),
                    "Historical generator " + version + " keeps deterministic limited stock in tier " + tier.level);
            }
        }
        foreach (int count in new[] { 1, 2, 5, 8 })
        {
            var small = new DreamLootTier { level = 1, items = Enumerable.Range(0, count).Select(i => new DreamLootItem {
                prefab = "fixture-" + i, category = "Food", weight = 1, minimum = 1, maximum = 2 }).ToList() };
            var offers = DreamEncounter.Stock(small, new DreamRandom(1), 17);
            check(offers.Count == count && offers.Select(o => o.prefab).Distinct().Count() == count,
                "A small filtered stock leaves empty cells rather than inventing duplicates: " + count);
        }
        var historical = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v10");
        var before = DreamCodec.Encode(historical.content.encounter);
        DreamRunRules.RecoverAfterRestart(historical); DreamContentPlacement.Resolve(historical);
        check(DreamCodec.Encode(historical.content.encounter) == before,
            "Loading a real historical merchant preserves exact offers, prices and sold flags");
        foreach (int seed in new[] { 1, 195, -1 })
        {
            var layout = DreamFloorPlanner.GenerateAuthored(seed, 2, DreamSpawnPointCatalog.Current, (int)DreamEncounterKind.Merchant + 1);
            var content = DreamLootPlanner.Generate(layout); DreamFloorContent.Validate(content, layout);
            check(layout.generator == 17 && content.encounter.kind == DreamEncounterKind.Merchant && content.encounter.offers.Count == 9,
                "Full current generation produces a valid nine-item merchant: seed=" + seed);
        }
        for (int count = 1; count <= 9; count++)
        {
            var npc = DreamCodec.Copy(historical.content.encounter);
            npc.offers = Enumerable.Range(0, count).Select(i => new DreamOffer { id = "offer-" + i, prefab = "Club", amount = 1, price = 18, tier = 1 }).ToList();
            DreamEncounter.Validate(npc, historical.layout, true, 1);
            check(true, "Merchant validation accepts " + count + " correct offers without changing historical layout");
        }
        foreach (int count in new[] { 0, 10 })
        {
            var npc = DreamCodec.Copy(historical.content.encounter);
            npc.offers = Enumerable.Range(0, count).Select(i => new DreamOffer { id = "offer-" + i, prefab = "Club", amount = 1, price = 18, tier = 1 }).ToList();
            try { DreamEncounter.Validate(npc, historical.layout, true, 1); throw new Exception("Invalid stock count accepted"); }
            catch (InvalidDataException) { check(true, "Merchant stock count remains bounded: " + count); }
        }
        foreach (bool compact in new[] { false, true }) foreach (int side in new[] { -1, 1 })
        {
            var cells = Enumerable.Range(0, 9).Select(i => DreamMerchantPresentation.Cell(i, side, compact, .6f)).ToArray();
            check(cells.Distinct().Count() == 9 && cells.All(p => p.x * side - DreamMerchantPresentation.Size(compact) / 2 > .6f),
                "Grid sits alongside the measured NPC body rather than inside its silhouette");
            float distance = DreamMerchantPresentation.Spacing(compact);
            check(Math.Abs(Math.Abs(cells[1].x - cells[0].x) - distance) < .00001f
                && Math.Abs(cells[0].y - cells[3].y - distance) < .00001f
                && distance > DreamMerchantPresentation.HitRadius * 2
                && distance > DreamMerchantPresentation.Size(compact) + .11f + .06f,
                "Three-by-three cell spacing leaves separate stationary hit targets and room for hover/bob");
        }
        check(Enumerable.Range(0, 9).Select(i => DreamMerchantPresentation.Bob(0, i)).Distinct().Count() == 9
            && Enumerable.Range(0, 100).All(t => Enumerable.Range(0, 9).All(i => Math.Abs(DreamMerchantPresentation.Bob(t / 10d, i)) <= .05501f)),
            "All nine items have distinct bob phases with bounded motion");
        check(Math.Abs(DreamMerchantPresentation.Angle(2, 0) - DreamMerchantPresentation.Angle(1, 0) - 14) < .001f
            && DreamMerchantPresentation.Fade(-1) == 0 && DreamMerchantPresentation.Fade(.25f) == 1,
            "Rotation is slow and receipt disappearance has a finite local duration");

        var state = new DreamMerchantOfferState();
        check(state.Begin() && !state.Begin() && !state.CanInteract, "Pending purchase blocks repeated E before any server response");
        state.Publish(true);
        check(!state.CanInteract && !state.Confirmed && !state.HideQuietly,
            "Published sold before the RPC reply disables targeting while retaining the pending visual");
        check(state.Confirm() && !state.Confirm() && !state.Awaiting && state.Sold,
            "A receipt starts success feedback once, including after sold publication");
        state.Publish(false); state.Release(true);
        check(!state.CanInteract && state.Sold, "A stale unsold publication cannot revive a confirmed purchase");
        var loaded = new DreamMerchantOfferState(); loaded.Publish(true);
        check(loaded.HideQuietly && !loaded.Confirmed, "Reloaded or remotely sold stock hides without a local success cue");
        var denied = new DreamMerchantOfferState(); denied.Begin(); denied.Publish(false); denied.Release(true);
        check(denied.CanInteract && !denied.Sold && !denied.Confirmed, "A denied request leaves its item available without success feedback");

        var run = new DreamRun { id = "run", floor = 2, revision = 3, content = new DreamFloorContent {
            encounter = new DreamEncounter { kind = DreamEncounterKind.Merchant, offers = new List<DreamOffer> {
                new DreamOffer { id = "offer-0", prefab = "Club", amount = 1, price = 18, tier = 1 } } } } };
        var accepted = DreamCodec.Copy(run); const string request = "receipt";
        accepted.content.operations.Add(request); accepted.content.encounter.offers[0].sold = true;
        check(DreamMerchantPresentation.Receipt(run, accepted, request, "offer-0"), "Only the matching accepted purchase authorizes local feedback");
        foreach (string change in new[] { "run", "floor", "revision", "price", "prefab", "quantity", "unsold", "receipt" })
        {
            var wrong = DreamCodec.Copy(accepted);
            switch (change)
            {
                case "run": wrong.id = "another"; break;
                case "floor": wrong.floor++; break;
                case "revision": wrong.revision++; break;
                case "price": wrong.content.encounter.offers[0].price++; break;
                case "prefab": wrong.content.encounter.offers[0].prefab = "ShieldWood"; break;
                case "quantity": wrong.content.encounter.offers[0].amount++; break;
                case "unsold": wrong.content.encounter.offers[0].sold = false; break;
                case "receipt": wrong.content.operations.Clear(); break;
            }
            check(!DreamMerchantPresentation.Receipt(run, wrong, request, "offer-0"), "Mismatched purchase cannot produce a success cue: " + change);
        }
        var oldNpc = run.content.encounter; var newNpc = DreamCodec.Copy(accepted.content.encounter);
        check(DreamMerchantPresentation.SameEncounter(oldNpc, newNpc) && DreamMerchantPresentation.SameOffer(oldNpc.offers[0], newNpc.offers[0]),
            "Sold updates reuse the same NPC and item identity rather than rebuilding the display");
        run.content.operations.Add(request);
        check(!DreamMerchantPresentation.Receipt(run, accepted, request, "offer-0"), "Replayed receipts cannot repeat purchase feedback");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamMerchantPresentation).Assembly.Location);
        MethodReference[] Calls(MethodDefinition m) => m.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var presentation = mod.MainModule.Types.Where(t => new[] { "DreamMerchantDisplay", "DreamMerchantOffer", "DreamMerchantItemVisual" }.Contains(t.Name)).ToArray();
        var calls = presentation.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(!calls.Any(m => m.Name == "Instantiate" || m.Name == "InvokeRoutedRPC"
            || m.Name == ".ctor" && m.DeclaringType.Name == "Inventory"
            || m.Name == "AddComponent" && m is GenericInstanceMethod generic
                && generic.GenericArguments.Any(argument => new[] { "ItemDrop", "ZNetView", "Rigidbody", "Character", "Animator", "Light" }.Contains(argument.Name))),
            "Display construction creates no native items, actors, inventories, lights or network entities/RPCs");
        var offerType = presentation.Single(t => t.Name == "DreamMerchantOffer");
        check(!offerType.Methods.Single(m => m.Name == "LateUpdate").Body.Instructions.Select(i => i.Operand)
            .OfType<FieldReference>().Any(f => f.Name == "target"), "Frame animation cannot move the fixed targeting collider");
        check(Calls(offerType.Methods.Single(m => m.Name == "Interact")).Any(m => m.DeclaringType.Name == "DreamRunManager" && m.Name == "UseContent"),
            "World-space interaction uses the existing buy transaction");
        var visual = presentation.Single(t => t.Name == "DreamMerchantItemVisual").Methods.Single(m => m.Name == "Create");
        check(visual.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "Project"
            && i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0) && Calls(visual).Any(m => m.Name == "Fit"),
            "Offer models use the existing projection/fit path with enemy/item animator copying disabled");
        var merchant = mod.MainModule.Types.Single(t => t.Name == "DreamMerchant");
        var interaction = mod.MainModule.Types.Single(t => t.Name == "DreamEncounterInteraction");
        check(!Calls(merchant.Methods.Single(m => m.Name == "Interact")).Any(m => m.Name == "Open")
            && Calls(interaction.Methods.Single(m => m.Name == "Interact")).Any(m => m.DeclaringType.Name == "DreamEncounterUI" && m.Name == "Open")
            && !mod.MainModule.Types.Single(t => t.Name == "DreamCraftsman").Methods.Any(m => m.Name == "Interact"),
            "Merchant bypasses the old window while the craftsman retains his original interaction/UI path");
        check(Calls(presentation.Single(t => t.Name == "DreamMerchantDisplay").Methods.Single(m => m.Name == "OnDisable"))
            .Any(m => m.Name == "Remove"), "Unloading a room removes its receipt listener/registry entry");
        check(!Calls(presentation.Single(t => t.Name == "DreamMerchantDisplay").Methods.Single(m => m.Name == "Context"))
            .Any(m => m.DeclaringType.Name == "SorceryInput" || m.DeclaringType.Name == "InputManager"),
            "Hover availability does not consume input or depend on an awakened sorcery controller");
    }
}
