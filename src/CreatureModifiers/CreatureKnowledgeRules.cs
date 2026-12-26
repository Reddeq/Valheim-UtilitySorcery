using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal static class CreatureKnowledgeRules
    {
        internal const int MaximumReward = 8, ReceiptHistory = 512;
        internal const double RecentPlayerHitSeconds = 30;

        // Native biome is a bit enum, not a progression index. Map exact
        // biome identities so creature health, stars and foreign prefabs
        // cannot change the economy. Unknown/mixed biomes earn the minimum.
        internal static int BiomeReward(int biome)
        {
            switch ((Heightmap.Biome)biome)
            {
                case Heightmap.Biome.Meadows: return 1;
                case Heightmap.Biome.BlackForest: return 2;
                case Heightmap.Biome.Swamp: return 3;
                case Heightmap.Biome.Mountain: return 4;
                case Heightmap.Biome.Plains: return 5;
                case Heightmap.Biome.Mistlands: return 6;
                case Heightmap.Biome.AshLands: return 7;
                case Heightmap.Biome.DeepNorth: return 8;
                case Heightmap.Biome.Ocean: return 5;
                default: return 1;
            }
        }

        internal static bool PreferRecipient(float distance, float bestDistance) =>
            CreatureModifierRules.Finite(distance) && distance >= 0f && distance < bestDistance;

        internal static bool ValidAmount(int amount) => amount > 0 && amount <= MaximumReward;

        // Debug assignment can mark a passive animal; cap its reward without
        // changing the spawn policy that excludes passive creatures entirely.
        internal static int EligibleReward(int amount, bool passive, bool boss, bool tamed)
        {
            if (boss || tamed || !ValidAmount(amount)) return 0;
            return passive ? Math.Min(2, amount) : amount;
        }

        internal static bool ValidReceipt(string receipt) => receipt != null && receipt.Length == 32
            && Guid.TryParseExact(receipt, "N", out _);
        internal static bool ValidGrant(int amount, string receipt) =>
            ValidAmount(amount) && ValidReceipt(receipt);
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
