using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities.Entanglement;

internal static class EntanglementItemChecks
{
    private static EntanglementForm Form(string prefab, int quality, float durability) => new EntanglementForm
    {
        Prefab = prefab, Quality = quality, Durability = durability, Variant = 0,
        CrafterId = 42, CrafterName = "Кузнец", WorldLevel = 1,
        CustomData = new Dictionary<string, string> { ["third-party"] = "данные" }
    };

    internal static void Run(Action<bool, string> check)
    {
        check(EntanglementItemPreparation.NativeContractAvailable,
            "Entanglement required ItemData fields match the actual installed game assembly");

        check(EntanglementDebugOperations.InventoryContractAvailable,
            "Entanglement native inventory list, Changed and unequip contracts exist");
        check(EntanglementDebugOperations.PeerContractAvailable,
            "Entanglement solo gate can inspect the native peer collection");

        check(EntanglementWorldRecovery.ContractAvailable,
            "Entanglement recovery index matches native ZDOMan object storage");
        var journalId = Guid.NewGuid();
        var firstId = new ZDOID(17, 1); var secondId = new ZDOID(17, 2);
        check(EntanglementWorldJournal.TryParse("A|" + journalId.ToString("N") + "|17|2", out var journalA)
            && EntanglementWorldJournal.TryParse("B|" + journalId.ToString("N") + "|17|1", out var journalB)
            && journalA.Matches(firstId, secondId, journalB)
            && !journalA.Matches(firstId, secondId, journalA),
            "Entanglement recovery requires reciprocal distinct journal IDs");
        check(EntanglementRecoveryRules.Decide(true, false, true, true, 0, false, false, false)
            == EntanglementRecoveryAction.CompletePair
            && EntanglementRecoveryRules.Decide(true, false, true, true, 0, true, true, false)
            == EntanglementRecoveryAction.CompletePair, "Entanglement recovers a published pair before and after the spent receipt");
        check(EntanglementRecoveryRules.Decide(true, true, false, true, 0, false, false, false)
            == EntanglementRecoveryAction.RestoreOriginals
            && EntanglementRecoveryRules.Decide(true, true, false, true, 1, false, false, false)
            == EntanglementRecoveryAction.RestoreOriginals, "Entanglement recovers consumed and untouched originals after an aborted publish");
        check(EntanglementRecoveryRules.Decide(true, true, false, true, 0, true, false, false)
            == EntanglementRecoveryAction.Hold
            && EntanglementRecoveryRules.Decide(true, false, true, true, 1, false, false, false)
            == EntanglementRecoveryAction.Hold
            && EntanglementRecoveryRules.Decide(false, true, false, true, 0, false, false, false)
            == EntanglementRecoveryAction.Hold
            && EntanglementRecoveryRules.Decide(true, true, false, false, 0, false, false, false)
            == EntanglementRecoveryAction.Hold,
            "Entanglement never unlocks conflicting or unproved recovery snapshots");
        var offerId = Guid.NewGuid().ToString("N");
        check(new EntanglementPairDelivery.Offer(offerId, 17).Valid
            && !new EntanglementPairDelivery.Offer(offerId, -1).Valid
            && !new EntanglementPairDelivery.Offer("invalid", 17).Valid,
            "Entanglement delivery requires a valid pair identity and native revision");
        check(EntanglementPairDelivery.CanAccept(true, true, true, 17, 17, false, false, 1)
            && !EntanglementPairDelivery.CanAccept(false, true, true, 17, 17, false, false, 1)
            && !EntanglementPairDelivery.CanAccept(true, false, true, 17, 17, false, false, 1)
            && !EntanglementPairDelivery.CanAccept(true, true, false, 17, 17, false, false, 1)
            && !EntanglementPairDelivery.CanAccept(true, true, true, 16, 17, false, false, 1)
            && !EntanglementPairDelivery.CanAccept(true, true, true, 17, 17, true, false, 1)
            && !EntanglementPairDelivery.CanAccept(true, true, true, 17, 17, false, true, 1)
            && !EntanglementPairDelivery.CanAccept(true, true, true, 17, 17, false, false, 0),
            "Entanglement delivery cannot insert a stale, unrelated, locked or consumed world receipt");
        var leaseId = Guid.NewGuid();
        var lease = new EntanglementPrepareLease(leaseId, 42, 100000000);
        check(EntanglementPrepareLease.TryParse(lease.Encode(), out var parsedLease)
            && parsedLease.Operation == leaseId && parsedLease.Server == 42 && parsedLease.Until == lease.Until
            && parsedLease.Fresh(1) && !parsedLease.Fresh(lease.Until),
            "Entanglement prepare reservations carry an exact operation and expire before any commit");
        check(!EntanglementPrepareLease.TryParse(new string('x', 97), out _)
            && !new EntanglementPrepareLease(leaseId, 42, long.MaxValue).Fresh(1),
            "Entanglement rejects malformed and excessive prepare reservations");
        check(EntanglementPrepareLease.RevisionReady(42, 42, 100, 99)
            && !EntanglementPrepareLease.RevisionReady(41, 42, 100, 99)
            && !EntanglementPrepareLease.RevisionReady(42, 42, 98, 99)
            && !EntanglementPrepareLease.RevisionReady(42, 42, 100, -1),
            "Entanglement waits for both old-owner acknowledgement and the exact native ownership/revision barrier");
        var order = new List<string>();
        EntanglementWorldResult Run(string fail)
        {
            order.Clear();
            void Step(string name) { order.Add(name); if (name == fail) throw new InvalidOperationException(name); }
            return EntanglementWorldTransaction.Execute(() => Step("reserve"), () => Step("consume"),
                () => Step("publish"), () => Step("finalize"), () => Step("withdraw"), () => Step("restore"),
                () => Step("release"), () => Step("cleanup"), _ => { });
        }
        check(Run(null) == EntanglementWorldResult.Committed
            && string.Join(",", order) == "reserve,consume,publish,finalize,cleanup",
            "Entanglement server transaction consumes second before exposing first and cleans up last");
        check(Run("publish") == EntanglementWorldResult.Rejected
            && string.Join(",", order) == "reserve,consume,publish,withdraw,restore,release",
            "Entanglement withdraws uncertain carrier before restoring second item");
        check(Run("finalize") == EntanglementWorldResult.Uncertain
            && !order.Contains("restore") && !order.Contains("cleanup"),
            "Entanglement never resurrects a source after finalization began");
        check(Run("cleanup") == EntanglementWorldResult.Committed && !order.Contains("restore"),
            "Entanglement cleanup failure cannot undo a committed pair");
        order.Clear();
        var unknown = EntanglementWorldTransaction.Execute(() => {}, () => {},
            () => throw new InvalidOperationException(), () => {}, () => throw new InvalidOperationException(),
            () => order.Add("restore"), () => order.Add("release"), () => {}, _ => {});
        check(unknown == EntanglementWorldResult.Uncertain && order.Count == 0,
            "Entanglement retains locks and never restores second when carrier withdrawal is uncertain");
        var first = Form("SwordIron", 3, 73.5f);
        var second = Form("THSwordKrom", 2, 19.25f);
        var pair = new EntanglementPair
        {
            Id = Guid.NewGuid().ToString("N"), Active = 0, ActivePrefab = first.Prefab, Inactive = second
        };
        check(EntanglementItemCodec.TryEncode(pair, out var encoded)
            && EntanglementItemCodec.TryDecode(encoded, out _), "Entanglement metadata round-trips");
        check(EntanglementItemCodec.TryDecode(encoded, out var loaded)
            && loaded.Id == pair.Id && loaded.Active == 0 && loaded.ActivePrefab == first.Prefab
            && loaded.Inactive.Quality == 2 && loaded.Inactive.Durability == 19.25f
            && loaded.Inactive.CrafterId == 42 && loaded.Inactive.CrafterName == "Кузнец"
            && loaded.Inactive.WorldLevel == 1 && loaded.Inactive.CustomData["third-party"] == "данные",
            "Entanglement retains the distinct inactive weapon and custom data");
        check(EntanglementItemCodec.TryUpdateWear(encoded, first.Prefab, second.Prefab, 12.5f, out var updated)
            && EntanglementItemCodec.TryDecode(updated, out var worn) && worn.Id == pair.Id
            && worn.Active == pair.Active && worn.Inactive.Durability == 12.5f
            && worn.Inactive.Quality == second.Quality && worn.Inactive.CustomData["third-party"] == "данные",
            "Entanglement inactive wear receipt preserves pair identity, quality and metadata");
        check(!EntanglementItemCodec.TryUpdateWear(encoded, second.Prefab, first.Prefab, 12f, out _)
            && !EntanglementItemCodec.TryUpdateWear(encoded, first.Prefab, second.Prefab, float.NaN, out _),
            "Entanglement rejects incorrect form identity or invalid wear");
        check(EntanglementItemCodec.TryUpdateWear(encoded, first.Prefab, second.Prefab, -2f, out var broken)
            && EntanglementItemCodec.TryDecode(broken, out var brokenPair) && brokenPair.Inactive.Durability == 0f,
            "Entanglement records broken inactive form without negative durability");
        first.Durability = 61.5f; // Native wear since the last transformation.
        check(EntanglementItemCodec.TryReverse(loaded, first, out var reverse)
            && reverse.Id == pair.Id && reverse.Active == 1 && reverse.ActivePrefab == second.Prefab
            && reverse.Inactive.Prefab == first.Prefab && reverse.Inactive.Durability == 61.5f
            && reverse.Inactive.Quality == 3, "Entanglement switches forms without averaging stats or reverting active wear");
        first.CustomData["third-party"] = "changed";
        check(reverse.Inactive.CustomData["third-party"] == "данные", "Entanglement snapshots do not alias live custom data");
        check(EntanglementItemCodec.TryReverse(reverse, second, out var back) && back.Active == 0
            && back.Id == pair.Id && back.Inactive.Durability == 19.25f, "Entanglement can return to the original form");
        check(!EntanglementItemCodec.TryReverse(pair, Form("WrongPrefab", 1, 1), out _),
            "Entanglement refuses a mismatched active prefab");
        check(!EntanglementItemCodec.TryDecode("{", out _) && !EntanglementItemCodec.TryDecode("{}", out _)
            && !EntanglementItemCodec.TryDecode(new string('x', EntanglementItemCodec.MaxPayload + 1), out _),
            "Entanglement rejects corrupt and oversized metadata");
        second.CustomData[EntanglementItemCodec.Key] = encoded;
        check(!EntanglementItemCodec.TryEncode(pair, out _), "Entanglement rejects nested weapon pairs");
        second.CustomData.Remove(EntanglementItemCodec.Key);
        second.Durability = float.NaN;
        check(!EntanglementItemCodec.TryEncode(pair, out _), "Entanglement rejects invalid durability");
        second.Durability = 0;
        check(EntanglementItemCodec.TryEncode(pair, out _), "Entanglement preserves broken inactive weapons");
        pair.Version = 2;
        check(!EntanglementItemCodec.TryEncode(pair, out _), "Entanglement refuses unknown payload versions");
        pair.Version = 1;
        pair.Active = 2;
        check(!EntanglementItemCodec.TryEncode(pair, out _), "Entanglement rejects an invalid active index");
    }
}
