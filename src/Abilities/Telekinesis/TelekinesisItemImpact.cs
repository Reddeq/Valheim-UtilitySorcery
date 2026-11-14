using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisItemImpact
    {
        private readonly ItemDrop item;
        private readonly ItemDrop.ItemData data;
        private readonly ZNetView view;
        private readonly int stack;
        private readonly float durability;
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
        }

        internal bool Unchanged => !IsItem || (item && view && view.IsValid() && view.IsOwner()
            && ReferenceEquals(item.m_itemData, data) && data.m_stack == stack && data.m_durability == durability);

        internal static bool Apply(ItemDrop.ItemData data, float damage, TelekinesisConfig config)
        {
            if (data.m_shared.m_useDurability)
            {
                if (Dreams.DreamItemDurability.IsDreamItem(data)) return false;
                var loss = TelekinesisThrowMath.DurabilityLoss(data.GetMaxDurability(), damage,
                    config.DurabilityLossMinimumPercent.Value, config.DurabilityLossMaximumPercent.Value,
                    config.DurabilityLossPercentPerDamage.Value, config.EquipmentDurabilityMultiplier.Value);
                data.m_durability = Mathf.Max(0, data.m_durability - loss);
                // Same broken-item distinction as Humanoid.DrainEquipedItemDurability.
                // Repairable weapons/armour remain on the ground at zero durability.
                if (data.m_durability == 0 && data.m_shared.m_destroyBroken) return true;
            }
            else
            {
                data.m_stack -= TelekinesisThrowMath.StackLoss(data.m_stack, damage, config.StackLossMinimumFraction.Value,
                    config.StackLossMaximumFraction.Value, config.StackLossReferenceDamage.Value);
                if (data.m_stack <= 0) return true;
            }
            // The native owner serializes the existing ItemDrop. No replacement prefab or detached copy.
            return false;
        }
    }
}
