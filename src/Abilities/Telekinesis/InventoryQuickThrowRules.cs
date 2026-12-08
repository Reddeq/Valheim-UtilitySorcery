using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal enum InventoryThrowPhase { Inventory, WorldPrepared, QuickThrowFlight, ImpactResolved, Returning, Recovered, Cancelled, Destroyed, OwnershipLost }

    internal sealed class InventoryThrowState
    {
        internal InventoryThrowPhase Phase { get; private set; }
        internal bool MoveTo(InventoryThrowPhase next)
        {
            if (Phase >= InventoryThrowPhase.Recovered || next == Phase) return false;
            if (next < InventoryThrowPhase.Cancelled && !(
                Phase == InventoryThrowPhase.Inventory && next == InventoryThrowPhase.WorldPrepared
                || Phase == InventoryThrowPhase.WorldPrepared && next == InventoryThrowPhase.QuickThrowFlight
                || Phase == InventoryThrowPhase.QuickThrowFlight && next == InventoryThrowPhase.ImpactResolved
                || Phase == InventoryThrowPhase.ImpactResolved && next == InventoryThrowPhase.Returning
                || Phase == InventoryThrowPhase.Returning && next == InventoryThrowPhase.Recovered)) return false;
            Phase = next; return true;
        }
    }

    internal static class InventoryQuickThrowRules
    {
        internal static bool UseInventory(bool success, bool noWorldTarget, bool enabled) => !success && noWorldTarget && enabled;
        internal static Vector2i LastSlot(int width, int height) => width > 0 && height > 1 ? new Vector2i(width - 1, height - 1) : new Vector2i(-1, -1);
        // AzuEPI stores equipment/quick slots in additional rows of this SAME
        // Inventory. Reuse the verified optional layout adapter; raw GetHeight
        // includes backing cells that are not part of the main inventory grid.
        internal static Vector2i SourceSlot(Inventory inventory) => LastSlot(inventory.GetWidth(),InventoryLayout.NormalRows(inventory));
        internal static Vector2i InventoryRecoverySlot(Inventory inventory,Vector2i preferred) =>
            RecoverySlot(inventory.GetWidth(),InventoryLayout.NormalRows(inventory),preferred,
                (x,y)=>inventory.GetItemAt(x,y)==null);
        internal static bool Eligible(int count, bool equipped, bool quest, bool supported, bool equipment) =>
            count > 0 && !equipped && !quest && supported && (!equipment || count == 1);
        // Native IsEquipable also includes selected ammunition. Selection does not
        // make consumable arrows/bolts eligible for this equipment-only Recall.
        internal static bool Ammunition(ItemDrop.ItemData item)=>item?.m_shared!=null
            &&(item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.Ammo
                ||item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.AmmoNonEquipable);
        internal static bool BlocksEquippedSource(ItemDrop.ItemData item)=>item!=null && item.m_equipped && !Ammunition(item);
        internal static bool Equipment(ItemDrop.ItemData item)=>item!=null && item.m_shared!=null && item.IsEquipable()
            &&!Ammunition(item);
        internal static bool Removed(bool present, int before, int after) => before == 1 ? !present : present && after == before - 1;
        internal static bool Resolved(bool settling,bool receipt,bool pending)=>!pending && (!settling || receipt);
        internal static Vector2i RecoverySlot(int width, int height, Vector2i preferred, Func<int,int,bool> empty)
        {
            if (preferred.x >= 0 && preferred.y >= 0 && preferred.x < width && preferred.y < height && empty(preferred.x, preferred.y)) return preferred;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++) if (empty(x,y)) return new Vector2i(x,y);
            return new Vector2i(-1,-1);
        }
    }

    // One bounded, expiring permit per authenticated peer. Consumed BEFORE acquire;
    // duplicate packets cannot authorize a second object, even after rejection.
    internal sealed class InventoryThrowPermits
    {
        internal sealed class Permit
        {
            internal string Id;
            internal int Prefab;
            internal bool Recall;
            internal double Until;
        }
        private readonly Dictionary<long,Permit> pending = new Dictionary<long,Permit>();
        internal bool Issue(long peer, string id, int prefab, bool recall, double now, double lifetime)
        {
            if (pending.TryGetValue(peer,out var old) && old.Until > now) return false;
            pending[peer] = new Permit { Id=id, Prefab=prefab, Recall=recall, Until=now+lifetime }; return true;
        }
        internal Permit Consume(long peer, string id, double now)
        {
            if (!pending.TryGetValue(peer,out var permit) || permit.Id != id) return null;
            pending.Remove(peer); return permit.Until > now ? permit : null;
        }
        internal void Cancel(long peer, string id) { if (pending.TryGetValue(peer,out var permit) && permit.Id == id) pending.Remove(peer); }
        internal void Prune(double now) { foreach(var peer in new List<long>(pending.Keys)) if(pending[peer].Until <= now) pending.Remove(peer); }
    }
}
