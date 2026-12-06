using System;
using System.Globalization;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Server-owned source objects only. No forced ownership acquisition or
    // client-supplied item bytes. Remote-owner prepare/ack is a separate stage.
    internal static class EntanglementWorldPairing
    {
        private static bool busy;
        internal static bool Locked(ZDO zdo) => zdo != null
            && !string.IsNullOrEmpty(zdo.GetString(SorceryZdoKeys.Entanglement.WorldJournal, ""));

        internal static bool ReadyForPickup(ItemDrop item, ZDO zdo)
        {
            if (Locked(zdo)) return false;
            if (zdo == null) return true;
            var id = zdo.GetString(SorceryZdoKeys.Entanglement.WorldCommitted, "");
            if (string.IsNullOrEmpty(id)) return true;
            // A replicated ItemDrop can still hold its old unpaired ItemData.
            // Never expose that snapshot after a server pairing commit.
            if (EntanglementItemPreparation.HasPairIdentity(item.m_itemData, id)) return true;
            try
            {
                var copy = TelekinesisNetworkObject.Item(zdo);
                if (copy == null || !EntanglementItemPreparation.HasPairIdentity(copy, id)) return false;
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

        private static Source Read(ZDOID id, long revision, ZDO character, long playerId)
        {
            var zdo = ZDOMan.instance.GetZDO(id);
            if (zdo == null || !zdo.IsValid() || zdo.GetOwner() != ZNet.GetUID()
                || zdo.DataRevision != revision || Locked(zdo)
                || zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false)
                || TelekinesisNetworkManager.Locked(id) != null || RecallLease.ProtectsOwner(zdo)) return null;
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!prefab || !EntanglementDebugOperations.AllowedPrefab(prefab.name) || !prefab.GetComponent<ItemDrop>()) return null;
            var radius = TelekinesisNetworkObject.Radius(prefab);
            var position = zdo.GetPosition();
            if (!TelekinesisThrowMath.Finite(position) || !TelekinesisThrowMath.Finite(character.GetPosition())
                || Vector3.Distance(position, character.GetPosition()) > EntanglementDebugOperations.Range + radius
                || !TelekinesisPermissions.Allowed(playerId, character.GetPosition(), position, radius)) return null;
            var obj = ZNetScene.instance.FindInstance(id);
            var drop = obj ? obj.GetComponent<ItemDrop>() : null;
            if (obj && !drop || drop && TelekinesisItemLocks.Locked(drop)) return null;
            var data = drop ? drop.m_itemData : TelekinesisNetworkObject.Item(zdo);
            if (data == null || data.m_stack != 1 || data.m_equipped) return null;
            if (!data.m_dropPrefab)
            {
                if (drop) return null;
                data.m_dropPrefab = prefab;
            }
            if (!ReferenceEquals(data.m_dropPrefab, prefab)) return null;
            return new Source { Zdo = zdo, Drop = drop, Data = data };
        }

        internal static EntanglementWorldResult Commit(long peer, Guid operation, ZDOID first, long firstRevision,
            ZDOID second, long secondRevision, ManualLogSource log)
        {
            if (busy || !ZNet.instance || !ZNet.instance.IsServer() || !ZNetScene.instance
                || ZDOMan.instance == null || operation == Guid.Empty || first == second
                || first == ZDOID.None || second == ZDOID.None) return EntanglementWorldResult.Rejected;
            var remote = ZNet.instance.GetPeer(peer);
            if (peer != ZNet.GetUID() && (remote == null || !remote.IsReady())) return EntanglementWorldResult.Rejected;
            var characterId = peer == ZNet.GetUID() ? ZNet.instance.LocalPlayerCharacterID : remote.m_characterID;
            var character = ZDOMan.instance.GetZDO(characterId);
            var playerId = character?.GetLong(ZDOVars.s_playerID, 0) ?? 0;
            if (character == null || !character.IsValid() || character.GetOwner() != peer || playerId == 0
                || character.GetFloat(ZDOVars.s_health, 0) <= 0 || !SorceryAwakeningService.IsPublishedAwakened(character)
                || remote != null && remote.m_playerID != 0 && remote.m_playerID != playerId) return EntanglementWorldResult.Rejected;
            busy = true;
            try
            {
                var a = Read(first, firstRevision, character, playerId);
                var b = Read(second, secondRevision, character, playerId);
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
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldPayload, "");
                        a.Zdo.Set(SorceryZdoKeys.Entanglement.WorldJournal, "");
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
