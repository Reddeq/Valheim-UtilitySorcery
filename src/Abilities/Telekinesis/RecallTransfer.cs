using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class RecallTransfer
    {
        private sealed class InsertReceipt
        {
            internal Inventory Inventory;
            internal ItemDrop.ItemData Item;
            internal bool Committed;
        }
        private static readonly ConditionalWeakTable<ItemDrop,InsertReceipt> attempts = new ConditionalWeakTable<ItemDrop,InsertReceipt>();
        // Unknown third-party results cannot be restored safely. Keep the exact
        // original referenced for diagnostics, never manufacture a replacement.
        private static readonly Dictionary<ZDOID,ItemDrop.ItemData> unresolved = new Dictionary<ZDOID,ItemDrop.ItemData>();
        [ThreadStatic] private static InsertReceipt activeInsertion;
        private static bool ContainsExact(List<ItemDrop.ItemData> items,ItemDrop.ItemData item)
        {
            foreach(var candidate in items)if(ReferenceEquals(candidate,item))return true;
            return false;
        }
        // Observe the insertion before native Changed invokes third-party callbacks.
        // A callback may move the original into another inventory and then throw.
        internal static void RecordNativeCommit(Inventory inventory)
        {
            var receipt=activeInsertion;
            if(receipt!=null&&ReferenceEquals(receipt.Inventory,inventory)&&ContainsExact(inventory.GetAllItems(),receipt.Item))
                receipt.Committed=true;
        }
        private static bool NativeInsert(InsertReceipt receipt,Vector2i slot)
        {
            var previous=activeInsertion; activeInsertion=receipt;
            try { return receipt.Inventory.AddItem(receipt.Item,slot); }
            finally { activeInsertion=previous; }
        }
        internal static bool TryTransfer(Player player, ItemDrop drop, Vector2i preferred, ManualLogSource log,bool inventoryQuickThrow=false,
            Action beforeConsume=null, Action afterRestore=null, Action beforeDestroy=null)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || player.IsDead() || player.IsTeleporting() || !drop) return false;
            var view = drop.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || drop.m_itemData.m_stack != 1) return false;
            if(attempts.TryGetValue(drop,out _))return false;
            var inventory = player.GetInventory();
            var live = inventory.GetAllItems();
            var item = drop.m_itemData;
            if (ContainsExact(live,item)) return false;
            // The verified native overload merges stackables before choosing the
            // requested cell. Unknown enchantment/custom data is not part of that
            // merge key. Decline automatic transfer when a merge could occur.
            if(item.m_shared.m_maxStackSize>1)
                foreach(var existing in live)
                    if(existing.m_shared.m_name==item.m_shared.m_name)return false;
            var slot = inventoryQuickThrow?InventoryQuickThrowRules.InventoryRecoverySlot(inventory,preferred)
                :InventoryQuickThrowRules.RecoverySlot(inventory.GetWidth(),inventory.GetHeight(),preferred,
                (x,y)=>inventory.GetItemAt(x,y)==null);
            if (slot.x < 0) return false;
            var oldPosition = item.m_gridPos;
            var wasEquipped=item.m_equipped;
            var objectId=view.GetZDO().m_uid;
            var insertion=new InsertReceipt{Inventory=inventory,Item=item};
            attempts.Add(drop,insertion);
            return RecallTransferTransaction.Execute(() =>
            {
                // First consume the world representation, persisting a zero-count
                // receipt while ownership is still ours. Only then expose the item
                // to inventory callbacks. No instant allows independent world pickup.
                beforeConsume?.Invoke();
                var receipt = item.Clone(); receipt.m_stack = 0;
                drop.m_itemData = receipt;
                ItemDrop.SaveToZDO(receipt, view.GetZDO());
                item.m_equipped = false;
            }, () => NativeInsert(insertion,slot), () => ContainsExact(live,item), () =>
            {
                item.m_gridPos=oldPosition; item.m_equipped=wasEquipped;
                drop.m_itemData=item;
                ItemDrop.SaveToZDO(item,view.GetZDO());
                afterRestore?.Invoke();
            }, () =>
            {
                beforeDestroy?.Invoke();
                RecallWorldTracking.Release(drop.gameObject);
                ZNetScene.instance.Destroy(drop.gameObject);
            }, error => log.LogError("Recall inventory transaction for " + objectId + ": " + error),
                () => unresolved[objectId]=item, () => insertion.Committed);
        }
    }
}
