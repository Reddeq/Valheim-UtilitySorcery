using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal static class FocusInventoryRecovery
    {
        private static readonly AccessTools.FieldRef<Inventory, int> Height =
            AccessTools.FieldRefAccess<Inventory, int>("m_height");
        private static readonly Action<Inventory, bool, bool> Changed =
            (Action<Inventory, bool, bool>)Delegate.CreateDelegate(typeof(Action<Inventory, bool, bool>),
                AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) }));

        // Current Valheim loads saved cells with skipValidPositionCheck=true.
        // Without AzuEPI the items survive in the list, but their tail cells are hidden.
        // Move the same instances. Other orphaned cells are included so items placed
        // in a temporary recovery row also survive the following launch.
        internal static void Recover(Player player, SorceryEquipmentService service, ManualLogSource logger)
        {
            if (AzuEpiBridge.PluginPresent || !Core.PlayerAuthority.IsLocalOwner(player)) return;
            var inventory = player.GetInventory();
            var items = inventory.GetAllItems();
            var cells = new List<(int X, int Y)>(items.Count);
            var height = inventory.GetHeight();
            var width = inventory.GetWidth();
            var needsRecovery = false;
            foreach (var item in items)
            {
                var pos = item.m_gridPos;
                cells.Add((pos.x, pos.y));
                needsRecovery |= pos.x < 0 || pos.x >= width || pos.y < 0 || pos.y >= height;
            }
            if (!needsRecovery) return;
            var plan = InventoryRecoveryLayout.Plan(width, height, cells);
            if (plan.Height != height)
            {
                // Full ordinary inventories must not delete/drop overflow equipment.
                service.Slot(player).BeginRecoveryRow(height, plan.Height);
                Height(inventory) = plan.Height;
                logger.LogWarning("Focus recovery: inventory full; added temporary recovery rows. Move their items to ordinary cells or storage.");
            }
            for (var i = 0; i < items.Count; ++i)
            {
                if (cells[i] == plan.Cells[i]) continue;
                items[i].m_gridPos = new Vector2i(plan.Cells[i].X, plan.Cells[i].Y);
                logger.LogInfo("Focus recovery: moved saved item to visible cell " + items[i].m_gridPos + "; equipment flag preserved.");
            }
            Changed(inventory, false, false);
        }

        internal static void TrimRecoveryRow(Inventory inventory, ref int baseHeight, int expectedHeight)
        {
            if (baseHeight < 0) return;
            foreach (var item in inventory.GetAllItems())
                if (item.m_gridPos.y >= baseHeight) return;
            // Do not undo another mod's independent resize.
            if (inventory.GetHeight() == expectedHeight) Height(inventory) = baseHeight;
            baseHeight = -1;
        }
    }
}
