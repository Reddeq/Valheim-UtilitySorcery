using ReddeqsUtilitySorcery.Localization;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamManager : MonoBehaviour
    {
        internal static DreamManager Current { get; private set; }
        internal readonly DreamTeleportService Teleport = new DreamTeleportService();
        private DreamConfig config;
        private ManualLogSource log;
        private DreamDungeonBuilder builder;
        private DreamServer server;
        private ZRoutedRpc router;
        private Player local;
        private string pending;
        private float requestDeadline, nextTick, nextRetry;
        private string completed;
        private float nextErrorLog;
        private DreamSession session;
        private DreamState state;
        private ZDOID roomId;
        private int returnAttempt;
        private Bed requestedBed;
        private readonly DreamBedEntry bedEntry = new DreamBedEntry();

        internal DreamState State => state;
        internal void Initialize(DreamConfig config, ManualLogSource log)
        {
            this.config = config;
            this.log = log;
            Current = this;
            builder = new DreamDungeonBuilder(log);
            log.LogInfo("[Dream] New rooms and entry disabled in main builds; saved-session recovery remains available.");
        }
        internal void Loaded(Player player)
        {
            // Preview models explicitly disable networking and must never be frozen.
            if (!player.GetComponent<ZNetView>() || !player.GetComponent<ZNetView>().IsValid() || !player.IsOwner()) return;
            if (player.m_customData.ContainsKey(SorcerySaveKeys.Dream) || InDreamRegion(player.transform.position)) Teleport.Protect(player);
        }
        private void Update()
        {
            if (config == null) return;
            if (!ZNet.instance || ZRoutedRpc.instance == null || !ZNetScene.instance)
            {
                if (router != null) ResetWorld();
                return;
            }
            if (router != ZRoutedRpc.instance)
            {
                ResetWorld();
                router = ZRoutedRpc.instance;
                server = new DreamServer(config, log, builder, router);
                router.Register<ZPackage>(SorceryRpcIds.Dream.Request, server.Receive);
                router.Register<ZPackage>(SorceryRpcIds.Dream.Reply, Response);
                log.LogInfo("[Dream] RPC handlers bound for world " + ZNet.instance.GetWorldUID());
            }
            Teleport.Tick();
            if (Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 0.2f;
            try
            {
                if (ZNet.instance.IsServer()) server.Tick();
                ClientTick();
            }
            catch (Exception error)
            {
                if (Time.realtimeSinceStartup >= nextErrorLog)
                { log.LogError("[Dream] Lifecycle failure: " + error); nextErrorLog = Time.realtimeSinceStartup + 10; }
                if (session != null && local && state != DreamState.Returning) BeginReturn();
            }
        }
        private void ResetWorld()
        {
            bedEntry.Stop(); requestedBed = null;
            Teleport.Release();
            server = null; router = null; local = null;
            session = null; pending = null; state = DreamState.None;
            completed = null;
        }
        private void ClientTick()
        {
            if (ZNet.instance.IsDedicated()) return;
            var player = Player.m_localPlayer;
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            if (player != local)
            {
                bedEntry.Stop(); requestedBed = null;
                local = player;
                session = null;
                if (player.m_customData.TryGetValue(SorcerySaveKeys.Dream, out var json))
                {
                    try
                    {
                        session = JsonUtility.FromJson<DreamSession>(json);
                        if (session == null || session.version != 1 || session.player != player.GetPlayerID())
                        { log.LogError("[Dream] Unsupported character recovery record; using server/start recovery."); session = null; }
                    }
                    catch (Exception error) { log.LogError("[Dream] Character recovery record damaged: " + error); }
                    Teleport.Protect(player);
                }
                if (InDreamRegion(player.transform.position)) Teleport.Protect(player);
                state = DreamState.Preparing;
                pending = Guid.NewGuid().ToString("N");
                requestDeadline = Time.realtimeSinceStartup + config.Timeout.Value;
                Send("hello", pending);
            }
            if (pending != null && Time.realtimeSinceStartup > requestDeadline)
            {
                log.LogWarning("[Dream] Request timeout: " + pending);
                pending = null;
                if (session != null || InDreamRegion(player.transform.position)) BeginReturn();
                else { state = DreamState.None; Teleport.Release(); Message(SorceryLocalizationKeys.Dreams.EntryFailed); }
            }
            if (Time.realtimeSinceStartup > nextRetry)
            {
                nextRetry = Time.realtimeSinceStartup + 1f;
                if (completed != null) Send("returned", completed);
                if (pending != null && session != null && state == DreamState.Entering && !Teleport.InFlight) Send("ready", session.id);
            }
            if (state == DreamState.Active && session != null)
            {
                var instance = ZNetScene.instance.FindInstance(roomId);
                if (!instance || !instance.GetComponent<DreamRoom>() || player.transform.position.y < session.destination.y - 3)
                { log.LogWarning("[Dream] Active room missing or player fell outside; recovering " + session.id); BeginReturn(); }
            }
            if (bedEntry.Waiting)
            {
                if (!bedEntry.Valid) { BeginReturn(); return; }
                if (!bedEntry.Ready) return;
                bedEntry.FadeStarted();
                StartEntryTeleport();
            }
            if (!Teleport.InFlight) return;
            if (Time.realtimeSinceStartup > Teleport.Deadline)
            {
                log.LogWarning("[Dream] Teleport readiness timeout session=" + session?.id + " target=" + Teleport.Target);
                Teleport.Cancel();
                if (state != DreamState.Returning) BeginReturn();
                else RetryReturn();
                return;
            }
            if (player.IsTeleporting() || !Teleport.Ready() || Vector3.Distance(player.transform.position, Teleport.Target) > 3) return;
            Teleport.InFlight = false;
            if (state == DreamState.Entering)
            {
                pending = session.id;
                requestDeadline = Time.realtimeSinceStartup + config.Timeout.Value;
                Send("ready", session.id);
                log.LogInfo("[Dream] Client room ready: " + session.id);
            }
            else if (state == DreamState.Returning)
            {
                // Return is complete locally even if the server disappeared. Durable
                // server recovery records are retired by the next authenticated hello.
                var id = session?.id ?? "";
                player.m_customData.Remove(SorcerySaveKeys.Dream);
                try { PersistCharacter(player); }
                catch (Exception error)
                {
                    player.m_customData[SorcerySaveKeys.Dream] = JsonUtility.ToJson(session);
                    log.LogError("[Dream] Return completed but recovery marker could not be cleared on disk: " + error);
                }
                Teleport.Release();
                state = DreamState.None; pending = null; session = null;
                completed = id; Send("returned", id);
                Message(SorceryLocalizationKeys.Dreams.SessionReturned);
                log.LogInfo("[Dream] Return completed: " + id);
            }
        }
        internal bool RequestBed(Bed bed, Player player)
        {
            if (!AllowsDevelopmentEntry || !config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player)) return false;
            if (state != DreamState.None) { Message(SorceryLocalizationKeys.Dreams.SessionBusy); return true; }
            if (!bed || player.IsDead() || player.IsTeleporting() || player.IsAttached() || player.InCutscene()) { Message(SorceryLocalizationKeys.Dreams.EntryInvalid); return true; }
            var view = bed.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) { Message(SorceryLocalizationKeys.Dreams.EntryInvalid); return true; }
            requestedBed = bed;
            RequestEnter(view.GetZDO().m_uid, false);
            return true;
        }
        internal void RequestEnter(ZDOID bed, bool debug)
        {
            if (!AllowsDevelopmentEntry) return;
            if (!local || local.IsDead() || local.IsTeleporting() || local.IsAttached() || local.InCutscene() || state != DreamState.None || pending != null || completed != null) { Message(SorceryLocalizationKeys.Dreams.SessionBusy); return; }
            if (debug) requestedBed = null;
            state = DreamState.Preparing;
            pending = Guid.NewGuid().ToString("N");
            requestDeadline = Time.realtimeSinceStartup + config.Timeout.Value;
            var pkg = Packet("enter", pending);
            pkg.Write(bed); pkg.Write(debug);
            Send(pkg);
        }
        internal void PotionConsumed(Player player)
        {
            if (PlayerAuthority.IsLocalOwner(player)) Send("potion", "");
        }
        internal bool AllowsDevelopmentEntry => DreamConfig.RoomCreationEnabled && config != null && config.Debug.Value && ZNet.instance
            && (ZNet.instance.IsServer() || Jotunn.Managers.SynchronizationManager.Instance.PlayerIsAdmin);
        internal void RequestExit()
        {
            if (!local || session == null || state != DreamState.Active || pending != null) return;
            pending = session.id;
            requestDeadline = Time.realtimeSinceStartup + config.Timeout.Value;
            Send("exit", session.id);
        }
        internal void Recover()
        {
            if (!local || state == DreamState.Returning) return;
            if (session != null || InDreamRegion(local.transform.position)) BeginReturn();
            else Message(SorceryLocalizationKeys.Dreams.EntryInvalid);
        }
        private void BeginReturn()
        {
            if (!local) return;
            bedEntry.Stop(); requestedBed = null;
            pending = null;
            state = DreamState.Returning;
            Teleport.Protect(local);
            returnAttempt = 0;

            if (session == null)
                session = new DreamSession { world = ZNet.instance.GetWorldUID(), player = local.GetPlayerID(), id = Guid.NewGuid().ToString("N"), origin = Fallback(), fallback = Fallback(), rotation = Quaternion.identity };
            session.state = DreamState.Returning;
            local.m_customData[SorcerySaveKeys.Dream] = JsonUtility.ToJson(session);
            try { PersistCharacter(local); }
            catch (Exception error) { log.LogError("[Dream] Recovery save failed; returning using server record: " + error); }
            Send("exit", session.id);
            StartReturn(session.world == ZNet.instance.GetWorldUID() && Ordinary(session.origin) ? session.origin : Fallback());
        }
        private void StartReturn(Vector3 target)
        {
            if (!Teleport.Begin(local, target, session.rotation, default, false, config.Timeout.Value))
            { state = DreamState.Failed; log.LogError("[Dream] Return could not start; protection retained. Use sorcery dream recover."); return; }
            log.LogInfo("[Dream] Return attempt=" + returnAttempt + " session=" + session.id + " target=" + target);
        }
        private void RetryReturn()
        {
            returnAttempt++;
            // Try near the recorded location, then the vanilla start location. Loading
            // and support are checked for every attempt; never unfreeze over empty space.
            if (returnAttempt <= 8 && Ordinary(session.origin))
            {
                float angle = returnAttempt * Mathf.PI / 4;
                var near = session.origin + new Vector3(Mathf.Cos(angle) * 3, 1, Mathf.Sin(angle) * 3);
                if (DreamTeleportService.SafeSurface(near, out var safe)) { StartReturn(safe); return; }
            }
            var fallback = Fallback();
            if (ZNetScene.instance.IsAreaReady(fallback) && ZoneSystem.instance.GetGroundHeight(fallback, out var ground))
                fallback.y = ground + 0.15f;
            var offsetIndex = Mathf.Max(0, returnAttempt - 8);
            fallback += new Vector3(Mathf.Cos(offsetIndex) * 3, 0, Mathf.Sin(offsetIndex) * 3);
            if (DreamTeleportService.SafeSurface(fallback, out var safeFallback)) fallback = safeFallback;
            StartReturn(fallback);
            if (returnAttempt == 9) Message(SorceryLocalizationKeys.Dreams.EntryFailed);
        }
        private bool InDreamRegion(Vector3 position)
        {
            if (config == null || position.y < 3500) return false;
            for (int i = 0; i < config.Count.Value; i++)
            {
                var slot = config.Position(i);
                if (Mathf.Abs(position.x - slot.x) < config.Size.Value + 32 && Mathf.Abs(position.z - slot.z) < config.Size.Value + 32) return true;
            }
            return false;
        }
        internal static Vector3 Fallback()
        {
            if (ZoneSystem.instance && ZoneSystem.instance.GetLocationIcon("StartTemple", out var point)) return point + new Vector3(4, 1, 0);
            return new Vector3(4, 50, 0);
        }
        internal static bool Ordinary(Vector3 p) => !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z)
            && Mathf.Abs(p.x) < 9900 && Mathf.Abs(p.z) < 9900 && p.y > -50 && p.y < 1000;
        private static void PersistCharacter(Player player)
        {
            var profile = Game.instance.GetPlayerProfile();
            profile.SavePlayerData(player);
            // Native autosaves may have recorded a logout point inside the dream.
            // Save the current position together with its recovery marker; on successful
            // return this replaces that point without touching the custom spawn point.
            profile.SetLogoutPoint(player.transform.position);
            if (!profile.Save()) throw new InvalidOperationException("Dream character save failed; teleport blocked.");
        }
        internal static ZPackage Packet(string operation, string id)
        { var pkg = new ZPackage(); pkg.Write(operation); pkg.Write(id ?? ""); return pkg; }
        private void Send(string operation, string id) => Send(Packet(operation, id));
        private void Send(ZPackage pkg)
        {
            if (router == null || !ZNet.instance) return;
            long target = ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (target != 0) router.InvokeRoutedRPC(target, SorceryRpcIds.Dream.Request, pkg);
        }
        private void Response(long sender, ZPackage pkg)
        {
            if (!ZNet.instance || (ZNet.instance.IsServer() ? sender != ZNet.GetUID() : sender != ZNet.instance.GetServerPeer()?.m_uid)) return;
            try
            {
                var op = pkg.ReadString(); var id = pkg.ReadString();
                var json = pkg.ReadString(); var room = pkg.ReadZDOID(); var message = pkg.ReadString();
                if (!local) return;
                if (op == "status") { log.LogInfo(global::Localization.instance.Localize(message)); return; }
                if (op == "complete") { if (completed == id) completed = null; return; }
                if (op == "permit")
                {
                    var effect = local.GetSEMan().GetStatusEffects().Find(s => s.name == SorceryPrefabIds.Effects.Dreaming);
                    if (effect && float.TryParse(message, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var duration)) effect.m_ttl = duration;
                    return;
                }
                if (op == "return")
                {
                    if (state == DreamState.Returning || (id != pending && id != session?.id)) return;
                    session = JsonUtility.FromJson<DreamSession>(json);
                    BeginReturn(); return;
                }
                if (id != pending) return;
                pending = null;
                if (op == "error") { state = DreamState.None; Message(message); return; }
                if (op == "none")
                {
                    if (session != null || InDreamRegion(local.transform.position)) BeginReturn();
                    else { state = DreamState.None; Teleport.Release(); }
                    return;
                }
                if (op == "enter")
                {
                    session = JsonUtility.FromJson<DreamSession>(json); roomId = room;
                    // Improve the authoritative return position only locally using loaded
                    // colliders. The server retains its independently derived safe origin.
                    if (DreamTeleportService.SafeSurface(session.origin, out var safe)) session.origin = safe;
                    local.m_customData[SorcerySaveKeys.Dream] = JsonUtility.ToJson(session);
                    PersistCharacter(local);
                    state = DreamState.Entering;
                    if (session.potion)
                    {
                        Teleport.Protect(local);
                        if (!bedEntry.Begin(local, requestedBed)) { BeginReturn(); return; }
                        log.LogInfo("[Dream] Lying down before entry session=" + session.id);
                    }
                    else StartEntryTeleport();
                }
                else if (op == "active" && session != null && session.id == id)
                {
                    state = DreamState.Active; session.state = state;
                    local.m_customData[SorcerySaveKeys.Dream] = JsonUtility.ToJson(session);
                    if (session.potion) local.GetSEMan().RemoveStatusEffect(SorceryPrefabIds.Effects.Dreaming.GetStableHashCode());
                    Teleport.Release();
                    Message(SorceryLocalizationKeys.Dreams.SessionEntered);
                }
            }
            catch (Exception error) { log.LogError("[Dream] Client response failed: " + error); if (session != null) BeginReturn(); }
        }
        private void StartEntryTeleport()
        {
            if (!Teleport.Begin(local, session.destination, Quaternion.identity, roomId, true, config.Timeout.Value)) { BeginReturn(); return; }
            log.LogInfo("[Dream] Entry teleport session=" + session.id + " room=" + roomId);
        }
        internal void BeforeTeleportMove(Player player, float teleportTime) => bedEntry.BeforeMove(player, teleportTime);
        internal void Diagnostics(bool list)
        {
            log.LogInfo("[Dream] state=" + state + " session=" + session?.id + " slot=" + session?.slot + " pending=" + pending);
            if (list)
            {
                if (ZNet.instance && ZNet.instance.IsServer()) server?.Diagnostics(false);
                else Send("list", Guid.NewGuid().ToString("N"));
            }
        }
        internal void CreateRooms()
        {
            if (ZNet.instance && ZNet.instance.IsServer()) server?.Diagnostics(true);
            else Send("create", Guid.NewGuid().ToString("N"));
        }
        private void Message(string token)
        {
            log?.LogDebug("[Dream] Notification: " + token);
        }
        private void OnDestroy()
        {
            bedEntry.Stop();
            builder?.Dispose(); Teleport.Release();
            if (Current == this) Current = null;
        }
    }
}



