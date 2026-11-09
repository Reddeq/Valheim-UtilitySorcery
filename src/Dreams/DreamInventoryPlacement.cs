using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // An inventory's physical height can include equipment/quick-slot backing rows
    // that are not ordinary cells. Detached server inventories have no AzuEPI hooks.
    internal static class DreamInventoryPlacement
    {
        private delegate bool SlotAt(Inventory inventory, Vector2i position, out int index);
        private static bool initialized;
        private static Func<Inventory, int> normalRows;
        private static SlotAt slotAt;
        private static Func<int, ItemDrop.ItemData, bool> slotValidates;
        private static void Initialize()
        {
            if (initialized) return;
            if (Chainloader.PluginInfos.TryGetValue("Azumatt.AzuExtendedPlayerInventory", out var plugin))
            {
                var assembly = plugin.Instance.GetType().Assembly;
                var layout = assembly.GetType("AzuEPI.Core.InventoryHandlers.Layout", true);
                var api = assembly.GetType("AzuEPI.API", true);
                MethodInfo Method(Type type, string name, params Type[] parameters) => type.GetMethod(name,
                    BindingFlags.Static | BindingFlags.Public, null, parameters, null)
                    ?? throw new MissingMethodException(type.FullName, name);
                normalRows = (Func<Inventory, int>)Method(layout, "NormalRows", typeof(Inventory)).CreateDelegate(typeof(Func<Inventory, int>));
                slotAt = (SlotAt)Method(api, "TryGetSlotIndexAtGridPos", typeof(Inventory), typeof(Vector2i), typeof(int).MakeByRefType()).CreateDelegate(typeof(SlotAt));
                slotValidates = (Func<int, ItemDrop.ItemData, bool>)Method(api, "SlotValidates", typeof(int), typeof(ItemDrop.ItemData))
                    .CreateDelegate(typeof(Func<int, ItemDrop.ItemData, bool>));
            }
            initialized = true;
        }
        internal static int NormalRows(Inventory inventory)
        {
            Initialize();
            int rows = normalRows?.Invoke(inventory) ?? inventory.GetHeight();
            if (rows < 1 || rows > inventory.GetHeight()) throw new InvalidOperationException("Invalid ordinary dream inventory rows.");
            return rows;
        }
        internal static int LootRows(Inventory inventory)
        { int rows = NormalRows(inventory); return rows < inventory.GetHeight() ? rows : 0; }
        internal static Vector2i FindFree(int width, int rows, Func<int, int, bool> occupied, bool topFirst = true)
        {
            for (int row = 0; row < rows; row++) for (int x = 0; x < width; x++)
            {
                int y = topFirst ? row : rows - 1 - row;
                if (!occupied(x, y)) return new Vector2i(x, y);
            }
            return new Vector2i(-1, -1);
        }
        internal static Vector2i FindFree(Inventory inventory, int rows, bool topFirst = true)
            => FindFree(inventory.GetWidth(), rows, (x, y) => inventory.GetItemAt(x, y) != null, topFirst);
        internal static void RecoverHidden(Inventory decoded, Inventory template)
        {
            int rows = NormalRows(template);
            if (rows == template.GetHeight()) return;
            RecoverHidden(decoded, rows, item => slotAt(template, item.m_gridPos, out int slot) && slotValidates(slot, item));
        }
        internal static void RecoverHidden(Inventory decoded, int rows, Func<ItemDrop.ItemData, bool> validExtraSlot)
        {
            foreach (var item in decoded.GetAllItems())
            {
                if (item.m_gridPos.y < rows || validExtraSlot(item)) continue;
                var position = FindFree(decoded, rows);
                if (position.x < 0) throw new InvalidOperationException("Hidden dream item cannot be restored into ordinary cells; checkpoint preserved.");
                item.m_gridPos = position;
            }
        }
    }
}
