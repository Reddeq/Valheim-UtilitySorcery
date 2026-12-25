using System;
using System.Reflection;
using BepInEx.Bootstrap;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Equipment and quick-slot backing rows are not ordinary inventory cells.
    internal static class InventoryLayout
    {
        private static bool initialized;
        private static Func<Inventory, int> normalRows;

        private static void Initialize()
        {
            if (initialized) return;
            if (Chainloader.PluginInfos.TryGetValue("Azumatt.AzuExtendedPlayerInventory", out var plugin))
            {
                var layout = plugin.Instance.GetType().Assembly.GetType("AzuEPI.Core.InventoryHandlers.Layout", true);
                var method = layout.GetMethod("NormalRows", BindingFlags.Static | BindingFlags.Public,
                    null, new[] { typeof(Inventory) }, null) ?? throw new MissingMethodException(layout.FullName, "NormalRows");
                normalRows = (Func<Inventory, int>)method.CreateDelegate(typeof(Func<Inventory, int>));
            }
            initialized = true;
        }

        internal static int NormalRows(Inventory inventory)
        {
            Initialize();
            int rows = normalRows?.Invoke(inventory) ?? inventory.GetHeight();
            if (rows < 1 || rows > inventory.GetHeight())
                throw new InvalidOperationException("Invalid ordinary inventory rows.");
            return rows;
        }
    }
}
