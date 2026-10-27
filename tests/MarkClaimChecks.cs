using System;
using ReddeqsUtilitySorcery.Progression;

internal static class MarkClaimChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var data = new PlayerSorceryData { version = 3, initiated = true, highestUnlockedMarkTier = 2 };
        check(!SorceryMarkClaims.HasClaimed(data, 1) && !SorceryMarkClaims.HasClaimed(data, 2),
            "a new character has a separate free first Mark claim for each tier");
        check(SorceryMarkClaims.Record(data, 1) && data.firstMarkClaimed && SorceryMarkClaims.HasClaimed(data, 1),
            "tier-1 claim retains the released legacy compatibility flag");
        check(!SorceryMarkClaims.HasClaimed(data, 2), "claiming tier 1 never charges the first tier-2 Mark");
        check(SorceryMarkClaims.Record(data, 2) && SorceryMarkClaims.HasClaimed(data, 2),
            "the first tier-2 claim is independently recorded");
        check(SorceryMarkClaims.Record(data, 2) && data.claimedMarkTiers.Count == 2,
            "replacement of a claimed tier cannot duplicate its claim record");
        var reload = SorceryDataCodec.Copy(data);
        check(reload.version == 3 && SorceryMarkClaims.HasClaimed(reload, 1) && SorceryMarkClaims.HasClaimed(reload, 2),
            "all per-tier Mark claims survive the production JSON codec without resetting other fields");
        reload.claimedMarkTiers.Clear();
        check(data.claimedMarkTiers.Count == 2, "claim list snapshots do not alias the original character state");
        const string old = "{\"version\":3,\"initiated\":true,\"firstMarkClaimed\":true,\"highestUnlockedMarkTier\":2,\"slots\":[],\"learnedAbilities\":[],\"learnedModifiers\":[],\"abilities\":{\"shift\":{\"airShiftEnabled\":false}}}";
        var migrated = SorceryDataCodec.Deserialize(old, out _);
        check(SorceryMarkClaims.HasClaimed(migrated, 1) && !SorceryMarkClaims.HasClaimed(migrated, 2),
            "old global Mark claim migrates only tier 1 even when a later tier is unlocked");
        var migratedAgain = SorceryDataCodec.Copy(SorceryDataCodec.Copy(migrated));
        check(migratedAgain.claimedMarkTiers.Count == 1 && migratedAgain.claimedMarkTiers[0] == 1,
            "repeated claim migration is idempotent");
        var oldFree = SorceryDataCodec.Deserialize(old.Replace("\"firstMarkClaimed\":true", "\"firstMarkClaimed\":false"), out _);
        check(!SorceryMarkClaims.HasClaimed(oldFree, 1) && oldFree.claimedMarkTiers.Count == 0,
            "old unclaimed characters keep their first free Mark");
        var upperOnly = new PlayerSorceryData { version = 3, initiated = true, highestUnlockedMarkTier = 2 };
        SorceryMarkClaims.Record(upperOnly, 2);
        check(!upperOnly.firstMarkClaimed && !SorceryMarkClaims.HasClaimed(upperOnly, 1),
            "the legacy flag represents tier 1 rather than any arbitrary higher-tier claim");
        check(!SorceryMarkClaims.Record(data, 0) && !SorceryMarkClaims.Record(data, 3)
            && !SorceryMarkClaims.Record(new PlayerSorceryData(), 1),
            "claim history rejects zero, locked tiers and uninitiated characters");
        var legacy = new PlayerSorceryData { version = 1, firstMarkClaimed = true };
        legacy.claimedMarkTiers.Add(1);
        SorceryProgression.MigrateVersionOne(legacy);
        check(!legacy.firstMarkClaimed && legacy.claimedMarkTiers.Count == 0,
            "v1 migration starts Mark rewards consistently with the original migration rules");
    }
}
