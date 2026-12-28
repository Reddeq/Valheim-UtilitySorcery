using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Native creature owner reports a death; the world server validates the
    // stored award and addresses a receipt to the killer's character owner.
    // The local owner alone can mutate its progression. This follows Valheim's
    // existing trusted peer simulation model, not anti-cheat against modified clients.
    internal sealed class CreatureKnowledgeNetwork : MonoBehaviour
    {
        private sealed class Grant
        {
            internal ZDOID Character;
            internal long Peer;
            internal int Amount;
            internal float Expires, NextSend;
            internal bool Acknowledged;
        }

        private const float ReceiptLifetime = 120f, Retry = .75f;
        private const int MaximumPending = 4096;
        private readonly Dictionary<string, Grant> grants = new Dictionary<string, Grant>(StringComparer.Ordinal);
        private readonly List<string> expired = new List<string>();
        private ZRoutedRpc router;
        private SorceryPersistence persistence;
        private ManualLogSource log;
        private long world;
        private float nextPoll, nextWarning;
        private long Server => ZNet.instance && ZNet.instance.IsServer() ? ZNet.GetUID()
            : ZNet.instance?.GetServerPeer()?.m_uid ?? 0;

        internal void Initialize(SorceryPersistence state, ManualLogSource logger)
        {
            persistence = state; log = logger;
            CreatureKnowledgeRewards.Install(this, logger);
        }

        private bool Ready()
        {
            if (!isActiveAndEnabled || persistence == null || !ZNet.instance || !ZNetScene.instance
                || ZDOMan.instance == null || ZRoutedRpc.instance == null)
            { router = null; grants.Clear(); return false; }
            var uid = ZNet.instance.GetWorldUID();
            if (router != ZRoutedRpc.instance)
            {
                grants.Clear(); router = ZRoutedRpc.instance;
                router.Register<ZPackage>(SorceryRpcIds.CreatureKnowledge.Claim, ReceiveClaim);
                router.Register<ZPackage>(SorceryRpcIds.CreatureKnowledge.Grant, ReceiveGrant);
                router.Register<ZPackage>(SorceryRpcIds.CreatureKnowledge.Ack, ReceiveAck);
            }
            if (world != uid) { world = uid; grants.Clear(); }
            return Server != 0;
        }

        internal void Claim(ZNetView creature, ZDOID player, string receipt, int amount)
        {
            if (!Ready() || !creature || !creature.IsValid() || !creature.IsOwner()
                || !CreatureKnowledgeRules.ValidGrant(amount, receipt)) return;
            var id = creature.GetZDO().m_uid;
            if (ZNet.instance.IsServer())
            {
                Accept(ZNet.GetUID(), id, player, receipt, amount);
                return;
            }
            // Called from OnDeath before the native ZDO is destroyed. Routed
            // RPC and native destroy use the same reliable peer connection.
            var packet = new ZPackage();
            packet.Write(world); packet.Write(id); packet.Write(player);
            packet.Write(receipt); packet.Write(amount);
            router.InvokeRoutedRPC(Server, SorceryRpcIds.CreatureKnowledge.Claim, packet);
        }

        private void ReceiveClaim(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer() || packet.Size() > 256) return;
            try
            {
                if (!Ready() || packet.ReadLong() != world || ZNet.instance.GetPeer(sender) == null) return;
                var creature = packet.ReadZDOID(); var player = packet.ReadZDOID();
                var receipt = packet.ReadString(); int amount = packet.ReadInt();
                Accept(sender, creature, player, receipt, amount);
            }
            catch (Exception error) { Warn(error); }
        }

        private void Accept(long sender, ZDOID creature, ZDOID player, string receipt, int amount)
        {
            if (!CreatureKnowledgeRules.ValidGrant(amount, receipt) || grants.ContainsKey(receipt)
                || grants.Count >= MaximumPending || player == creature) return;
            var source = ZDOMan.instance.GetZDO(creature);
            // Validate native owner AND the ZDO's frozen reward, never trust an
            // arbitrary reward amount, flag, or receipt in a client packet.
            if (source == null || source.GetOwner() != sender
                || !CreatureModifierRules.IsModified(source.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0))
                || source.GetInt(SorceryZdoKeys.CreatureModifiers.Knowledge, -1) != amount
                || source.GetString(SorceryZdoKeys.CreatureModifiers.KnowledgeReceipt, "") != receipt)
            {
                Warn(new InvalidOperationException("Creature death claim did not match the replicated reward."));
                return;
            }
            // None is the owner-reported native mob kill sentinel. The source
            // has already been validated; choose a living, awakened recipient
            // on the server, not from arbitrary local client candidates.
            if (player == ZDOID.None) player = NearestAwakened(source.GetPosition());
            if (player == ZDOID.None) return;
            var recipient = ZDOMan.instance.GetZDO(player);
            long peer = Recipient(player);
            if (recipient == null || peer == 0 || recipient.GetOwner() != peer
                || !(peer == ZNet.GetUID() ? persistence.IsAwakened(Player.m_localPlayer)
                    : SorceryAwakeningService.IsPublishedAwakened(recipient))) return;
            var grant = new Grant { Character = player, Peer = peer, Amount = amount,
                Expires = Time.realtimeSinceStartup + ReceiptLifetime };
            grants.Add(receipt, grant);
            SendGrant(receipt, grant, Time.realtimeSinceStartup);
        }

        private ZDOID NearestAwakened(Vector3 origin)
        {
            if (!CreatureModifierRules.Finite(origin)) return ZDOID.None;
            ZDOID best = ZDOID.None;
            float bestDistance = float.PositiveInfinity;
            void Consider(ZDOID id, long peer, bool awakened)
            {
                if (!awakened || id == ZDOID.None) return;
                var zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null || zdo.GetOwner() != peer || zdo.GetBool(ZDOVars.s_dead, false)) return;
                float distance = (zdo.GetPosition() - origin).sqrMagnitude;
                if (!CreatureKnowledgeRules.PreferRecipient(distance, bestDistance)) return;
                best = id; bestDistance = distance;
            }
            var local = Player.m_localPlayer;
            if (PlayerAuthority.IsLocalOwner(local))
                Consider(local.GetZDOID(), ZNet.GetUID(), persistence.IsAwakened(local));
            foreach (var peer in ZNet.instance.GetPeers())
                if (peer.IsReady())
                    Consider(peer.m_characterID, peer.m_uid, SorceryAwakeningService.IsPublishedAwakened(
                        ZDOMan.instance.GetZDO(peer.m_characterID)));
            return best;
        }

        private static long Recipient(ZDOID character)
        {
            var local = Player.m_localPlayer;
            if (PlayerAuthority.IsLocalOwner(local) && local.GetZDOID() == character) return ZNet.GetUID();
            foreach (var peer in ZNet.instance.GetPeers())
                if (peer.IsReady() && peer.m_characterID == character) return peer.m_uid;
            return 0;
        }

        private void Update()
        {
            if (!Ready() || !ZNet.instance.IsServer()) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextPoll) return;
            nextPoll = now + .25f; expired.Clear();
            foreach (var item in grants)
            {
                if (now >= item.Value.Expires) expired.Add(item.Key);
                else if (!item.Value.Acknowledged && now >= item.Value.NextSend)
                    SendGrant(item.Key, item.Value, now);
            }
            foreach (var receipt in expired) grants.Remove(receipt);
        }

        private void SendGrant(string receipt, Grant grant, float now)
        {
            grant.NextSend = now + Retry;
            if (Recipient(grant.Character) != grant.Peer) return;
            if (grant.Peer == ZNet.GetUID())
            {
                if (ApplyGrant(grant.Character, receipt, grant.Amount)) grant.Acknowledged = true;
                return;
            }
            var p = new ZPackage();
            p.Write(world); p.Write(grant.Character); p.Write(receipt); p.Write(grant.Amount);
            router.InvokeRoutedRPC(grant.Peer, SorceryRpcIds.CreatureKnowledge.Grant, p);
        }

        private void ReceiveGrant(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || sender != Server || sender == 0 || packet.Size() > 256) return;
            try
            {
                if (!Ready() || packet.ReadLong() != world) return;
                var character = packet.ReadZDOID(); var receipt = packet.ReadString(); int amount = packet.ReadInt();
                if (!ApplyGrant(character, receipt, amount)) return;
                var ack = new ZPackage(); ack.Write(world); ack.Write(character); ack.Write(receipt);
                router.InvokeRoutedRPC(sender, SorceryRpcIds.CreatureKnowledge.Ack, ack);
            }
            catch (Exception error) { Warn(error); }
        }

        private bool ApplyGrant(ZDOID character, string receipt, int amount)
        {
            var player = Player.m_localPlayer;
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || player.GetZDOID() != character || !CreatureKnowledgeRules.ValidGrant(amount, receipt)) return false;
            if (CreatureKnowledgeRules.AlreadyApplied(persistence.Snapshot(player), receipt)) return true;
            if (!persistence.Update(player, data => CreatureKnowledgeRules.Apply(data, receipt, amount))) return false;
            // Presentation cannot roll back or duplicate an already committed reward.
            try { ArcaneKnowledgeReceiptFx.Show(player, amount); }
            catch (Exception error) { Warn(error); }
            return true;
        }

        private void ReceiveAck(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer() || packet.Size() > 192) return;
            try
            {
                if (!Ready() || packet.ReadLong() != world) return;
                var character = packet.ReadZDOID(); var receipt = packet.ReadString();
                if (grants.TryGetValue(receipt, out var grant) && grant.Peer == sender && grant.Character == character)
                    grant.Acknowledged = true;
            }
            catch (Exception error) { Warn(error); }
        }

        private void Warn(Exception error)
        {
            if (Time.realtimeSinceStartup < nextWarning) return;
            nextWarning = Time.realtimeSinceStartup + 30;
            log?.LogWarning("Creature knowledge network: " + error.Message);
        }

        private void OnDestroy()
        { CreatureKnowledgeRewards.Uninstall(); grants.Clear(); persistence = null; router = null; }
    }
}
