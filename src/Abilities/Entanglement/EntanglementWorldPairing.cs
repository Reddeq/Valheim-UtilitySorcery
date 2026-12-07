using System;
using System.Globalization;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Commit only after native ownership and the old owner's saved revision
    // have reached the server. No client-supplied item bytes.
    internal static class EntanglementWorldPairing
    {
        private static bool busy;
        internal static bool JournalLocked(ZDO zdo) => zdo != null
            && !string.IsNullOrEmpty(zdo.GetString(SorceryZdoKeys.Entanglement.WorldJournal, ""));
        internal static bool Locked(ZDO zdo) => JournalLocked(zdo) || EntanglementPairDelivery.ConsumedReceipt(zdo)
            || EntanglementPrepareLease.Read(zdo, out _);

        internal static bool ReadyForPickup(ItemDrop item, ZDO zdo)
        {
            if (Locked(zdo)) return false;
            if (zdo == null) return true;
            var id = zdo.GetString(SorceryZdoKeys.Entanglement.WorldCommitted, "");
            if (string.IsNullOrEmpty(id)) return true;
            // A replicated ItemDrop can still hold its old unpaired ItemData.
            // Never expose that snapshot after a server pairing commit.
            bool ordinary = id == EntanglementRecoveryRules.Ordinary;
            if (ordinary ? EntanglementItemPreparation.IsOrdinaryWeapon(item.m_itemData, EntanglementDebugOperations.AllowedPrefab)
                : EntanglementItemPreparation.HasPairIdentity(item.m_itemData, id)) return true;
            try
            {
                var copy = TelekinesisNetworkObject.Item(zdo);
                if (copy == null) return false;
                if (!copy.m_dropPrefab) copy.m_dropPrefab = TelekinesisNetworkObject.Prefab(zdo);
                if (ordinary ? !EntanglementItemPreparation.IsOrdinaryWeapon(copy, EntanglementDebugOperations.AllowedPrefab)
                    : !EntanglementItemPreparation.HasPairIdentity(copy, id)) return false;
                item.m_itemData = copy;
                return true;
            }
            catch { return false; }
        }

        private static string Journal(string role, string operation, ZDOID other) =>
            string.Join("|", role, operation, other.UserID.ToString(CultureInfo.InvariantCulture),
                other.ID.ToString(CultureInfo.InvariantCulture));

        private sealed class Source
        {
            internal ZDO Zdo;
            internal ItemDrop Drop;
            internal ItemDrop.ItemData Data;
            internal void Save(ItemDrop.ItemData data)
            {
                if (!Zdo.IsValid() || !Zdo.IsOwner()) throw new InvalidOperationException("Pair source ownership changed.");
                if (Drop) Drop.m_itemData = data;
                ItemDrop.SaveToZDO(data, Zdo);
            }
            internal void Sync() => ZDOMan.instance.ForceSendZDO(Zdo.m_uid);
        }

        internal static bool Identity(long peer, out ZDO character, out long playerId)
        {
            character = null; playerId = 0;
            if (!ZNet.instance || !ZNet.instance.IsServer() || ZDOMan.instance == null) return false;
            var remote = ZNet.instance.GetPeer(peer);
            if (peer != ZNet.GetUID() && (remote == null || !remote.IsReady())) return false;
            var characterId = peer == ZNet.GetUID() ? ZNet.instance.LocalPlayerCharacterID : remote.m_characterID;
            character = ZDOMan.instance.GetZDO(characterId);
            playerId = character?.GetLong(ZDOVars.s_playerID, 0) ?? 0;
            return character != null && character.IsValid() && character.GetOwner() == peer && playerId != 0
                && character.GetFloat(ZDOVars.s_health, 0) > 0 && SorceryAwakeningService.IsPublishedAwakened(character)
                && character.GetBool(SorceryZdoKeys.Entanglement.Learned, false)
                && (remote == null || remote.m_playerID == 0 || remote.m_playerID == playerId);
        }

        internal static bool EligibleSource(ZDO zdo, ZDO character, long playerId, Guid operation = default)
        {
            if (zdo == null || !zdo.IsValid() || zdo.GetOwner() == 0 || JournalLocked(zdo) || EntanglementPairDelivery.ConsumedReceipt(zdo)
                || EntanglementPrepareLease.Read(zdo, out var lease) && lease.Operation != operation
                || zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false)
                || TelekinesisNetworkManager.Locked(zdo.m_uid) != null || RecallLease.ProtectsOwner(zdo)) return false;
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!prefab || !EntanglementDebugOperations.AllowedPrefab(prefab.name) || !prefab.GetComponent<ItemDrop>()) return false;
            var radius = TelekinesisNetworkObject.Radius(prefab);
            var position = zdo.GetPosition();
            return character != null && TelekinesisThrowMath.Finite(position) && TelekinesisThrowMath.Finite(character.GetPosition())
                && Vector3.Distance(position, character.GetPosition()) <= EntanglementDebugOperations.Range + radius
                && TelekinesisPermissions.Allowed(playerId, character.GetPosition(), position, radius);
        }

        private static Source Read(ZDOID id, long revision, ZDO character, long playerId, Guid operation)
        {
            var zdo = ZDOMan.instance.GetZDO(id);
            if (!EligibleSource(zdo, character, playerId, operation)
                || !EntanglementPrepareLease.RevisionReady(zdo.GetOwner(), ZNet.GetUID(), zdo.DataRevision, revision)
                || !EntanglementPrepareLease.Matches(zdo, operation, ZNet.GetUID())) return null;
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            var obj = ZNetScene.instance.FindInstance(id);
            var drop = obj ? obj.GetComponent<ItemDrop>() : null;
            if (obj && !drop) return null;
            // A server-side loaded replica may still contain the old owner's
            // pre-transfer snapshot. The acknowledged native ZDO is authoritative.
            var data = TelekinesisNetworkObject.Item(zdo);
            if (data == null || data.m_stack != 1 || data.m_equipped) return null;
            data.m_dropPrefab = prefab;
            return new Source { Zdo = zdo, Drop = drop, Data = data };
        }

        internal static EntanglementWorldResult Commit(long peer, Guid operation, ZDOID first, long firstRevision,
            ZDOID second, long secondRevision, ManualLogSource log)
        {
            if (busy || !ZNet.instance || !ZNet.instance.IsServer() || !ZNetScene.instance
                || ZDOMan.instance == null || operation == Guid.Empty || first == second
                || first == ZDOID.None || second == ZDOID.None) return EntanglementWorldResult.Rejected;
            if (!Identity(peer, out var character, out var playerId)) return EntanglementWorldResult.Rejected;
            busy = true;
            try
            {
                var a = Read(first, firstRevision, character, playerId, operation);
                var b = Read(second, secondRevision, character, playerId, operation);
                if (a == null || b == null || !EntanglementItemPreparation.TryPreparePair(a.Data, b.Data,
                    EntanglementDebugOperations.AllowedPrefab, out var carrier)
                    || !EntanglementItemPreparation.TryPairToken(carrier, out var payload, out var pairId))
                    return EntanglementWorldResult.Rejected;
                var receipt = b.Data.Clone();
                if (receipt == null || ReferenceEquals(receipt, b.Data)) return EntanglementWorldResult.Rejected;
                receipt.m_stack = 0; receipt.m_equipped = false;
                var op = operation.ToString("N");
                var result = EntanglementWorldTransaction.Execute(
                    () =>
                    {
                        // Persist enough metadata to diagnose/recover the pair
                        // if a save captures an interrupted operation. A pending
                        // journal never expires into a second pickup opportunity.
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, Journal("A", op, second));
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldPayload, payload);
                        b.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, Journal("B", op, first));
                        a.Sync(); b.Sync();
                    },
                    () => { b.Save(receipt); b.Sync(); },
                    () => { a.Save(carrier); a.Sync(); },
                    () =>
                    {
                        // Only after the pair has been saved may the second
                        // object become permanently spent.
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldCommitted, pairId);
                        b.Zdo.Set(SorceryZdoKeys.Telekinesis.Spent, true);
                        b.Sync();
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, "");
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldPayload, "");
                        a.Sync();
                    },
                    () => { a.Save(a.Data); a.Sync(); },
                    () => { b.Save(b.Data); b.Sync(); },
                    () =>
                    {
                        // Both originals have been restored. Persist the
                        // rollback outcome before exposing either world item.
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldCommitted, EntanglementRecoveryRules.Ordinary);
                        b.Zdo.Set(SorceryZdoKeys.Entanglement.WorldCommitted, EntanglementRecoveryRules.Ordinary);
                        a.Sync(); b.Sync();
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, "");
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldPayload, "");
                        b.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, "");
                        a.Sync(); b.Sync();
                    },
                    () =>
                    {
                        if (b.Drop) ZNetScene.instance.Destroy(b.Drop.gameObject);
                        else ZDOMan.instance.DestroyZDO(b.Zdo);
                    },
                    error => log.LogError("[Entanglement] World transaction " + op + ": " + error));
                log.LogInfo("[Entanglement] Server pair " + op + ": " + result);
                return result;
            }
            finally { busy = false; }
        }
    }
}
