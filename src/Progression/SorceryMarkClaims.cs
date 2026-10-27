using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Progression
{
    // Claim history belongs to character progression, independently of current inventory.
    public static class SorceryMarkClaims
    {
        public static bool HasClaimed(PlayerSorceryData data, int tier) => data != null && tier > 0
            && (tier == 1 && data.firstMarkClaimed || data.claimedMarkTiers?.Contains(tier) == true);
        internal static void Migrate(PlayerSorceryData data)
        {
            if (data.claimedMarkTiers == null) data.claimedMarkTiers = new List<int>();
            // Only tier 1 existed with the old global flag. Never mark a later tier claimed.
            if (data.firstMarkClaimed && !data.claimedMarkTiers.Contains(1)) data.claimedMarkTiers.Add(1);
            if (data.claimedMarkTiers.Contains(1)) data.firstMarkClaimed = true;
        }
        public static bool Record(PlayerSorceryData data, int tier)
        {
            if (data == null || !data.initiated || tier < 1 || tier > data.highestUnlockedMarkTier) return false;
            Migrate(data);
            if (!data.claimedMarkTiers.Contains(tier)) data.claimedMarkTiers.Add(tier);
            if (tier == 1) data.firstMarkClaimed = true;
            return true;
        }
    }
}
