using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamAmmoSlotChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var inventory = new Inventory("Dream ammo cache", null, 8, 4);
        var ammo = new ItemDrop.ItemData { m_stack = 2, m_gridPos = new Vector2i(7, 3),
            m_shared = new ItemDrop.ItemData.SharedData { m_itemType = ItemDrop.ItemData.ItemType.Ammo,
                m_ammoType = "arrow", m_maxStackSize = 100, m_weight = .1f } };
        inventory.GetAllItems().Add(ammo);
        var slot = DreamCharacterContext.AmmoSlot(ammo, inventory);
        check(slot.present && slot.x == 7 && slot.y == 3, "Selected ammunition still in the inventory keeps its exact slot");
        check(!DreamCharacterContext.AmmoSlot(null, inventory).present, "No ammo selection serializes as an empty slot");
        check(inventory.RemoveItem(ammo, 1) && ammo.m_stack == 1 && DreamCharacterContext.AmmoSlot(ammo, inventory).present,
            "Consuming part of the selected stack preserves selection");
        check(inventory.RemoveItem(ammo, 1) && !inventory.ContainsItem(ammo), "Native removal consumes the final selected arrow instance");
        check(!DreamCharacterContext.AmmoSlot(ammo, inventory).present,
            "A native stale cache after the final arrow cannot abort a checkpoint");
        var replacement = ammo.Clone(); replacement.m_stack = 5;
        inventory.GetAllItems().Add(replacement);
        check(!DreamCharacterContext.AmmoSlot(ammo, inventory).present && DreamCharacterContext.AmmoSlot(replacement, inventory).present,
            "A different instance in the same cell is never mistaken for the cached ammunition");
        replacement.m_gridPos = new Vector2i(2, 1);
        slot = DreamCharacterContext.AmmoSlot(replacement, inventory);
        check(slot.present && slot.x == 2 && slot.y == 1, "Moving a surviving selected stack records its new position");
        int count = inventory.NrOfItems(); int stack = replacement.m_stack;
        var cached = ammo;
        DreamCharacterContext.AmmoSlot(cached, inventory);
        check(ReferenceEquals(cached, ammo) && count == inventory.NrOfItems() && replacement.m_stack == stack,
            "Capturing stale ammunition neither mutates the native cache nor adds/removes inventory items");
        var state = new DreamCharacterState { ammo = DreamCharacterContext.AmmoSlot(ammo, inventory) };
        check(!DreamCodec.Copy(state).ammo.present, "The absent cache round-trips through the existing save schema");
        var strict = typeof(DreamCharacterContext).GetMethod("Slot", BindingFlags.Static | BindingFlags.NonPublic);
        try { strict.Invoke(null, new object[] { ammo, inventory }); throw new Exception("Foreign hidden equipment accepted"); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException)
        { check(true, "Hidden hand/equipment references outside inventory remain rejected"); }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamCharacterContext).Assembly.Location);
        var capture = mod.MainModule.Types.Single(t => t.Name == "DreamCharacterContext").Methods.Single(m => m.Name == "Capture");
        var calls = capture.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Count(m => m.Name == "AmmoSlot") == 1 && calls.Count(m => m.Name == "Slot") == 2,
            "Production capture uses optional-cache semantics only for ammo, keeping both hidden hands strict");
    }
}
