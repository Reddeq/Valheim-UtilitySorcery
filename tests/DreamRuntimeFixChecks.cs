using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamRuntimeFixChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var occupied = new HashSet<(int x, int y)>();
        var first = DreamInventoryPlacement.FindFree(8, 4, (x, y) => occupied.Contains((x, y)));
        check(first.x == 0 && first.y == 0, "Detached loot starts in the visible grid instead of AzuEPI's bottom backing row");
        check(DreamInventoryPlacement.FindFree(8, 4, (x, y) => false, false).y == 3,
            "Food and armor retain native bottom-first ordering inside the ordinary visible rows");
        for (int y = 0; y < 4; y++) for (int x = 0; x < 8; x++) occupied.Add((x, y));
        var full = DreamInventoryPlacement.FindFree(8, 4, (x, y) => occupied.Contains((x, y)));
        check(full.x == -1 && full.y == -1, "Full ordinary rows cannot spill loot into empty hidden/equipment rows");
        occupied.Remove((6, 2)); occupied.Add((0, 5));
        var free = DreamInventoryPlacement.FindFree(8, 4, (x, y) => occupied.Contains((x, y)));
        check(free.x == 6 && free.y == 2, "Reserved-row items do not consume free ordinary cells");
        var inventory = new Inventory("Dream placement regression", null, 8, 6);
        var vanillaFind = typeof(Inventory).GetMethod("FindEmptySlot", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(bool) }, null);
        check(((Vector2i)vanillaFind.Invoke(inventory, new object[] { false })).y == 5,
            "Real vanilla bottom-first placement reproduces the hidden backing-row position");
        var jerky = new ItemDrop.ItemData { m_gridPos = new Vector2i(4, 5), m_stack = 3 };
        var pants = new ItemDrop.ItemData { m_gridPos = new Vector2i(5, 5), m_stack = 1 };
        var equipped = new ItemDrop.ItemData { m_gridPos = new Vector2i(0, 4), m_equipped = true };
        inventory.GetAllItems().AddRange(new[] { jerky, pants, equipped });
        DreamInventoryPlacement.RecoverHidden(inventory, 4, item => ReferenceEquals(item, equipped));
        check(jerky.m_gridPos.y < 4 && pants.m_gridPos.y < 4 && inventory.NrOfItems() == 3 && jerky.m_stack == 3,
            "Existing hidden food and pants return to ordinary cells without removing or duplicating their stacks");
        check(equipped.m_gridPos.x == 0 && equipped.m_gridPos.y == 4 && equipped.m_equipped,
            "Valid equipment/quick-slot backing cells retain their item references and equipped state");
        DreamItemBoundary.Bind(inventory, Guid.NewGuid().ToString("N"), 4);
        var interceptor = typeof(DreamItemBoundary).GetNestedType("OrdinaryLootCells", BindingFlags.NonPublic)
            .GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
        object[] arguments = { inventory, default(Vector2i), false };
        check(!(bool)interceptor.Invoke(null, arguments) && ((Vector2i)arguments[1]).y < 4,
            "The production FindEmptySlot interceptor constrains actual detached transaction inventories");
        for (int y = 0; y < 4; y++) for (int x = 0; x < 8; x++)
            if (inventory.GetItemAt(x, y) == null) inventory.GetAllItems().Add(new ItemDrop.ItemData { m_gridPos = new Vector2i(x, y) });
        arguments[1] = default(Vector2i);
        check(!(bool)interceptor.Invoke(null, arguments) && ((Vector2i)arguments[1]).x == -1,
            "The actual interceptor reports full ordinary rows even when native backing rows remain empty");
        inventory.GetAllItems().Add(new ItemDrop.ItemData { m_gridPos = new Vector2i(6, 5) });
        int beforeCount = inventory.NrOfItems();
        try { DreamInventoryPlacement.RecoverHidden(inventory, 4, item => ReferenceEquals(item, equipped)); throw new Exception("Hidden item silently discarded"); }
        catch (InvalidOperationException) { check(inventory.NrOfItems() == beforeCount, "Recovery with no visible space fails without deleting the hidden item"); }
        var granted = new Inventory("Native unknown-item placement", null, 8, 6);
        var grantedRun = Guid.NewGuid().ToString("N");
        DreamItemBoundary.Bind(granted, grantedRun, 4);
        var food = new ItemDrop.ItemData { m_stack = 3, m_quality = 1, m_shared = new ItemDrop.ItemData.SharedData {
            m_name = "$item_boarjerky", m_itemType = ItemDrop.ItemData.ItemType.Consumable, m_maxStackSize = 20 } };
        var legs = new ItemDrop.ItemData { m_stack = 1, m_quality = 1, m_shared = new ItemDrop.ItemData.SharedData {
            m_name = "$item_legs_rags", m_itemType = ItemDrop.ItemData.ItemType.Legs, m_maxStackSize = 1 } };
        foreach (var item in new[] { food, legs })
        {
            DreamItemProvenance.Establish(item, grantedRun, "verified-native-factory");
            object[] placement = { granted, default(Vector2i), false }; interceptor.Invoke(null, placement);
            check(DreamItemBoundary.Admit(grantedRun, item) && granted.AddItem(item, (Vector2i)placement[1]) && item.m_gridPos.y < 4 && granted.ContainsItem(item),
                "Real native inventory accepts the item into ordinary cells without any known-item prerequisite: " + item.m_shared.m_name);
        }
        var moreFood = food.Clone(); moreFood.m_stack = 2;
        DreamItemProvenance.Copy(food, moreFood);
        check(DreamItemBoundary.Admit(grantedRun, moreFood) && granted.AddItem(moreFood) && food.m_stack == 5 && granted.NrOfItems() == 2,
            "Native stacking retains the acquired food instead of adding hidden duplicate stacks");
        var state = new DreamCharacterState { inventory = "AQID", inventoryWidth = 8, inventoryHeight = 6, inventoryLootRows = 4,
            health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 };
        DreamCharacterContext.Validate(state);
        check(DreamCodec.Copy(state).inventoryLootRows == 4, "The server receives and persists ordinary row capacity separately from physical height");
        state.inventoryLootRows = 7;
        try { DreamCharacterContext.Validate(state); throw new Exception("Invalid ordinary row count accepted"); }
        catch (FormatException) { check(true, "Ordinary row capacity cannot exceed the physical inventory"); }
        check(!DreamEnemyRuntime.EnemyPairAllowed(true, true) && DreamEnemyRuntime.EnemyPairAllowed(false, true)
            && DreamEnemyRuntime.EnemyPairAllowed(false, false) && DreamEnemyRuntime.EnemyPairAllowed(true, false),
            "Dream enemies cannot fight each other on any floor; ordinary-world and player checks continue through their existing guards");
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamInventoryPlacement).Assembly.Location);
        var context = assembly.MainModule.Types.Single(t => t.Name == "DreamCharacterContext");
        MethodReference[] Calls(MethodDefinition m) => m.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(new[] { "Enter", "InstallEconomyInventory" }.All(name => Calls(context.Methods.Single(m => m.Name == name))
            .Any(m => m.DeclaringType.Name == "DreamInventoryPlacement" && m.Name == "RecoverHidden")),
            "Both resume and confirmed pickups recover invalid hidden positions before installation");
        var runtime = assembly.MainModule.Types.Single(t => t.Name == "DreamEnemyRuntime");
        var allows = runtime.Methods.Single(m => m.Name == "Allows" && m.Parameters.Count == 4);
        check(Calls(allows).Any(m => m.Name == "EnemyPairAllowed"), "Target selection and damage share the same dream enemy-pair guard");
        var target = runtime.NestedTypes.Single(t => t.Name == "ArenaTarget");
        var targetCalls = Calls(target.Methods.Single(m => m.Name == "Postfix"));
        check(targetCalls.Any(m => m.Name == "get_ArenaPlayer") && targetCalls.Any(m => m.Name == "Alert")
            && targetCalls.Any(m => m.Name == "SetHuntPlayer"), "Native arena targeting alerts the creature and hunts the scoped player");
        check(!target.Methods.Single(m => m.Name == "Postfix").Parameters.Any(p => p.Name == "canSeeTarget"),
            "Knowing the player's position does not bypass native line-of-sight attack checks");
        var guard = assembly.MainModule.Types.Single(t => t.Name == "DreamEnemyGuard");
        var guardCalls = Calls(guard.Methods.Single(m => m.Name == "get_ArenaPlayer"));
        check(guardCalls.Any(m => m.Name == "get_Prepared") && guardCalls.Any(m => m.Name == "IsOwner")
            && guardCalls.Any(m => m.Name == "GetPlayer") && guardCalls.Any(m => m.Name == "Allows"),
            "Forced targeting requires geometry/combat readiness, native ownership and the correct live player in the instance");
        var bepinex = Environment.GetEnvironmentVariable("BEPINEX_PATH");
        var azu = bepinex == null ? null : Path.Combine(bepinex, "plugins", "Azumatt-AzuExtendedPlayerInventory", "AzuExtendedPlayerInventory.dll");
        if (azu != null && File.Exists(azu))
        {
            using var actual = AssemblyDefinition.ReadAssembly(azu);
            var layout = actual.MainModule.Types.Single(t => t.FullName == "AzuEPI.Core.InventoryHandlers.Layout");
            var api = actual.MainModule.Types.Single(t => t.FullName == "AzuEPI.API");
            check(layout.Methods.Any(m => m.Name == "NormalRows" && m.IsPublic && m.IsStatic && m.Parameters.Count == 1)
                && api.Methods.Any(m => m.Name == "TryGetSlotIndexAtGridPos" && m.IsPublic && m.Parameters.Count == 3 && m.Parameters[2].ParameterType.IsByReference)
                && api.Methods.Any(m => m.Name == "SlotValidates" && m.IsPublic && m.Parameters.Count == 2),
                "Optional AzuEPI adapter matches the installed 2.6.6 assembly without a hard dependency");
        }
        DreamPickupChecks.Run(check);
    }
}
