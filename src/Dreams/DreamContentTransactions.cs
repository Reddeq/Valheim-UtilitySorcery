using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamContentTransactions
    {
        internal static bool Matches(DreamRun run, int floor, int sequence, long checkpoint)
            => run.state == DreamRunState.Active && run.content?.placed == true && run.floor == floor
                && run.content.sequence == sequence && run.content.sequence < 512 && checkpoint > run.checkpoint;
        internal static bool Near(DreamRun run, DreamPoint objectPosition, DreamPoint playerPosition)
        {
            var d = DreamFloorPlanner.Sub(DreamFloorPlanner.Add(run.region, objectPosition), playerPosition);
            return d.Finite && d.x * d.x + d.y * d.y + d.z * d.z <= 12.25f;
        }
        internal static Inventory Decode(DreamCharacterState state, string run)
        {
            var inventory = new Inventory("Dream transaction", null, state.inventoryWidth == 0 ? 8 : state.inventoryWidth,
                state.inventoryHeight == 0 ? 4 : state.inventoryHeight);
            var package = new ZPackage(Convert.FromBase64String(state.inventory));
            if (package.ReadInt() != 110) throw new FormatException("Unsupported dream inventory schema.");
            int count = package.ReadUShort(); package.SetPos(0);
            if (count > inventory.GetWidth() * inventory.GetHeight()) throw new FormatException("Dream inventory over capacity.");
            inventory.Load(package);
            if (inventory.NrOfItems() != count) throw new InvalidOperationException("Dream item prefab missing; transaction rejected.");
            var slots = new HashSet<Vector2i>();
            foreach (var item in inventory.GetAllItems())
                if (item.m_gridPos.x < 0 || item.m_gridPos.x >= inventory.GetWidth() || item.m_gridPos.y < 0 || item.m_gridPos.y >= inventory.GetHeight()
                    || !slots.Add(item.m_gridPos) || item.m_stack < 1 || item.m_stack > item.m_shared.m_maxStackSize
                    || item.m_quality < 1 || item.m_quality > item.m_shared.m_maxQuality
                    || !item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var tag) || tag != run)
                    throw new FormatException("Invalid or foreign dream transaction item.");
            DreamItemBoundary.Bind(inventory, run);
            return inventory;
        }
        internal static bool Grant(Inventory inventory, string run, string prefabName, int amount)
        {
            var prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            var drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            if (!drop) throw new InvalidOperationException("Missing allowlisted dream item: " + prefabName);
            var item = drop.m_itemData.Clone(); item.m_dropPrefab = prefab; item.m_stack = amount; item.m_quality = 1;
            item.m_equipped = false; item.m_durability = item.GetMaxDurability();
            item.m_customData[DreamItemBoundary.ItemTag] = run;
            return inventory.CanAddItem(item, amount) && inventory.AddItem(item);
        }
        internal static void SaveInventory(Inventory inventory, DreamCharacterState state)
        { var package = new ZPackage(); inventory.Save(package); state.inventory = Convert.ToBase64String(package.GetArray()); }
        internal static bool Apply(DreamRun run, string operation, string target, int x, int y, int quality, DreamCharacterState state, DreamPoint position)
        {
            var find = run.content.finds.Find(f => f.id == target);
            if (operation != "loot" || find == null || find.taken || !Near(run, find.position, position) || !Near(run, find.position, state.position)) return false;
            var inventory = Decode(state, run.id);
            if (!Grant(inventory, run.id, find.prefab, find.amount)) return false;
            SaveInventory(inventory, state); find.taken = true;
            return true;
        }
    }
}
