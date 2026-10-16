using UnityEngine;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Equipment
{
    // The inventory's actual ItemData.m_equipped is persistent authority.
    // This component is only a per-character reference cache, never a detached save flag.
    [DisallowMultipleComponent]
    internal sealed class SorceryFocusSlot : MonoBehaviour
    {
        private Player player;
        private Inventory inventory;
        private SorceryEquipmentService service;
        private ItemDrop.ItemData current;
        private int loadDepth;
        private int recoveryBaseHeight = -1;
        private int recoveryHeight;
        internal void BeginRecoveryRow(int height, int expandedHeight)
        {
            if (recoveryBaseHeight < 0) recoveryBaseHeight = height;
            recoveryHeight = expandedHeight;
        }
        public bool Loading => loadDepth > 0;
        public ItemDrop.ItemData Current => current != null && current.m_equipped
            && inventory.ContainsItem(current) && service.TryGetStats(current, out _) ? current : null;

        internal void Initialize(Player owner, SorceryEquipmentService equipment)
        {
            player = owner;
            service = equipment;
            inventory = owner.GetInventory();
            inventory.m_onChanged += OnInventoryChanged;
            Reconcile();
        }

        internal void BeginLoad() => ++loadDepth;
        internal void EndLoad()
        {
            if (loadDepth > 0) --loadDepth;
            if (!Loading && PlayerAuthority.IsLocalOwner(player))
            {
                service.RecoverInventory(player);
                Reconcile();
                service.Recalculate(player);
            }
        }

        internal void Equip(ItemDrop.ItemData item)
        {
            if (Current == item) return;
            if (current != null) current.m_equipped = false;
            item.m_equipped = true;
            current = item;
            Reconcile();
            service.Recalculate(player);
        }

        internal void Unequip(ItemDrop.ItemData item)
        {
            if (item == null) item = current;
            if (item == null) return;
            item.m_equipped = false;
            if (current == item) current = null;
            if (!Loading && PlayerAuthority.IsLocalOwner(player))
            {
                Reconcile();
                service.Recalculate(player);
            }
        }

        private void OnInventoryChanged()
        {
            if (Loading || !PlayerAuthority.IsLocalOwner(player)) return;
            FocusInventoryRecovery.TrimRecoveryRow(inventory, ref recoveryBaseHeight, recoveryHeight);
            var previous = current;
            Reconcile();
            if (previous != current) service.Recalculate(player);
        }

        private void Reconcile()
        {
            if (current != null && !inventory.ContainsItem(current)) current.m_equipped = false;
            ItemDrop.ItemData selected = null;
            foreach (var item in inventory.GetAllItems())
            {
                if (!item.m_equipped || !service.TryGetStats(item, out _)) continue;
                if (selected == null) selected = item;
                else item.m_equipped = false; // Deterministic repair of multiple saved Focus flags.
            }
            current = selected;
        }

        private void OnDestroy() => Detach();

        internal void Detach()
        {
            if (inventory != null) inventory.m_onChanged -= OnInventoryChanged;
            // Do not unequip here: native character save owns the persisted equipment flag.
            current = null;
            inventory = null;
            player = null;
            service = null;
            enabled = false;
        }
    }
}
