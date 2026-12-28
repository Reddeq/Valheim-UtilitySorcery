using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class AnomalyNetwork : MonoBehaviour
    {
        private const int Sample = 0, Claim = 1, Reject = 2, Spawn = 3, Clear = 4, Reward = 5;
        private const int DebugSpawn = 6, DebugClear = 7, DebugStatus = 8, DebugReply = 9;
        private const int BindSpatial = 10, ShiftSpatial = 11, DebugSpatial = 12, SpatialAck = 13, RewardAck = 14;
        internal const float ReceiptLifetime = 120f;
        private const float RepulsionInterval = .25f, RepulsionHeartbeatLimit = 3f;
        private static AnomalyNetwork current;
        private sealed class State
        {
            internal ZDOID Character;
            internal readonly ExplorationTracker Travel = new ExplorationTracker();
            internal float LastSample, NextAttempt, LastSeen, NextClaim, NextDebug;
            internal bool HasSample;
            internal int CompletedStage = -1;
            internal bool RepulsionCapable, SiteConfirmed;
            internal Vector3 RecentSamplePoint;
            internal float RecentSampleAt=-100f;
            internal string Ticket, Receipt;
            internal Vector3 Position, ReceiptPosition;
            internal AnomalyKind Kind;
            internal readonly SpatialAnomalyLink Link = new SpatialAnomalyLink();
            internal Vector3 CurrentPosition(Vector3 player) => Link.Bound ? Link.Position(player) : Position;
            internal int Seed;
            internal float ReceiptUntil;
        }
        private readonly Dictionary<long, State> peers = new Dictionary<long, State>();
        private readonly Dictionary<long, float> nextPacket = new Dictionary<long, float>();
        private readonly List<long> stale = new List<long>();
        private readonly List<Vector3> repulsionCenters = new List<Vector3>();
        private readonly AnomalyRepulsionZones repulsion = new AnomalyRepulsionZones();
        private ZRoutedRpc router;
        private ZRpc repulsionServerRpc;
        private bool publishedRepulsion;
        private ManualLogSource log;
        private AnomalySpawnService sites;
        private ModConfig modConfig;
        private float pruneAt, repulsionAt;
        private long world;
        internal event Action<string, Vector3, AnomalyKind> Spawned;
        internal event Action<string> Cleared;
        internal event Action<string, int, Vector3> Rewarded;
        internal event Action<string, int> SpatialAcknowledged;
        internal bool Ready => router != null && ZNet.instance && Server != 0;
        private long Server => ZNet.instance && ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0;
        internal void Initialize(ConfigFile config, ModConfig settings, ManualLogSource logger)
        {
            modConfig = settings; log = logger; sites = new AnomalySpawnService(log);
            current = this;
        }
        private void Update()
        {
            if (sites == null) return;
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null)
            {
                if (router != null) { router = null; ClearWorldState(); }
                SetRepulsionServer(null);
                return;
            }
            var uid = ZNet.instance.GetWorldUID();
            if (router != ZRoutedRpc.instance)
            {
                ClearWorldState(); router = ZRoutedRpc.instance;
                router.Register<ZPackage>(SorceryRpcIds.Anomaly.Request, Receive);
                router.Register<ZPackage>(SorceryRpcIds.Anomaly.Reply, ReceiveReply);
            }
            if (world != uid) { world = uid; ClearWorldState(); }
            if (!ZNet.instance.IsServer()) { SetRepulsionServer(ZNet.instance.GetServerPeer()?.m_rpc); return; }
            SetRepulsionServer(null);
            float now = Time.realtimeSinceStartup;
            PublishRepulsion(now);
            if (now < pruneAt) return;
            pruneAt = now + 5f;
            stale.Clear();
            foreach (var pair in peers)
                if ((pair.Value.Receipt == null || Time.realtimeSinceStartup > pair.Value.ReceiptUntil)
                    && (Time.realtimeSinceStartup - pair.Value.LastSeen > 20f
                    || pair.Key != ZNet.GetUID() && ZNet.instance.GetPeer(pair.Key) == null
                    || ZDOMan.instance?.GetZDO(pair.Value.Character)?.GetBool(ZDOVars.s_dead, false) == true)) stale.Add(pair.Key);
            foreach (var id in stale) { peers.Remove(id); nextPacket.Remove(id); }
        }
        private void ClearWorldState()
        {
            peers.Clear(); nextPacket.Clear(); repulsion.Clear();
            publishedRepulsion = false; repulsionAt = pruneAt = 0f;
        }
        internal static bool TryRepulsionThreat(BaseAI creature, out Vector3 threat)
        {
            threat = default;
            if (!current || !current.isActiveAndEnabled || !current.repulsion.HasCenters) return false;
            return current.repulsion.TryThreat(creature.transform.position, Time.realtimeSinceStartup, out threat);
        }
        private void SetRepulsionServer(ZRpc rpc)
        {
            if (repulsionServerRpc == rpc) return;
            repulsionServerRpc?.Unregister(SorceryRpcIds.Anomaly.Repulsion);
            repulsion.Clear();
            repulsionServerRpc = rpc;
            repulsionServerRpc?.Register<ZPackage>(SorceryRpcIds.Anomaly.Repulsion, ReceiveRepulsion);
        }
        private void ReceiveRepulsion(ZRpc rpc, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || ZNet.instance.IsServer()
                || rpc != ZNet.instance.GetServerPeer()?.m_rpc) return;
            repulsion.ApplySnapshot(packet, ZNet.instance.GetWorldUID(), Time.realtimeSinceStartup);
        }
        private void PublishRepulsion(float now)
        {
            if (now < repulsionAt) return;
            repulsionAt = now + RepulsionInterval;
            repulsionCenters.Clear();
            if (AnomalyConfig.Enabled)
            {
                foreach (var pair in peers)
                {
                    var state = pair.Value;
                    if (state.Ticket == null || !state.SiteConfirmed || now - state.RecentSampleAt > RepulsionHeartbeatLimit
                        || state.Link.Expired(SpatialAnomalyLink.GameplayNow) || (pair.Key != ZNet.GetUID() && ZNet.instance.GetPeer(pair.Key) == null)) continue;
                    var zdo = ZDOMan.instance?.GetZDO(state.Character);
                    if (zdo == null || zdo.GetOwner() != pair.Key || zdo.GetBool(ZDOVars.s_dead, false)
                        || !SorceryAwakeningService.IsPublishedAwakened(zdo)) continue;
                    var point = zdo.GetPosition();
                    if (!state.Link.Bound && OdinCircleSelection.Distance(point, state.Position) > 200f) continue;
                    if (!OdinCircleSelection.Finite(point)) continue;
                    var center = state.Link.Bound ? state.Link.RepulsionPosition(point) : state.Position;
                    if (OdinCircleSelection.Finite(center)) repulsionCenters.Add(center);
                }
            }
            bool active = repulsionCenters.Count != 0;
            if (!active && !publishedRepulsion) return;
            publishedRepulsion = active;
            repulsion.Refresh(repulsionCenters, now);

            // Mobs are simulated by their current owner. Send only the zone centers,
            // directly over the server connection; private encounter tickets never leave their owner.
            ZPackage packet = null;
            foreach (var peer in ZNet.instance.GetPeers())
            {
                if (!peer.IsReady() || !peers.TryGetValue(peer.m_uid, out var state) || !state.RepulsionCapable) continue;
                packet ??= AnomalyRepulsionZones.Snapshot(world, repulsionCenters);
                peer.m_rpc.Invoke(SorceryRpcIds.Anomaly.Repulsion, packet);
            }
        }
        private float Required(State state) => AnomalyConfig.RequiredTravel(UnityEngine.Random.Range(AnomalyConfig.TravelMin, AnomalyConfig.TravelMax),
            modConfig.AnomalyFrequencyMultiplier.Value, state.CompletedStage);
        internal void Heartbeat(Player player, int learned, bool travel, bool sight, bool eligible, string clientTicket, bool siteConfirmed, int completedStage)
        {
            var p = Packet(player, Sample);
            p.Write(learned); p.Write(travel); p.Write(sight); p.Write(eligible); p.Write(clientTicket); p.Write(siteConfirmed); p.Write(completedStage);
            Send(p);
        }
        internal void RequestClaim(Player player, string ticket)
        {
            var p = Packet(player, Claim); p.Write(ticket); Send(p);
        }
        internal void AcknowledgeReward(Player player,string ticket)
        {
            var p=Packet(player,RewardAck);p.Write(ticket);Send(p);
        }
        internal void RequestBind(Player player,string ticket,Vector3 position)
        {
            var p=Packet(player,BindSpatial);p.Write(ticket);p.Write(position);Send(p);
        }
        internal void RequestSpatialShift(Player player,string ticket,int ordinal,Vector3 origin,Vector3 destination)
        {
            var p=Packet(player,ShiftSpatial);p.Write(ticket);p.Write(ordinal);p.Write(origin);p.Write(destination);Send(p);
        }
        internal void RejectSite(Player player, string ticket, bool invalidSite)
        {
            var p = Packet(player, Reject); p.Write(ticket); p.Write(invalidSite); Send(p);
        }
        internal static bool DebugAllowed(bool debugMode, bool administrator) => debugMode && administrator;

        internal bool RequestDebug(Player player, string action, int learned, bool eligible)
        {
            if (!Ready || !PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || !DebugAllowed(modConfig.DebugMode.Value, ZNet.instance.IsServer()
                    || Jotunn.Managers.SynchronizationManager.Instance.PlayerIsAdmin)) return false;
            int operation = action == "spawn" ? DebugSpawn : action == "clear" ? DebugClear
                : action == "status" ? DebugStatus : action == "spatial" ? DebugSpatial : -1;
            if (operation < 0) return false;
            var p = Packet(player, operation);
            if (operation == DebugSpawn || operation == DebugSpatial) { p.Write(learned); p.Write(eligible); }
            Send(p);
            return true;
        }

        private void ReportDebug(long peer, ZDOID character, string message)
        {
            var p = new ZPackage(); p.Write(DebugReply); p.Write(character); p.Write(message);
            if (peer == ZNet.GetUID() && !ZNet.instance.IsDedicated())
            { p.SetPos(0); ReceiveReply(peer, p); }
            else router.InvokeRoutedRPC(peer, SorceryRpcIds.Anomaly.Reply, p);
        }

        private static ZPackage Packet(Player player, int operation)
        {
            var p = new ZPackage(); p.Write(operation); p.Write(player.GetZDOID()); return p;
        }
        private void Send(ZPackage packet)
        {
            if (!Ready) return;
            if (ZNet.instance.IsServer()) { packet.SetPos(0); Receive(ZNet.GetUID(), packet); }
            else router.InvokeRoutedRPC(Server, SorceryRpcIds.Anomaly.Request, packet);
        }
        private void Reply(long peer, ZDOID character, int kind, string ticket, Vector3 point = default, int seed = 0,
            AnomalyKind anomalyKind = AnomalyKind.Hidden)
        {
            var p = new ZPackage(); p.Write(kind); p.Write(character); p.Write(ticket);
            if (kind == Spawn) { p.Write(point); p.Write((int)anomalyKind); }
            if (kind == Reward || kind == SpatialAck) p.Write(seed);
            if (kind == Reward) p.Write(point);
            if (peer == ZNet.GetUID() && !ZNet.instance.IsDedicated()) { p.SetPos(0); ReceiveReply(peer, p); }
            else router.InvokeRoutedRPC(peer, SorceryRpcIds.Anomaly.Reply, p);
        }
        private void Receive(long sender, ZPackage p)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer()) return;
            var now = Time.realtimeSinceStartup;
            try
            {
                if (p.Size() > 256) return;
                int operation = p.ReadInt();
                bool debug = operation >= DebugSpawn && operation <= DebugStatus || operation == DebugSpatial;
                if (!debug && (operation < Sample || operation > Reject) && operation != BindSpatial && operation != ShiftSpatial && operation != RewardAck) return;
                // Separate sample rate from claim/rejection: host callbacks may be synchronous.
                if (operation == Sample)
                {
                    if (nextPacket.TryGetValue(sender, out var next) && now < next) return;
                    nextPacket[sender] = now + .45f;
                }
                var character = p.ReadZDOID();
                bool host = sender == ZNet.GetUID() && !ZNet.instance.IsDedicated();
                var peer = ZNet.instance.GetPeer(sender);
                if (!host && (peer == null || peer.m_server)) return;
                if (character != (host ? ZNet.instance.LocalPlayerCharacterID : peer.m_characterID)) return;
                var zdo = ZDOMan.instance?.GetZDO(character);
                if (zdo == null || zdo.GetOwner() != sender) return;
                var point = zdo.GetPosition();
                if (!OdinCircleSelection.Finite(point)) return;
                if (debug && !DebugAllowed(modConfig.DebugMode.Value, host || Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender)))
                { ReportDebug(sender, character, "Denied: server DebugMode and administrator rights required."); return; }
                if (!peers.TryGetValue(sender, out var state) || state.Character != character)
                {
                    if (operation != Sample && !debug) return;
                    state = new State { Character = character, LastSample = now };
                    state.Travel.Reset(point, Required(state)); peers[sender] = state;
                }
                state.LastSeen = now;
                if(state.Receipt != null && now > state.ReceiptUntil)
                { state.Receipt=null;state.ReceiptUntil=0f; }
                bool valid = AnomalyConfig.Enabled && !zdo.GetBool(ZDOVars.s_dead, false)
                    && SorceryAwakeningService.IsPublishedAwakened(zdo);
                if (debug)
                {
                    if (now < state.NextDebug) return;
                    state.NextDebug = now + .5f;
                    if (operation == DebugStatus)
                    {
                        string active = state.Ticket == null ? "none" :
                            state.Kind + " " + state.CurrentPosition(point).ToString("F1") + "; distance="
                            + OdinCircleSelection.Distance(point, state.CurrentPosition(point)).ToString("F1") + " m"
                            + (state.Link.Bound ? "; linked; remaining=" + state.Link.Remaining(SpatialAnomalyLink.GameplayNow).ToString("F1") + " s; shifts=" + state.Link.Shifts : "");
                        ReportDebug(sender, character, "Travel=" + state.Travel.Distance.ToString("F1")
                            + "/" + state.Travel.Required.ToString("F1") + " m; anomaly=" + active
                            + "; enabled=" + AnomalyConfig.Enabled + "; awakened="
                            + SorceryAwakeningService.IsPublishedAwakened(zdo));
                    }
                    else if (operation == DebugClear)
                    {
                        // A debug progression reset may reset the saved closure
                        // count; let the next valid owner sample reinitialize it.
                        state.CompletedStage = -1;
                        Cancel(sender, state, point);
                        var receipt=state.Receipt;state.Receipt = null; state.ReceiptUntil = 0;
                        if(receipt!=null)Reply(sender,character,Clear,receipt);
                        ReportDebug(sender, character, "Anomaly cleared; exploration reset.");
                    }
                    else
                    {
                        int learned = p.ReadInt();
                        bool eligible = p.ReadBool();
                        var kind=operation==DebugSpatial?AnomalyKind.Spatial:AnomalyKind.Hidden;
                        if (!valid || !eligible || !AnomalyRegistry.Supports(kind, learned))
                        { ReportDebug(sender, character, "Spawn denied: enable anomalies, awaken and learn "+kind+"'s required ability first."); return; }
                        if (state.Ticket != null || state.Receipt != null)
                        { ReportDebug(sender, character, "Already has an active anomaly or unacknowledged reward; clear it first."); return; }
                        if (!sites.TryFind(point, out var location))
                        { ReportDebug(sender, character, "No safe site 40-70 m away: " + sites.LastSearchReport); return; }
                        state.Ticket = Guid.NewGuid().ToString("N"); state.Position = location; state.Kind=kind; state.Link.Reset();
                        state.HasSample = false;
                        Reply(sender, character, Spawn, state.Ticket, location, anomalyKind:kind);
                        ReportDebug(sender, character, kind+" anomaly candidate: " + location.ToString("F1")
                            + "; awaiting local terrain validation. " + sites.LastSearchReport);
                    }
                    return;
                }
                if (operation == Sample)
                {
                    int learned = p.ReadInt();
                    bool travel = p.ReadBool(), sight = p.ReadBool(), eligible = p.ReadBool();
                    var clientTicket = p.ReadString();
                    if (clientTicket.Length != 0 && clientTicket.Length != 32) return;
                    // Older v3 samples have no final byte. They keep the old encounter behavior.
                    state.RepulsionCapable = p.GetPos() < p.Size();
                    state.SiteConfirmed = state.RepulsionCapable && p.ReadBool() && state.Ticket == clientTicket;
                    // Optional trailing stage, compatible with the earlier sample
                    // shape. Never let a stale owner report undo server-accepted
                    // closures. Older clients receive the regular (mature) rate.
                    int reported = p.Size() - p.GetPos() == sizeof(int) ? p.ReadInt() : AnomalyConfig.IntroductoryAnomalies;
                    int previousStage = state.CompletedStage;
                    state.CompletedStage = AnomalyConfig.MergeReportedStage(previousStage, reported);
                    if (state.Ticket == null && state.Receipt == null && (previousStage < 0
                        || previousStage < AnomalyConfig.IntroductoryAnomalies
                        && state.CompletedStage >= AnomalyConfig.IntroductoryAnomalies))
                    {
                        state.Travel.Reset(point, Required(state));
                        state.HasSample = false;
                    }
                    state.RecentSamplePoint=point;state.RecentSampleAt=now;
                    valid &= AnomalyRegistry.SupportsAny(learned) && eligible
                        && (state.Ticket==null || AnomalyRegistry.Supports(state.Kind,learned));
                    // An accepted claim is immutable until the owner's save
                    // acknowledges it. Never spawn another while it is outstanding.
                    if(state.Receipt!=null)
                    {
                        Reply(sender,character,Reward,state.Receipt,point:state.ReceiptPosition,seed:state.Seed);
                        state.HasSample=false;state.LastSample=now;return;
                    }
                    if (!valid)
                    {
                        if (state.Ticket != null) Cancel(sender, state, point);
                        else state.Travel.Reset(point, Required(state));
                        state.HasSample = false; state.LastSample = now;
                        return;
                    }
                    if (state.Ticket != null)
                    {
                        if (state.Link.Expired(SpatialAnomalyLink.GameplayNow) || (!state.Link.Bound && OdinCircleSelection.Distance(point, state.Position) > 200f))
                            Cancel(sender,state,point);
                        else if (clientTicket != state.Ticket)
                        {
                            // A bound encounter cannot restart its timer or offset
                            // by reloading the client. Unbound tickets can be resent.
                            if(state.Link.Bound) Cancel(sender,state,point);
                            else
                            {
                                if (clientTicket.Length != 0) Reply(sender, character, Clear, clientTicket);
                                Reply(sender, character, Spawn, state.Ticket, state.Position, anomalyKind:state.Kind);
                            }
                        }
                        // Keep the existing private ticket, never roll while one is live.
                        state.LastSample = now; state.HasSample = false;
                        return;
                    }
                    if (clientTicket.Length != 0) Reply(sender, character, Clear, clientTicket);
                    float before = state.Travel.Distance;
                    if (state.HasSample) state.Travel.Sample(point, now - state.LastSample, travel);
                    else state.Travel.Sample(point, 0f, false);
                    state.HasSample = true; state.LastSample = now;
                    if (state.Travel.Distance <= before || !state.Travel.Ready(point, AnomalyConfig.MinimumDisplacement) || now < state.NextAttempt) return;
                    state.NextAttempt = now + 8f;
                    if (!sites.TryFind(point, out var location)) return;
                    state.Ticket = Guid.NewGuid().ToString("N"); state.Position = location;
                    state.Kind=AnomalyRegistry.Select(learned,UnityEngine.Random.value<.5f);state.Link.Reset();
                    Reply(sender, character, Spawn, state.Ticket, location, anomalyKind:state.Kind);
                    return;
                }
                var ticket = p.ReadString();
                if (ticket.Length != 32) return;
                if(operation==RewardAck)
                {
                    if(ticket==state.Receipt){state.Receipt=null;state.ReceiptUntil=0f;}
                    return;
                }
                if (operation == Claim && ticket == state.Receipt && now <= state.ReceiptUntil)
                { Reply(sender, character, Reward, ticket, point: state.ReceiptPosition, seed: state.Seed); return; }
                if(!valid)return;
                if (ticket != state.Ticket) return;
                if (operation == Reject)
                {
                    bool invalidSite = p.ReadBool();
                    Cancel(sender, state, point, invalidSite);
                    return;
                }
                if(state.Link.Expired(SpatialAnomalyLink.GameplayNow)){Cancel(sender,state,point);return;}
                if(operation==BindSpatial)
                {
                    if(state.Kind!=AnomalyKind.Spatial)return;
                    if(state.Link.Bound)
                    {Reply(sender,character,SpatialAck,ticket,seed:state.Link.Shifts);return;}
                    var origin=p.ReadVector3();
                    if((!SpatialAnomalyLink.NearReportedPoint(point,origin) &&
                        !SpatialAnomalyLink.NearRecentPoint(state.RecentSamplePoint,state.RecentSampleAt,origin,now)) ||
                        !state.Link.TryBind(state.Position,origin,SpatialAnomalyLink.GameplayNow))
                    { log.LogDebug("[AnomalySpatial] Binding rejected: replicated position or radius."); return; }
                    state.Link.BeginRepulsion(point);
                    Reply(sender,character,SpatialAck,ticket,seed:0);
                    return;
                }
                if(operation==ShiftSpatial)
                {
                    if(state.Kind!=AnomalyKind.Spatial || !state.Link.Bound)return;
                    int ordinal=p.ReadInt();var origin=p.ReadVector3();var destination=p.ReadVector3();
                    if(ordinal>0 && ordinal<=state.Link.Shifts)
                    {Reply(sender,character,SpatialAck,ticket,seed:state.Link.Shifts);return;}
                    // The owner executes Shift locally and replicates via ZSyncTransform.
                    // Accept either end of the cast near the current ZDO (network lag),
                    // and apply each bounded displacement exactly once, never an
                    // arbitrary anomaly position supplied by the client.
                    if(!SpatialAnomalyLink.NearReportedPoint(point,origin) &&
                        !SpatialAnomalyLink.NearReportedPoint(point,destination) &&
                        !SpatialAnomalyLink.NearRecentPoint(state.RecentSamplePoint,state.RecentSampleAt,origin,now) &&
                        !SpatialAnomalyLink.NearRecentPoint(state.RecentSamplePoint,state.RecentSampleAt,destination,now) &&
                        !state.Link.NearLastShift(origin))
                    { log.LogDebug("[AnomalySpatial] Shift rejected: replicated position."); return; }
                    if(OdinCircleSelection.Finite(point)) state.Link.RepulsionPosition(point);
                    if(!state.Link.TryShift(origin,destination,ordinal,SpatialAnomalyLink.GameplayNow))
                        log.LogDebug("[AnomalySpatial] Shift rejected: sequence, range or deadline.");
                    else Reply(sender,character,SpatialAck,ticket,seed:state.Link.Shifts);
                    return;
                }
                if (now < state.NextClaim) return;
                state.NextClaim = now + .75f;
                if(state.Kind==AnomalyKind.Spatial)
                {
                    if(!state.Link.CanCapture(SpatialAnomalyLink.GameplayNow,SpatialAnomalyLink.ServerReach))return;
                    // A spatial anomaly is not a solid object and can cross
                    // player buildings after spawning; do not re-run site checks.
                }
                else
                {
                    if (!zdo.GetBool(SorceryZdoKeys.Anomaly.ClairvoyanceActive, false)
                        || Vector3.Distance(point + Vector3.up, state.Position) > 4.5f) return;
                    if (!sites.StillClear(state.Position)) { Cancel(sender, state, point); return; }
                }
                state.ReceiptPosition = state.CurrentPosition(point);
                if (!OdinCircleSelection.Finite(state.ReceiptPosition)) return;
                state.Ticket = null; state.SiteConfirmed = false; state.Link.Reset(); state.Receipt = ticket;
                state.Seed = UnityEngine.Random.Range(0, int.MaxValue);
                state.ReceiptUntil = now + ReceiptLifetime;
                state.CompletedStage = AnomalyConfig.AdvanceStage(state.CompletedStage);
                state.Travel.Reset(point, Required(state)); state.HasSample = false;
                Reply(sender, character, Reward, ticket, point: state.ReceiptPosition, seed: state.Seed);
            }
            catch (Exception e) { log?.LogWarning("Anomaly request failed: " + e.Message); }
        }
        private void Cancel(long sender, State state, Vector3 point, bool invalidSite = false)
        {
            var ticket = state.Ticket; state.Ticket = null; state.SiteConfirmed = false; state.Link.Reset();
            // A failed terrain probe is not a player's fault. Retry after more
            // eligible exploration without discarding the earned distance.
            if (!invalidSite) state.Travel.Reset(point, Required(state));
            state.NextAttempt = Time.realtimeSinceStartup + 8f;
            state.HasSample = false;
            if (ticket != null) Reply(sender, state.Character, Clear, ticket);
        }
        private void ReceiveReply(long sender, ZPackage p)
        {
            if (!this || !isActiveAndEnabled || sender != Server) return;
            try
            {
                var player = Player.m_localPlayer;
                if (!PlayerAuthority.IsLocalOwner(player) || p.Size() > 512) return;
                int kind = p.ReadInt(); var character = p.ReadZDOID(); var ticket = p.ReadString();
                if (character != player.GetZDOID()) return;
                if (kind == DebugReply)
                {
                    if (ticket.Length > 400) return;
                    log.LogInfo("[AnomalyDebug] " + ticket);
                    if (Console.instance) Console.instance.Print("[AnomalyDebug] " + ticket);
                    return;
                }
                if (p.Size() > 128 || ticket.Length != 32) return;
                if (kind == Spawn)
                {
                    var point = p.ReadVector3();var anomalyKind=(AnomalyKind)p.ReadInt();
                    if ((anomalyKind==AnomalyKind.Hidden || anomalyKind==AnomalyKind.Spatial)
                        && OdinCircleSelection.Finite(point) && OdinCircleSelection.Distance(player.transform.position, point) <= 200f)
                        Spawned?.Invoke(ticket, point, anomalyKind);
                }
                else if (kind == Clear) Cleared?.Invoke(ticket);
                else if (kind == Reward)
                {
                    int seed = p.ReadInt();
                    var point = p.ReadVector3();
                    if (OdinCircleSelection.Finite(point)) Rewarded?.Invoke(ticket, seed, point);
                }
                else if (kind == SpatialAck)
                {
                    int ordinal=p.ReadInt();
                    if(ordinal>=0)SpatialAcknowledged?.Invoke(ticket,ordinal);
                }
            }
            catch (Exception e) { log?.LogWarning("Anomaly reply failed: " + e.Message); }
        }
        private void OnDisable()
        {
            SetRepulsionServer(null);
            ClearWorldState();
        }
    }
}
