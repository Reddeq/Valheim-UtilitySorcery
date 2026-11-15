using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisItemImpact
    {
        private readonly ItemDrop item;
        private readonly ItemDrop.ItemData data;
        private readonly ZNetView view;
        private int stack;
        private float durability;
        private bool launchCostLoaded;
        private readonly int launchStack;
        private readonly float launchDurability;
        internal bool IsItem { get; }

        internal TelekinesisItemImpact(TelekinesisTargetAdapter target)
        {
            item = target.Body.GetComponent<ItemDrop>();
            IsItem = item;
            view = target.View;
            if (!item) return;
            data = item.m_itemData;
            stack = data.m_stack;
            durability = data.m_durability;
            TelekinesisLaunchCost.Expected(data,out launchStack,out launchDurability,out _);
        }

        internal bool Unchanged => !IsItem || (item && view && view.IsValid() && view.IsOwner()
            && ReferenceEquals(item.m_itemData, data) && data.m_stack == stack && data.m_durability == durability);
        internal void ObserveLaunchCost(string id)
        {
            if(!IsItem||launchCostLoaded||!view||!view.IsValid()||!item||!ReferenceEquals(item.m_itemData,data))return;
            if(view.GetZDO().GetString(Core.SorceryZdoKeys.Telekinesis.CommittedLease,"")!=id)return;
            if(data.m_stack!=launchStack || data.m_durability!=launchDurability)return;
            launchCostLoaded=true;stack=data.m_stack;durability=data.m_durability;
        }

    }
}
