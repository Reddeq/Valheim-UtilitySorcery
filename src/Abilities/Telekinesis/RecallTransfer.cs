using System;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class RecallTransfer
    {
        // Same callback-preserving native-list transaction as ResourceProgressionService.
        // Native AddItem merges by name/quality, ignoring unknown custom/enchantment data.
        // Insert the exact returned instance into an empty slot instead of merging it.
        private static readonly Action<Inventory, bool, bool> Changed = (Action<Inventory, bool, bool>)Delegate.CreateDelegate(
            typeof(Action<Inventory, bool, bool>), AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) }));
        internal static bool TryTransfer(Player player, ItemDrop drop, Vector2i preferred, ManualLogSource log)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || player.IsDead() || player.IsTeleporting() || !drop) return false;
            var view = drop.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || drop.m_itemData.m_stack != 1) return false;
            var inventory = player.GetInventory();
            var live = inventory.GetAllItems();
            var item = drop.m_itemData;
            if (live.Contains(item)) return false;
            var slot = preferred;
            if (slot.x < 0 || slot.y < 0 || slot.x >= inventory.GetWidth() || slot.y >= inventory.GetHeight()
                || inventory.GetItemAt(slot.x, slot.y) != null)
            {
                slot = new Vector2i(-1,-1);
                for (var y=0;y<inventory.GetHeight() && slot.x<0;y++)
                    for (var x=0;x<inventory.GetWidth();x++)
                        if (inventory.GetItemAt(x,y)==null) { slot=new Vector2i(x,y); break; }
            }
            if (slot.x < 0) return false;
            var oldPosition = item.m_gridPos;
            var committed = false;
            try
            {
                // First consume the world representation, persisting a zero-count
                // receipt while ownership is still ours. Only then expose the item
                // to inventory callbacks. No instant allows independent world pickup.
                var receipt = item.Clone(); receipt.m_stack = 0;
                drop.m_itemData = receipt;
                ItemDrop.SaveToZDO(receipt, view.GetZDO());
                item.m_gridPos = slot;
                item.m_equipped = false;
                live.Add(item);
                committed = true;
                try { RecallWorldTracking.Release(drop.gameObject); ZNetScene.instance.Destroy(drop.gameObject); }
                catch (Exception error) { log.LogError("Recall item transferred; zero-count world receipt could not be removed: " + error); }
                return true;
            }
            finally
            {
                if (!committed)
                {
                    item.m_gridPos = oldPosition;
                    drop.m_itemData = item;
                    ItemDrop.SaveToZDO(item, view.GetZDO());
                }
                else
                    try { Changed(inventory, false, false); }
                    catch (Exception error) { log.LogError("Recall transfer committed; inventory notification failed: " + error); }
            }
        }
    }
}
