using System;
using System.Linq;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class SorceryProgressionEconomy
    {
        internal static int ModifierCost(PlayerSorceryData data, string ability)
        {
            int count = data.learnedModifiers.Count(m => m.abilityId == ability);
            return count < (ability == Core.AbilityIds.Telekinesis ? 6 : 4) ? 25 : 0;
        }
        internal static bool BuyModifier(PlayerSorceryData data, string ability, string modifier)
        {
            int cost = ModifierCost(data, ability);
            if (!data.FirstAwakeningCompleted || cost <= 0 || data.fragments < cost
                || !SorceryProgression.LearnModifier(data, ability, modifier)) return false;
            data.fragments -= cost;
            data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier).fragmentsSpent = cost;
            return true;
        }
        internal static int SlotCost(PlayerSorceryData data) => SlotCost(data.slots.Count);
        internal static int SlotCost(int openedSlots) => openedSlots == 1 ? 50 : openedSlots == 2 ? 1000 : 0;
        internal static bool BuySlot(PlayerSorceryData data, int expectedCount)
        {
            int cost = SlotCost(data);
            if (!data.FirstAwakeningCompleted || data.slots.Count != expectedCount || cost <= 0 || data.fragments < cost
                || data.slotFragmentsSpent > long.MaxValue - cost || !SorceryProgression.AddSlot(data)) return false;
            data.fragments -= cost; data.slotFragmentsSpent += cost;
            return true;
        }
    }
}
