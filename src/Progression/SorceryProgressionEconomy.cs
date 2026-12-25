using System;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class SorceryProgressionEconomy
    {
        internal static int SlotCost(PlayerSorceryData data) => SlotCost(data.slots.Count);
        internal static int SlotCost(int openedSlots) => openedSlots == 1 ? 50 : openedSlots == 2 ? 250 : 0;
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
