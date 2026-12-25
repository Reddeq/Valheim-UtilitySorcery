using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal static class CreatureKnowledgeRules
    {
        internal const int MaximumReward = 5, ReceiptHistory = 512;
        internal const double RecentPlayerHitSeconds = 30;

        // Native maximum health includes stars and modded creature health.
        // Never stack another star multiplier, and cap heavily modded bosses.
        internal static int Reward(float health, bool passive, bool boss, bool tamed)
        {
            if (boss || tamed || !CreatureModifierRules.Finite(health) || health <= 0) return 0;
            int amount = health <= 50 ? 1 : health <= 150 ? 2 : health <= 350 ? 3 : health <= 750 ? 4 : MaximumReward;
            return passive ? Math.Min(2, amount) : amount;
        }

        internal static bool ValidReceipt(string receipt) => receipt != null && receipt.Length == 32
            && Guid.TryParseExact(receipt, "N", out _);
        internal static bool ValidGrant(int amount, string receipt) =>
            amount > 0 && amount <= MaximumReward && ValidReceipt(receipt);
        internal static bool RecentHit(long time, long now) => time > 0 && now >= time
            && now - time <= RecentPlayerHitSeconds * TimeSpan.TicksPerSecond;

        internal static bool Apply(PlayerSorceryData data, string receipt, int amount)
        {
            if (!SorceryProgression.HasPermanentMark(data) || !ValidGrant(amount, receipt)
                || data.fragments > long.MaxValue - amount || AlreadyApplied(data, receipt)) return false;
            data.creatureKnowledgeReceipts ??= new List<string>();
            // No replay of a receipt in the server's 120-second retry window.
            if (data.creatureKnowledgeReceipts.Count >= ReceiptHistory)
                data.creatureKnowledgeReceipts.RemoveAt(0);
            data.creatureKnowledgeReceipts.Add(receipt);
            data.fragments += amount;
            return true;
        }

        internal static bool AlreadyApplied(PlayerSorceryData data, string receipt) =>
            data?.creatureKnowledgeReceipts?.Contains(receipt) == true;
    }
}
