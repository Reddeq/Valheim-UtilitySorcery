using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Only the server can relay frames. An existing accepted creature-force
    // receipt authorizes exactly one owner/target/session; no client may create
    // a new session or drive another player's NPC through this protocol.
    internal sealed class LivingRagdollNetwork
    {
        private readonly TelekinesisNetworkManager network;
        private sealed class Session
        {
            internal ZDOID Target;
            internal long Owner;
            internal float Started, LastFrame;
            internal int Sequence;
            internal bool Recovering;
            internal float RecoveryAt;
            internal LivingRagdollProfile Profile;
            internal readonly HashSet<long> Observers = new HashSet<long>();
        }
        private readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>();
        private readonly Dictionary<string, LivingRagdollService> owners = new Dictionary<string, LivingRagdollService>();
        private readonly Dictionary<string, LivingRagdollService> observers = new Dictionary<string, LivingRagdollService>();
        private readonly Dictionary<string, float> ended = new Dictionary<string, float>();
        private static float Now => Time.realtimeSinceStartup;
        internal LivingRagdollNetwork(TelekinesisNetworkManager network) { this.network = network; }

        internal void Authorize(string id, ZDOID target, long owner)
        {
            if (!ZNet.instance.IsServer() || sessions.Count >= 128 || sessions.ContainsKey(id)) return;
            var zdo = ZDOMan.instance.GetZDO(target);
            if (zdo == null || !zdo.IsValid() || zdo.GetOwner() != owner) return;
            var profile = LivingRagdollRegistry.Resolve(TelekinesisNetworkObject.Prefab(zdo));
            if (profile == null) return;
            sessions.Add(id, new Session { Target = target, Owner = owner, Started = Now, LastFrame = Now, Profile = profile });
            network.Log.LogInfo("[LivingRagdoll] server authorized " + id + "; owner=" + owner);
        }
        internal void TrackOwner(string id, LivingRagdollService service) => owners[id] = service;

        internal void SendPose(LivingRagdollService service)
        {
            if (!network.Ready || !owners.TryGetValue(service.Operation, out var current) || current != service
                || !service.TryFrame(out var frame)) return;
            network.Send(network.ServerPeer, TelekinesisMessage.LivingRagdollFrame, service.Operation, frame.Write, false);
        }
        internal void SendRecovery(LivingRagdollService service, LivingRagdollFrame frame)
        {
            if (!network.Ready || !owners.TryGetValue(service.Operation, out var current) || current != service
                || frame == null || !frame.Valid(service.Profile.MaxOffset, service.Profile.Procedural?.IsSoftBody == true)) return;
            try
            {
                network.Send(network.ServerPeer, TelekinesisMessage.LivingRagdollRecover, service.Operation, frame.Write, false);
            }
            catch (Exception error)
            {
                network.Log.LogWarning("[LivingRagdoll] recovery send failed: " + error.Message);
            }
        }
        private bool SessionValid(Session session)
        {
            if (!network.Config.Enabled.Value || !network.Config.ExperimentalLivingRagdoll.Value
                || Now - session.Started > LivingRagdollRules.SessionTimeout
                || session.Owner != ZNet.GetUID() && ZNet.instance.GetPeer(session.Owner) == null) return false;
            var zdo = ZDOMan.instance.GetZDO(session.Target);
            return zdo != null && zdo.IsValid() && zdo.GetOwner() == session.Owner
                && !zdo.GetBool(ZDOVars.s_tamed, false) && zdo.GetFloat(ZDOVars.s_health, 1) > 0;
        }
        internal void ServerFrame(long peer, string id, ZPackage p, bool recovery = false)
        {
            if (!sessions.TryGetValue(id, out var session) || peer != session.Owner || session.Recovering) return;
            if (!SessionValid(session)) { Close(id); return; }
            var frame = LivingRagdollFrame.Read(p, session.Profile.MaxOffset, session.Profile.Procedural?.IsSoftBody == true);
            if (frame == null || frame.Positions.Length != session.Profile.LimbCount || !LivingRagdollRules.AcceptFrame(session.Sequence, frame.Sequence, Now - session.Started)
                || !recovery && session.Sequence != 0 && Now - session.LastFrame < .025f) return;
            // Do not accept an immediate forged recovery before the normal
            // knockdown window (allow network jitter / owner setup latency).
            if (recovery && Now - session.Started < session.Profile.KnockdownDuration - .4f) return;
            var zdo = ZDOMan.instance.GetZDO(session.Target);
            // Native root replication can lag a short dash; this is a cosmetic
            // range bound, never a write to native character state.
            if (zdo == null || (frame.Root - zdo.GetPosition()).sqrMagnitude > 25f * 25f) return;
            session.Sequence = frame.Sequence; session.LastFrame = Now;
            if (recovery)
            {
                session.Recovering = true; session.RecoveryAt = Now;
                network.Log.LogInfo("[LivingRagdoll] server recovery " + id);
            }
            var nearby = new HashSet<long>();
            foreach (var remote in ZNet.instance.GetPeers())
                if (remote != null && remote.m_uid != peer)
                {
                    var character = ZDOMan.instance.GetZDO(remote.m_characterID);
                    if (character != null && character.IsValid() && character.GetOwner() == remote.m_uid
                        && (character.GetPosition() - frame.Root).sqrMagnitude <= LivingRagdollRules.ObserverRange * LivingRagdollRules.ObserverRange)
                        nearby.Add(remote.m_uid);
                }
            if (!ZNet.instance.IsDedicated() && peer != ZNet.GetUID() && Player.m_localPlayer
                && (Player.m_localPlayer.transform.position - frame.Root).sqrMagnitude <= LivingRagdollRules.ObserverRange * LivingRagdollRules.ObserverRange)
                nearby.Add(ZNet.GetUID());
            // Keep the union for the terminal message. Out-of-range observers
            // receive no further snapshots and time out without tombstoning,
            // so re-entering range can resume the same short session.
            if (recovery)
                foreach (var prior in session.Observers)
                    if (prior == ZNet.GetUID() || ZNet.instance.GetPeer(prior) != null) nearby.Add(prior);
            foreach (var observer in nearby)
            {
                if (session.Observers.Add(observer))
                    network.Log.LogInfo("[LivingRagdoll] server relaying " + id + "; observer=" + observer);
                network.Send(observer, recovery ? TelekinesisMessage.LivingRagdollRecover : TelekinesisMessage.LivingRagdollFrame, id, q =>
                { q.Write(session.Target); q.Write(session.Owner); frame.Write(q); }, true);
            }
        }
        internal void ServerEnd(long peer, string id, bool completed)
        {
            if (sessions.TryGetValue(id, out var session) && peer == session.Owner)
                Close(id, completed && session.Recovering && SessionValid(session));
        }
        private void Close(string id, bool completed = false)
        {
            if (!sessions.TryGetValue(id, out var session)) return;
            sessions.Remove(id);
            network.Log.LogInfo("[LivingRagdoll] server closed " + id + "; lastSequence=" + session.Sequence + "; observers=" + session.Observers.Count);
            if (!network.Ready) return;
            foreach (var observer in session.Observers)
                if (observer == ZNet.GetUID() || ZNet.instance.GetPeer(observer) != null)
                    network.Send(observer, TelekinesisMessage.LivingRagdollEnd, id, q => q.Write(completed), true);
            if (session.Owner == ZNet.GetUID() || ZNet.instance.GetPeer(session.Owner) != null)
                network.Send(session.Owner, TelekinesisMessage.LivingRagdollEnd, id, q => q.Write(completed), true);
        }
        internal void ReceiveFrame(string id, ZPackage p, bool recovery = false)
        {
            if (!Guid.TryParseExact(id, "N", out _) || ended.ContainsKey(id) || ZNet.instance.IsDedicated()
                || !network.Config.Enabled.Value || !network.Config.ExperimentalLivingRagdoll.Value) return;
            var targetId = p.ReadZDOID(); var owner = p.ReadLong();
            var frame = LivingRagdollFrame.Read(p, LivingRagdollRules.MaxProfileOffset, true);
            if (frame == null || owner == ZNet.GetUID()) return;
            var target = QuickThrowCombatTargeting.Find(targetId);
            var view = QuickThrowCombatTargeting.View(target);
            if (!target || !view || !view.IsValid() || view.IsOwner() || view.GetZDO().GetOwner() != owner
                || target.IsDead() || (target.transform.position - frame.Root).sqrMagnitude > 25f * 25f) return;
            var profile = LivingRagdollRegistry.Resolve(TelekinesisNetworkObject.Prefab(view.GetZDO()));
            if (profile == null || frame.Positions.Length != profile.LimbCount || !frame.Valid(profile.MaxOffset, profile.Procedural?.IsSoftBody == true)) return;
            if (observers.TryGetValue(id, out var current) && current && current.Active)
            {
                if (current.TargetId == targetId)
                {
                    if (recovery) current.ReceiveRecovery(frame);
                    else if (!current.Recovering) current.AcceptPose(frame);
                }
                return;
            }
            // An observer which never saw the knockdown should not suddenly
            // spawn a prone body merely to play its get-up animation.
            if (recovery || observers.Count >= 128) return;
            var created = LivingRagdollService.Observe(target, network, id, owner, frame);
            if (created) observers[id] = created;
        }
        internal void ReceiveEnd(string id, bool completed)
        {
            if (!Guid.TryParseExact(id, "N", out _)) return;
            ended[id] = Now + 5;
            if (observers.TryGetValue(id, out var observer))
            {
                // A normal end may arrive a fraction earlier than the locally
                // interpolated get-up. Let that bounded animation finish.
                if (!completed || !observer || !observer.Recovering)
                { observers.Remove(id); if (observer) observer.Finish(); }
            }
            if (owners.TryGetValue(id, out var owner)) { owners.Remove(id); if (owner) owner.Finish(); }
        }
        internal void Tick()
        {
            foreach (var pair in new List<KeyValuePair<string, LivingRagdollService>>(owners))
                if (!pair.Value || !pair.Value.Active)
                {
                    owners.Remove(pair.Key);
                    if (network.Ready)
                    {
                        // Destroyed Unity components compare equal to null, but
                        // their managed completion flag is still readable.
                        var completed = !ReferenceEquals(pair.Value, null) && pair.Value.RecoveryCompleted;
                        network.Send(network.ServerPeer, TelekinesisMessage.LivingRagdollEnd, pair.Key, q => q.Write(completed), false);
                    }
                }
            foreach (var pair in new List<KeyValuePair<string, LivingRagdollService>>(observers))
                if (!pair.Value || !pair.Value.Active) observers.Remove(pair.Key);
            foreach (var pair in new List<KeyValuePair<string, float>>(ended))
                if (Now >= pair.Value) ended.Remove(pair.Key);
            if (ZNet.instance && ZNet.instance.IsServer())
                foreach (var pair in new List<KeyValuePair<string, Session>>(sessions))
                    if (!SessionValid(pair.Value)) Close(pair.Key);
                    else if (pair.Value.Recovering)
                    {
                        if (Now - pair.Value.RecoveryAt > pair.Value.Profile.RecoveryDuration + .5f) Close(pair.Key, true);
                    }
                    else if (Now - pair.Value.LastFrame > LivingRagdollRules.FrameTimeout + .25f) Close(pair.Key);
        }
        internal void Clear()
        {
            foreach (var effect in owners.Values) if (effect) effect.Finish();
            foreach (var effect in observers.Values) if (effect) effect.Finish();
            owners.Clear(); observers.Clear(); sessions.Clear(); ended.Clear();
        }
    }
}
