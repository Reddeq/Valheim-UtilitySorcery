using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamGameplayRestrictionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (bool local in new[] { false, true })
            for (int state = 0; state < 8; state++)
                check(DreamGameplayRestrictionRules.Active(local, (state & 1) != 0, (state & 2) != 0, (state & 4) != 0)
                    == (local && state != 0), "Restrictions require the local dream context or its transition: " + local + "/" + state);

        var lifecycle = new[] {
            ("ordinary", false, false, false, false), ("entry protection", false, false, true, true),
            ("installing", false, true, true, true), ("dream", true, false, false, true),
            ("next floor", true, false, true, true), ("restoring", false, true, true, true),
            ("return after inventory restore", false, false, true, true), ("ordinary return", false, false, false, false),
            ("resume installation", false, true, false, true), ("disconnected", false, false, false, false)
        };
        foreach (var step in lifecycle)
            check(DreamGameplayRestrictionRules.Active(true, step.Item2, step.Item3, step.Item4) == step.Item5,
                "No restriction gap or retained restriction at lifecycle stage: " + step.Item1);
        check(DreamGameplayRestrictionRules.ReturnMode(Minimap.MapMode.None) == Minimap.MapMode.None,
            "Previously disabled map is never explicitly enabled on return");
        check(DreamGameplayRestrictionRules.ReturnMode(Minimap.MapMode.Small) == Minimap.MapMode.Small
            && DreamGameplayRestrictionRules.ReturnMode(Minimap.MapMode.Large) == Minimap.MapMode.Small,
            "Ordinary minimap returns and an already open fullscreen map stays closed");
        check(DreamGameplayRestrictionRules.MayUpdateMap(true, false) && !DreamGameplayRestrictionRules.MayUpdateMap(true, true)
            && DreamGameplayRestrictionRules.MayUpdateMap(false, false) && DreamGameplayRestrictionRules.MayUpdateMap(false, true),
            "Recreated HUD can load saved map data during a dream; ordinary map updates remain unchanged");
        check(DreamGameplayRestrictionRules.InventoryGroup(0, 4, false, true) == 0
            && DreamGameplayRestrictionRules.InventoryGroup(1, 4, false, true) == 1
            && DreamGameplayRestrictionRules.InventoryGroup(2, 4, false, true) == 2,
            "Gamepad retains container, inventory and character-info groups");
        check(DreamGameplayRestrictionRules.InventoryGroup(3, 4, false, true) == 1
            && DreamGameplayRestrictionRules.InventoryGroup(-1, 4, true, true) == 1
            && DreamGameplayRestrictionRules.InventoryGroup(0, 4, true, false) == 1,
            "Direct and wrapped gamepad focus cannot enter the hidden recipe group");
        check(DreamGameplayRestrictionRules.InventoryGroup(4, 4, true, false) == 1
            && DreamGameplayRestrictionRules.InventoryGroup(4, 4, true, true) == 0,
            "Second native normalization cannot wrap focus back to recipes when no container is open");

        using var game = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var gui = game.MainModule.Types.Single(t => t.Name == "InventoryGui");
        var map = game.MainModule.Types.Single(t => t.Name == "Minimap");
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        foreach (var name in new[] { "OnCraftPressed", "OnRepairPressed", "RepairOneItem" })
            check(gui.Methods.Count(m => m.Name == name && m.ReturnType.FullName == "System.Void" && m.Parameters.Count == 0) == 1,
                "Installed native action hook has its audited signature: " + name);
        var craft = gui.Methods.Single(m => m.Name == "DoCrafting");
        check(craft.Parameters.Count == 1 && craft.Parameters[0].Name == "player" && craft.Parameters[0].ParameterType.Name == "Player"
            && Calls(gui.Methods.Single(m => m.Name == "UpdateRecipe")).Any(m => m.Name == "DoCrafting"),
            "Native timed recipe completion reaches the player-scoped crafting execution guard");
        check(Calls(craft).Any(m => m.Name == "RemoveItem") && Calls(craft).Any(m => m.Name == "AddItem")
            && craft.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_quality"),
            "Audited crafting execution covers resource spending, item creation and quality upgrades");
        check(gui.Methods.Single(m => m.Name == "RepairOneItem").Body.Instructions
            .Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Stfld && i.Operand is FieldReference f && f.Name == "m_durability"),
            "Repair guard protects the native durability mutation itself");
        check(Calls(map.Methods.Single(m => m.Name == "Update")).Any(m => m.Name == "UpdateExplore")
            && Calls(map.Methods.Single(m => m.Name == "Update")).Any(m => m.Name == "SetMapMode"),
            "Audited native map update owns both input and dream-region exploration");
        var mapCalls = Calls(map.Methods.Single(m => m.Name == "Update"));
        check(Array.FindIndex(mapCalls, m => m.Name == "LoadMapData") < Array.FindIndex(mapCalls, m => m.Name == "UpdateExplore")
            && map.Fields.Any(f => f.Name == "m_hasGenerated" && f.FieldType.FullName == "System.Boolean")
            && map.Methods.Single(m => m.Name == "UpdateExplore").Parameters.Any(p => p.Name == "player" && p.ParameterType.Name == "Player"),
            "Installed native initialization loads saved exploration before the separately guarded exploration tick");
        check(map.Fields.Single(f => f.Name == "m_mode").IsPublic
            && new[] { "m_smallRoot", "m_largeRoot" }.All(n => map.Fields.Any(f => f.Name == n && f.IsPublic && f.FieldType.Name == "GameObject")),
            "Map presentation uses real public local UI fields");
        check(map.Methods.Single(m => m.Name == "IsOpen").Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_hiddenFrames")
            && map.Fields.Any(f => f.Name == "m_shownFrames" && f.FieldType.FullName == "System.Int32"),
            "Installed IsOpen includes the close debounce that must finish when map updates are paused");
        foreach (var name in new[] { "m_craftTimer", "m_multiCrafting", "m_touchMultiCrafting", "m_currentlyHoldingOnCraftButton", "m_activeGroup", "m_inventoryGroupCycling" })
            check(gui.Fields.Any(f => f.Name == name), "Installed native cancellation/focus field exists: " + name);

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamGameplayRestrictionRules).Assembly.Location);
        check(!mod.MainModule.Types.Any(t => t.Name == "DreamItemDurability"),
            "Dreams no longer patches native weapon, shield, armor or tool durability writes");
        var wearConfig = new ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisConfig(
            new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false));
        var equipment = new ItemDrop.ItemData { m_quality = 1, m_stack = 1, m_durability = 50,
            m_shared = new ItemDrop.ItemData.SharedData { m_useDurability = true, m_maxDurability = 100 } };
        var dreamEquipment = equipment.Clone();
        dreamEquipment.m_customData[DreamItemBoundary.ItemTag] = Guid.NewGuid().ToString("N");
        ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisItemImpact.Apply(equipment, 100, wearConfig);
        ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisItemImpact.Apply(dreamEquipment, 100, wearConfig);
        check(dreamEquipment.m_durability == equipment.m_durability && dreamEquipment.m_durability < 50,
            "Telekinesis spends the same equipment durability inside and outside Dreams");
        dreamEquipment.m_durability = 1; dreamEquipment.m_shared.m_destroyBroken = true;
        check(ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisItemImpact.Apply(dreamEquipment, 100, wearConfig)
            && dreamEquipment.m_durability == 0, "Dream equipment can break under the normal telekinesis rules");
        var restrictions = mod.MainModule.Types.Single(t => t.Name == "DreamGameplayRestrictions");
        foreach (var name in new[] { "CraftExecution", "CraftAndRepairInput", "MapExploration" })
            check(Calls(restrictions.NestedTypes.Single(t => t.Name == name).Methods.Single(m => m.Name == "Prefix"))
                .Any(m => m.DeclaringType.Name == restrictions.Name && (m.Name == "ActiveFor" || m.Name == "get_Active")),
                "Shipped native operation guard checks the current local dream context: " + name);
        var mapUpdate = restrictions.NestedTypes.Single(t => t.Name == "MapUpdate").Methods.Single(m => m.Name == "Prefix");
        check(mapUpdate.Parameters.Any(p => p.Name == "___m_hasGenerated") && Calls(mapUpdate).Any(m => m.Name == "MayUpdateMap"),
            "Shipped map update guard preserves native initialization after HUD recreation");
        var active = restrictions.Methods.Single(m => m.Name == "ActiveFor");
        check(Calls(active).Any(m => m.Name == "IsDreamInventory") && Calls(active).Any(m => m.Name == "get_Switching")
            && active.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "Protected"),
            "Runtime predicate uses existing inventory, switching and protected-transition state");
        check(new[] { "HiddenMapFrames", "ShownMapFrames" }.All(name => restrictions.Methods.Single(m => m.Name == "RefreshMap")
            .Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == name)),
            "Shipped map restriction clears native fullscreen debounce so inventory input stays available");
        var character = mod.MainModule.Types.Single(t => t.Name == "DreamCharacterContext");
        var teleport = mod.MainModule.Types.Single(t => t.Name == "DreamTeleportService");
        foreach (var pair in new[] { (character, "Enter"), (character, "Restore"), (character, "ForgetDestroyed"), (teleport, "Protect"), (teleport, "Release") })
            check(Calls(pair.Item1.Methods.Single(m => m.Name == pair.Item2))
                .Any(m => m.DeclaringType.Name == restrictions.Name && m.Name == "Refresh"),
                "Synchronous presentation refresh covers lifecycle boundary: " + pair.Item1.Name + "." + pair.Item2);
        var allMethods = restrictions.Methods.Concat(restrictions.NestedTypes.SelectMany(t => t.Methods)).Where(m => m.HasBody).ToArray();
        check(!allMethods.SelectMany(Calls).Any(m => m.DeclaringType.Name == "Inventory" || m.DeclaringType.Name == "Humanoid"
            || m.DeclaringType.Name == "Player" && m.Name != "op_Equality"),
            "Restriction component never intercepts inventory mutations, equipment, loot or consumption");
        check(!allMethods.SelectMany(m => m.Body.Instructions).Any(i => i.Operand is FieldReference f
            && (f.Name == "m_noMap" || f.Name == "m_explored" || f.Name == "m_pins")),
            "Restriction component never writes world modifiers, exploration or saved pins");
        var ui = restrictions.Methods.Single(m => m.Name == "RefreshInventory");
        check(!Calls(ui).Any(m => m.Name == "Hide" && m.DeclaringType.Name == "InventoryGui")
            && !ui.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_playerGrid"),
            "Presentation refresh preserves the open inventory and its item grid");
        foreach (var name in new[] { "DreamContentTransactions", "DreamUpgradeRules", "DreamEncounterUI" })
            check(!mod.MainModule.Types.Single(t => t.Name == name).Methods.Where(m => m.HasBody).SelectMany(Calls)
                .Any(m => m.DeclaringType.Name == restrictions.Name), "Dreams economy retains its independent operations: " + name);
    }
}
