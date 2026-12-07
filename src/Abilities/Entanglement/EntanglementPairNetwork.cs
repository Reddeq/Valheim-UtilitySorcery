using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // A request contains two native IDs and their observed revisions, never
    // item data or a proposed result. A reply is cosmetic/accounting only.
    internal sealed class EntanglementPairNetwork : MonoBehaviour
    {
        private sealed class Pending
        {
            internal Guid Id;
            internal Player Player;
            internal ZDOID First;
            internal long Server;
            internal float Deadline;
            internal Action<EntanglementWorldResult> Completed;
        }
        private sealed class Receipt
        {
            internal Guid Id;
            internal EntanglementWorldResult Result;
            internal EntanglementPairDelivery.Offer Delivery;
            internal float At;
        }
        private sealed class Source
        {
            internal ZDOID Id;
            internal long Owner, Observed, Prepared = -1;
        }
        private sealed class Transfer
        {
            internal Guid Id;
            internal long Peer;
            internal float Deadline;
            internal long Until;
            internal Source First, Second;
        }
        private readonly Dictionary<long, Transfer> transfers = new Dictionary<long, Transfer>();
        private readonly EntanglementWorldRecovery recovery = new EntanglementWorldRecovery();
        private readonly EntanglementPairDelivery delivery = new EntanglementPairDelivery();
        private static EntanglementPairNetwork current;
        private ZRoutedRpc router;
        private readonly Dictionary<long, Receipt> receipts = new Dictionary<long, Receipt>();
        private readonly List<long> stale = new List<long>();
        private Pending pending;
        private ManualLogSource log;
        private SorceryPersistence progression;
        private float pruneAt;
        private static long Server => !ZNet.instance ? 0 : ZNet.instance.IsServer()
            ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
        internal static bool Ready => current && current.isActiveAndEnabled && current.router != null
            && ZNet.instance && ZNetScene.instance && Server != 0;
        internal static bool Busy => current && (current.pending != null || current.delivery.Pending);
        internal static bool CanPrepare(ZDO zdo) => Ready && zdo != null && zdo.IsValid()
            && zdo.GetOwner() != 0 && !EntanglementWorldPairing.Locked(zdo);
        internal void Initialize(ManualLogSource logger, SorceryPersistence state)
        { current = this; log = logger; progression = state; }

        private bool Learned(Player player) => progression != null && PlayerAuthority.IsLocalOwner(player)
            && progression.IsAwakened(player) && progression.LearnedLevel(player, AbilityIds.Entanglement) >= 0;

        private void PublishLearned(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            bool learned = Learned(player);
            if (zdo.GetBool(SorceryZdoKeys.Entanglement.Learned, false) == learned) return;
            zdo.Set(SorceryZdoKeys.Entanglement.Learned, learned);
            ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
        }

        private void Update()
        {
            var next = ZNet.instance && ZNetScene.instance ? ZRoutedRpc.instance : null;
            if (router != next)
            {
                Finish(EntanglementWorldResult.Uncertain);
                delivery.Reset();
                receipts.Clear(); transfers.Clear(); router = next;
                if (router != null)
                {
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairRequest, ReceiveRequest);
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairReply, ReceiveReply);
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairPrepare, ReceivePrepare);
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairPrepared, ReceivePrepared);
                }
            }
            if (Ready) PublishLearned(Player.m_localPlayer);
            if (Ready && ZNet.instance.IsServer())
            {
                TickTransfers();
                try { recovery.Tick(log); }
                catch (Exception error) { log.LogError("[Entanglement] Recovery tick failed: " + error.Message); }
            }
            try { delivery.Tick(log); }
            catch (Exception error) { log.LogWarning("[Entanglement] Delivery tick stopped: " + error.Message); delivery.Reset(); }
            if (pending != null && Time.realtimeSinceStartup > pending.Deadline)
                Finish(EntanglementWorldResult.Uncertain);
            if (Time.realtimeSinceStartup < pruneAt) return;
            pruneAt = Time.realtimeSinceStartup + 5f;
            stale.Clear();
            foreach (var pair in receipts)
                if (Time.realtimeSinceStartup - pair.Value.At > 120f
                    || !ZNet.instance || pair.Key != ZNet.GetUID() && ZNet.instance.GetPeer(pair.Key) == null)
                    stale.Add(pair.Key);
            foreach (var peer in stale) receipts.Remove(peer);
        }

        internal static bool Request(Player player, ZNetView a, ZNetView b, Action<EntanglementWorldResult> completed)
        {
            if (!Ready || Busy || !current.Learned(player)
                || !a || !b || !a.IsValid() || !b.IsValid() || a == b
                || !CanPrepare(a.GetZDO()) || !CanPrepare(b.GetZDO())) return false;
            current.PublishLearned(player);
            var id = Guid.NewGuid();
            var server = Server;
            var packet = new ZPackage();
            packet.Write(id.ToString("N")); packet.Write(a.GetZDO().m_uid); packet.Write((long)a.GetZDO().DataRevision);
            packet.Write(b.GetZDO().m_uid); packet.Write((long)b.GetZDO().DataRevision);
            current.pending = new Pending { Id = id, Server = server, Player = player, First = a.GetZDO().m_uid,
                Deadline = Time.realtimeSinceStartup + 12f, Completed = completed };
            try
            {
                if (ZNet.instance.IsServer()) { packet.SetPos(0); current.ReceiveRequest(ZNet.GetUID(), packet); }
                else current.router.InvokeRoutedRPC(server, SorceryRpcIds.Entanglement.PairRequest, packet);
            }
            catch (Exception error)
            {
                // A failed send can be ambiguous. Never retry automatically
                // or refund a request which might have committed.
                current.log.LogWarning("[Entanglement] Pair request uncertain: " + error);
                current.Finish(EntanglementWorldResult.Uncertain);
            }
            return true;
        }

        private void ReceiveRequest(long sender, ZPackage packet)
        {
            if (!Ready || !ZNet.instance.IsServer() || sender == 0 || packet.Size() > 256) return;
            Guid id;
            ZDOID a, b;
            long ar, br;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out id) || id == Guid.Empty) return;
                a = packet.ReadZDOID(); ar = packet.ReadLong(); b = packet.ReadZDOID(); br = packet.ReadLong();
            }
            catch { return; }
            if (sender != ZNet.GetUID() && ZNet.instance.GetPeer(sender) == null) return;
            if (receipts.TryGetValue(sender, out var old))
            {
                if (old.Id == id) { Reply(sender, id, old.Result, old.Delivery); return; }
                if (Time.realtimeSinceStartup - old.At < .5f) { Reply(sender, id, EntanglementWorldResult.Rejected); return; }
            }
            if (transfers.TryGetValue(sender, out var active))
            {
                if (active.Id != id) Reply(sender, id, EntanglementWorldResult.Rejected);
                return;
            }
            if (transfers.Count >= 24 || a == b || a == ZDOID.None || b == ZDOID.None
                || ar < 0 || br < 0 || !EntanglementWorldPairing.Identity(sender, out var character, out var playerId))
            { Remember(sender, id, EntanglementWorldResult.Rejected); return; }
            var za = ZDOMan.instance.GetZDO(a); var zb = ZDOMan.instance.GetZDO(b);
            if (!EntanglementWorldPairing.EligibleSource(za, character, playerId)
                || !EntanglementWorldPairing.EligibleSource(zb, character, playerId)
                || za.DataRevision < ar || zb.DataRevision < br || Reserved(a) || Reserved(b)
                || !ConnectedOwner(za.GetOwner()) || !ConnectedOwner(zb.GetOwner()))
            { Remember(sender, id, EntanglementWorldResult.Rejected); return; }
            var transfer = new Transfer { Id = id, Peer = sender, Deadline = Time.realtimeSinceStartup + 6f,
                Until = EntanglementPrepareLease.Now + EntanglementPrepareLease.Lifetime,
                First = new Source { Id = a, Owner = za.GetOwner(), Observed = ar },
                Second = new Source { Id = b, Owner = zb.GetOwner(), Observed = br } };
            transfers.Add(sender, transfer);
            try
            {
                Prepare(transfer, transfer.First);
                if (transfers.ContainsKey(sender)) Prepare(transfer, transfer.Second);
            }
            catch (Exception error)
            {
                log.LogWarning("[Entanglement] Prepare dispatch failed: " + error);
                Complete(transfer, EntanglementWorldResult.Rejected);
            }
        }

        private bool Reserved(ZDOID id)
        {
            foreach (var transfer in transfers.Values)
                if (transfer.First.Id == id || transfer.Second.Id == id) return true;
            return false;
        }

        private static bool ConnectedOwner(long owner) => owner == ZNet.GetUID()
            || ZNet.instance.GetPeer(owner)?.IsReady() == true;

        private void Prepare(Transfer transfer, Source source)
        {
            var packet = new ZPackage();
            packet.Write(transfer.Id.ToString("N")); packet.Write(source.Id);
            packet.Write(source.Observed); packet.Write(transfer.Until);
            if (source.Owner == ZNet.GetUID())
            { packet.SetPos(0); ReceivePrepare(ZNet.GetUID(), packet); }
            else router.InvokeRoutedRPC(source.Owner, SorceryRpcIds.Entanglement.PairPrepare, packet);
        }

        private void ReceivePrepare(long sender, ZPackage packet)
        {
            if (!Ready || sender != Server || packet.Size() > 160) return;
            Guid id; ZDOID objectId; long observed, until;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out id) || id == Guid.Empty) return;
                objectId = packet.ReadZDOID(); observed = packet.ReadLong(); until = packet.ReadLong();
            }
            catch { return; }
            var lease = new EntanglementPrepareLease(id, sender, until);
            if (!lease.Fresh(EntanglementPrepareLease.Now)) return;
            var zdo = ZDOMan.instance.GetZDO(objectId);
            long revision = -1;
            try
            {
                if (zdo != null && zdo.IsValid() && zdo.IsOwner() && zdo.DataRevision >= observed
                    && !EntanglementWorldPairing.Locked(zdo)
                    && !zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent, false)
                    && TelekinesisNetworkManager.Locked(objectId) == null && !RecallLease.ProtectsOwner(zdo))
                {
                    var prefab = TelekinesisNetworkObject.Prefab(zdo);
                    var obj = ZNetScene.instance.FindInstance(objectId);
                    var drop = obj ? obj.GetComponent<ItemDrop>() : null;
                    var data = drop ? drop.m_itemData : TelekinesisNetworkObject.Item(zdo);
                    // A remote owner must acknowledge its actual loaded drop.
                    // An unsimulated object is accepted only from the server.
                    if (prefab && EntanglementDebugOperations.AllowedPrefab(prefab.name)
                        && (drop || !obj && ZNet.instance.IsServer()) && data != null
                        && data.m_stack == 1 && !data.m_equipped
                        && (!drop || !TelekinesisItemLocks.Locked(drop)))
                    {
                        if (drop) ItemDrop.SaveToZDO(data, zdo);
                        zdo.Set(SorceryZdoKeys.Entanglement.WorldPrepare, lease.Encode());
                        revision = zdo.DataRevision;
                        if (zdo.GetOwner() != sender) EntanglementPrepareLease.Yield(zdo, sender);
                        else ZDOMan.instance.ForceSendZDO(objectId);
                        if (zdo.GetOwner() != sender) revision = -1;
                    }
                }
            }
            catch (Exception error)
            {
                revision = -1;
                log.LogWarning("[Entanglement] Old owner prepare failed: " + error);
            }
            var reply = new ZPackage(); reply.Write(id.ToString("N")); reply.Write(objectId); reply.Write(revision);
            if (ZNet.instance.IsServer()) { reply.SetPos(0); ReceivePrepared(ZNet.GetUID(), reply); }
            else router.InvokeRoutedRPC(sender, SorceryRpcIds.Entanglement.PairPrepared, reply);
        }

        private void ReceivePrepared(long sender, ZPackage packet)
        {
            if (!Ready || !ZNet.instance.IsServer() || packet.Size() > 128) return;
            Guid id; ZDOID objectId; long revision;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out id)) return;
                objectId = packet.ReadZDOID(); revision = packet.ReadLong();
            }
            catch { return; }
            Transfer transfer = null;
            foreach (var candidate in transfers.Values)
                if (candidate.Id == id) { transfer = candidate; break; }
            if (transfer == null) return;
            var source = transfer.First.Id == objectId ? transfer.First : transfer.Second.Id == objectId ? transfer.Second : null;
            if (source == null || source.Owner != sender || source.Prepared >= 0) return;
            if (revision < source.Observed || revision > uint.MaxValue)
            { Complete(transfer, EntanglementWorldResult.Rejected); return; }
            source.Prepared = revision;
            ZDOMan.instance.RequestZDO(objectId);
        }

        private void TickTransfers()
        {
            foreach (var transfer in new List<Transfer>(transfers.Values))
            {
                if (!transfers.ContainsKey(transfer.Peer)) continue;
                if (Time.realtimeSinceStartup > transfer.Deadline
                    || !EntanglementWorldPairing.Identity(transfer.Peer, out _, out _))
                { Complete(transfer, EntanglementWorldResult.Rejected); continue; }
                if (!Prepared(transfer, transfer.First) || !Prepared(transfer, transfer.Second)) continue;
                EntanglementWorldResult result;
                try
                {
                    result = EntanglementWorldPairing.Commit(transfer.Peer, transfer.Id, transfer.First.Id,
                        transfer.First.Prepared, transfer.Second.Id, transfer.Second.Prepared, log);
                }
                catch (Exception error)
                {
                    log.LogError("[Entanglement] Server pair uncertain: " + error);
                    result = EntanglementWorldResult.Uncertain;
                }
                Complete(transfer, result);
            }
        }

        private static bool Prepared(Transfer transfer, Source source)
        {
            var zdo = ZDOMan.instance.GetZDO(source.Id);
            return zdo != null && zdo.IsValid()
                && EntanglementPrepareLease.RevisionReady(zdo.GetOwner(), ZNet.GetUID(), zdo.DataRevision, source.Prepared)
                && EntanglementPrepareLease.Matches(zdo, transfer.Id, ZNet.GetUID());
        }

        private void Complete(Transfer transfer, EntanglementWorldResult result)
        {
            if (!transfers.TryGetValue(transfer.Peer, out var active) || !ReferenceEquals(active, transfer)) return;
            transfers.Remove(transfer.Peer);
            if (result == EntanglementWorldResult.Uncertain)
            { recovery.Track(transfer.First.Id); recovery.Track(transfer.Second.Id); }
            // Optional delivery cannot undo a committed pair. Keep the
            // first reservation only if its exact native handover succeeded.
            EntanglementPairDelivery.Offer offer = default;
            if (result == EntanglementWorldResult.Committed)
                try { offer = EntanglementPairDelivery.TryOffer(transfer.Peer, transfer.Id, transfer.First.Id, log); }
                catch (Exception error) { log.LogWarning("[Entanglement] Pair committed; delivery offer unavailable: " + error.Message); }
            foreach (var source in new[] { transfer.First, transfer.Second })
            {
                if (offer.Valid && source == transfer.First) continue;
                try { EntanglementPrepareLease.Release(ZDOMan.instance.GetZDO(source.Id), transfer.Id); }
                catch (Exception error) { log.LogWarning("[Entanglement] Prepare release deferred to expiry: " + error.Message); }
            }
            Remember(transfer.Peer, transfer.Id, result, offer);
        }

        private void Remember(long peer, Guid id, EntanglementWorldResult result, EntanglementPairDelivery.Offer offer = default)
        {
            receipts[peer] = new Receipt { Id = id, Result = result, Delivery = offer, At = Time.realtimeSinceStartup };
            try { Reply(peer, id, result, offer); }
            catch (Exception error) { log.LogWarning("[Entanglement] Pair reply unavailable: " + error.Message); }
        }

        private void Reply(long peer, Guid id, EntanglementWorldResult result, EntanglementPairDelivery.Offer offer = default)
        {
            var packet = new ZPackage(); packet.Write(id.ToString("N")); packet.Write((int)result);
            packet.Write(offer.Valid);
            if (offer.Valid) { packet.Write(offer.Pair); packet.Write(offer.Revision); }
            if (peer == ZNet.GetUID()) { packet.SetPos(0); ReceiveReply(peer, packet); }
            else router.InvokeRoutedRPC(peer, SorceryRpcIds.Entanglement.PairReply, packet);
        }

        private void ReceiveReply(long sender, ZPackage packet)
        {
            if (pending == null || sender != pending.Server || sender != Server || packet.Size() > 128) return;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out var id) || id != pending.Id) return;
                var result = packet.ReadInt();
                if (result < 0 || result > (int)EntanglementWorldResult.Uncertain) return;
                var hasDelivery = packet.ReadBool();
                if (hasDelivery)
                {
                    var offer = new EntanglementPairDelivery.Offer(packet.ReadString(), packet.ReadLong());
                    if (result == (int)EntanglementWorldResult.Committed && offer.Valid)
                        delivery.Begin(pending.Player, pending.Id, pending.First, pending.Server, offer);
                }
                Finish((EntanglementWorldResult)result);
            }
            catch (Exception error) { log.LogWarning("[Entanglement] Invalid pair reply: " + error.Message); }
        }

        private void Finish(EntanglementWorldResult result)
        {
            var previous = pending; pending = null;
            if (previous == null) return;
            try { previous.Completed?.Invoke(result); }
            catch (Exception error) { log?.LogWarning("[Entanglement] Pair completion callback failed: " + error); }
        }
        private void OnDestroy() { delivery.Reset(); Finish(EntanglementWorldResult.Uncertain); if (current == this) current = null; router = null; }
    }
}
