using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Separates the native removal receipt from world publication. A publication
    // exception cannot authorize a second removal or a recreated inventory unit.
    internal sealed class InventoryRemovalReceipt
    {
        private readonly Inventory inventory;
        private readonly ItemDrop.ItemData source;
        private readonly int count;
        private readonly bool present;
        internal readonly ItemDrop.ItemData Unit;
        internal bool Committed { get; private set; }
        internal InventoryRemovalReceipt(Inventory inventory,ItemDrop.ItemData source)
        {
            this.inventory=inventory;this.source=source;count=source.m_stack;present=inventory.ContainsItem(source)&&count>0;
            Unit=source;
            if(count>1){Unit=source.Clone();Unit.m_stack=1;}
        }
        internal bool Confirm(Inventory current,Action<ItemDrop.ItemData> publish)
        {
            if(!present || Committed || !ReferenceEquals(inventory,current)
                ||!InventoryQuickThrowRules.Removed(inventory.ContainsItem(source),count,source.m_stack))return false;
            Committed=true;
            // Selection belongs to the remaining inventory stack, not its world unit.
            Unit.m_equipped=false;
            publish(Unit);
            return true;
        }
    }
}
