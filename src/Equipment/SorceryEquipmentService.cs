using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Equipment
{
    public sealed class SorceryEquipmentService
    {
        private delegate void FoodValues(Player player, out float health, out float stamina, out float eitr);
        // Valheim exposes no public stat recomputation entry point without advancing food timers.
        private static readonly FoodValues GetFoodValues = (FoodValues)Delegate.CreateDelegate(
            typeof(FoodValues), AccessTools.Method(typeof(Player), "GetTotalFoodValue"));
        private static readonly Action<Player, float, bool> SetMaxEitr = (Action<Player, float, bool>)Delegate.CreateDelegate(
            typeof(Action<Player, float, bool>), AccessTools.Method(typeof(Player), "SetMaxEitr"));
        private readonly SorceryFocusRegistry definitions;
        public SorceryEquipmentService(SorceryFocusRegistry definitions) =>
            this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));

        public bool TryGetStats(ItemDrop.ItemData item, out SorceryFocusStats stats)
        {
            stats = default;
            return item != null && item.m_dropPrefab &&
                definitions.TryGetStats(Utils.GetPrefabName(item.m_dropPrefab), out stats);
        }

        internal string GetFocusId(ItemDrop.ItemData item)
        {
            if (item == null || !item.m_dropPrefab) return null;
            var id = Utils.GetPrefabName(item.m_dropPrefab);
            return definitions.Contains(id) ? id : null;
        }

        internal bool IsFocusId(string id) => !string.IsNullOrEmpty(id) && definitions.Contains(id);

        internal SorceryFocusSlot Slot(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return null;
            var slot = player.GetComponent<SorceryFocusSlot>();
            if (!slot)
            {
                slot = player.gameObject.AddComponent<SorceryFocusSlot>();
                slot.Initialize(player, this);
            }
            return slot;
        }

        public ItemDrop.ItemData GetSorceryFocus(Player player) => Slot(player)?.Current;
        public bool HasSorceryFocus(Player player) => GetSorceryFocus(player) != null;
        public float GetMaxEitrBonus(Player player) =>
            TryGetStats(GetSorceryFocus(player), out var stats) ? stats.MaxEitrBonus : 0f;

        public bool EquipFocus(Player player, ItemDrop.ItemData item)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !TryGetStats(item, out _) || !player.GetInventory().ContainsItem(item)) return false;
            var slot = Slot(player);
            // Player.Load restores flags before it restores current Eitr. Do not clamp resources mid-load.
            if (slot.Loading) return true;
            if (player.InAttack() || player.InDodge() || player.IsDead()
                || (player.IsSwimming() && !player.IsOnGround())) return false;
            slot.Equip(item);
            return true;
        }

        public void UnequipFocus(Player player, ItemDrop.ItemData item = null)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var slot = Slot(player);
            if (item != null && (!TryGetStats(item, out _) || !player.GetInventory().ContainsItem(item))) return;
            slot.Unequip(item);
        }

        internal void RecoverInventory(Player player) =>
            FocusInventoryRecovery.Recover(player, this, SorceryEquipmentHooks.Logger);

        internal void Recalculate(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            GetFoodValues(player, out _, out _, out var maximum);
            // Native SetMaxEitr only clamps current Eitr; it never fills it on an increase.
            SetMaxEitr(player, maximum, false);
            player.GetComponent<SorceryFocusVisualController>()?.Refresh();
        }
    }
}
