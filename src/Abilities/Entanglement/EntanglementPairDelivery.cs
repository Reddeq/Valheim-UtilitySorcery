using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Pairing is already committed before delivery is offered. Delivery is
    // optional: a timeout or full inventory leaves the exact world item.
    internal sealed class EntanglementPairDelivery
    {
        internal readonly struct Offer
        {
            internal readonly string Pair;
            internal readonly long Revision;
            internal Offer(string pair, long revision) { Pair = pair; Revision = revision; }
            internal bool Valid => Guid.TryParseExact(Pair, "N", out var id)
                && id != Guid.Empty && Revision >= 0 && Revision <= uint.MaxValue;
        }

        private Player player;
        private ZDOID objectId;
        private Guid operation;
        private long server;
        private Offer offer;
        private float deadline;
        internal bool Pending => operation != Guid.Empty;

        internal static bool ConsumedReceipt(ZDO zdo) => zdo != null
            && !string.IsNullOrEmpty(zdo.GetString(SorceryZdoKeys.Entanglement.WorldDeliveryConsumed, ""));

        internal static bool CanAccept(bool owner, bool exactOperation, bool exactPair, long revision, long minimum,
            bool locked, bool spent, int stack) => owner && exactOperation && exactPair
            && minimum >= 0 && revision >= minimum && !locked && !spent && stack == 1;

        internal static Offer TryOffer(long peer, Guid operation, ZDOID objectId, ManualLogSource log)
        {
            if (!EntanglementWorldPairing.Identity(peer, out var character, out var playerId)) return default;
            var zdo = ZDOMan.instance.GetZDO(objectId);
            if (zdo == null || !zdo.IsValid() || !zdo.IsOwner()
                || EntanglementWorldPairing.JournalLocked(zdo) || ConsumedReceipt(zdo)
                || !EntanglementPrepareLease.Matches(zdo, operation, ZNet.GetUID())
                || zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false)
                || !EntanglementWorldPairing.EligibleSource(zdo, character, playerId, operation)) return default;
            var id = zdo.GetString(SorceryZdoKeys.Entanglement.WorldCommitted, "");
            var data = TelekinesisNetworkObject.Item(zdo);
            if (data == null || data.m_stack != 1) return default;
            data.m_dropPrefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!EntanglementItemPreparation.HasPairIdentity(data, id)) return default;
            // Keep the reservation through the ownership/revision barrier.
            // If the offer is lost, expiry permits normal pickup of the pair.
            var lease = new EntanglementPrepareLease(operation, ZNet.GetUID(),
                EntanglementPrepareLease.Now + EntanglementPrepareLease.Lifetime);
            zdo.Set(SorceryZdoKeys.Entanglement.WorldPrepare, lease.Encode());
            var revision = zdo.DataRevision;
            if (zdo.GetOwner() != peer) EntanglementPrepareLease.Yield(zdo, peer);
            else ZDOMan.instance.ForceSendZDO(objectId);
            if (zdo.GetOwner() != peer) return default;
            log.LogInfo("[Entanglement] Offered committed pair for inventory delivery: " + id);
            return new Offer(id, revision);
        }

        internal void Begin(Player recipient, Guid id, ZDOID first, long serverPeer, Offer value)
        {
            if (!recipient || id == Guid.Empty || first == ZDOID.None || serverPeer == 0 || !value.Valid) return;
            player = recipient; operation = id; objectId = first; server = serverPeer; offer = value;
            deadline = Time.realtimeSinceStartup + 6f;
            ZDOMan.instance?.RequestZDO(first);
        }

        internal void Reset()
        {
            player = null; operation = Guid.Empty; objectId = ZDOID.None; server = 0; offer = default;
        }

        private void Release(ManualLogSource log)
        {
            try { EntanglementPrepareLease.Release(ZDOMan.instance?.GetZDO(objectId), operation); }
            catch (Exception error) { log.LogWarning("[Entanglement] Delivery lease will expire: " + error.Message); }
            finally { Reset(); }
        }

        internal void Tick(ManualLogSource log)
        {
            if (!Pending) return;
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || player.IsDead() || player.IsTeleporting() || Time.realtimeSinceStartup > deadline)
            { Release(log); return; }
            var zdo = ZDOMan.instance?.GetZDO(objectId);
            if (zdo == null || !zdo.IsValid() || !zdo.IsOwner() || zdo.DataRevision < offer.Revision) return;
            if (!EntanglementPrepareLease.Matches(zdo, operation, server)) return;
            var obj = ZNetScene.instance ? ZNetScene.instance.FindInstance(objectId) : null;
            var drop = obj ? obj.GetComponent<ItemDrop>() : null;
            if (!drop) return;
            var view = drop.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || !ReferenceEquals(view.GetZDO(), zdo)) return;
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!prefab || !EntanglementDebugOperations.AllowedPrefab(prefab.name)
                || Vector3.Distance(player.transform.position, zdo.GetPosition()) > EntanglementDebugOperations.Range + TelekinesisNetworkObject.Radius(prefab)
                || !TelekinesisPermissions.Allowed(player.GetPlayerID(), player.transform.position, zdo.GetPosition(), TelekinesisNetworkObject.Radius(prefab)))
            { Release(log); return; }
            var data = TelekinesisNetworkObject.Item(zdo);
            if (data == null) { Release(log); return; }
            data.m_dropPrefab = prefab;
            var exact = zdo.GetString(SorceryZdoKeys.Entanglement.WorldCommitted, "") == offer.Pair
                && EntanglementItemPreparation.HasPairIdentity(data, offer.Pair);
            if (!CanAccept(zdo.IsOwner(), true, exact, zdo.DataRevision, offer.Revision,
                EntanglementWorldPairing.JournalLocked(zdo) || ConsumedReceipt(zdo) || RecallLease.ProtectsOwner(zdo)
                    || TelekinesisNetworkManager.Locked(objectId) != null,
                zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false), data.m_stack))
            { Release(log); return; }
            // Refresh the loaded native item from the acknowledged server
            // revision before any inventory call (the old replica is stale).
            drop.m_itemData = data;
            var receipt = operation.ToString("N");
            try
            {
                bool moved = RecallTransfer.TryTransfer(player, drop, new Vector2i(-1, -1), log, inventoryQuickThrow: true,
                    beforeConsume: () =>
                    {
                        zdo.Set(SorceryZdoKeys.Entanglement.WorldDeliveryConsumed, receipt);
                        ZDOMan.instance.ForceSendZDO(zdo.m_uid);
                    },
                    afterRestore: () =>
                    {
                        zdo.Set(SorceryZdoKeys.Entanglement.WorldDeliveryConsumed, "");
                        ZDOMan.instance.ForceSendZDO(zdo.m_uid);
                    },
                    beforeDestroy: () =>
                    {
                        zdo.Set(SorceryZdoKeys.Telekinesis.Spent, true);
                        ZDOMan.instance.ForceSendZDO(zdo.m_uid);
                    });
                if (moved) log.LogInfo("[Entanglement] Committed pair delivered to inventory.");
                else if (ConsumedReceipt(zdo)) log.LogWarning("[Entanglement] Inventory receipt uncertain; world shell remains locked.");
                else log.LogInfo("[Entanglement] Inventory delivery unavailable; paired weapon remains on the ground.");
            }
            catch (Exception error) { log.LogWarning("[Entanglement] Delivery stopped: " + error); }
            finally { Release(log); }
        }
    }
}
