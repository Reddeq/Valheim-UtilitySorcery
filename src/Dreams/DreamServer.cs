using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    // All room allocation and RPC authorization live on the server. No local player
    // is required on dedicated servers; only the listen-host identity branch uses it.
    internal sealed class DreamServer
    {
        private readonly DreamConfig config;
        private readonly ManualLogSource log;
        private readonly DreamDungeonBuilder builder;
        private readonly ZRoutedRpc router;
        private DreamInstanceManager pool;
        private bool poolFailed;
        private readonly HashSet<string> acceptedEntries = new HashSet<string>();
        private readonly HashSet<string> greetings = new HashSet<string>();
        private readonly Dictionary<long, float> permits = new Dictionary<long, float>();
        private readonly Dictionary<long, float> rate = new Dictionary<long, float>();
        internal DreamServer(DreamConfig config, ManualLogSource log, DreamDungeonBuilder builder, ZRoutedRpc router)
        { this.config = config; this.log = log; this.builder = builder; this.router = router; }
        internal void Tick()
        {
            if (pool == null && !poolFailed && builder.Registered)
            {
                try { pool = new DreamInstanceManager(config, log); }
                catch (Exception error) { poolFailed = true; log.LogError("[Dream] Pool unavailable: " + error); }
            }
            if (pool == null) return;
            foreach (var item in pool.Journal.sessions.ToArray())
            {
                if (item.slot < 0) continue;
                bool connected = item.peer == ZNet.GetUID() ? !ZNet.instance.IsDedicated() && Player.m_localPlayer != null : ZNet.instance.GetPeer(item.peer) != null;
                if (!connected)
                {
                    log.LogInfo("[Dream] Disconnected session retained for recovery: " + item.id);
                    pool.Retire(item, false);
                }
                else if (item.state != DreamState.Active && Time.realtimeSinceStartup - item.started > config.Timeout.Value * 2)
                {
                    // A connected client may still be frozen inside. Keep its reservation
                    // until an authenticated ordinary-world position or disconnect arrives.
                    item.state = DreamState.Returning;
                    if (Identity(item.peer, out _, out var character) && DreamManager.Ordinary(character.GetPosition()))
                    { pool.Retire(item, true); continue; }
                    item.started = Time.realtimeSinceStartup;
                    pool.Save();
                    Reply(item.peer, "return", item.id, item);
                    log.LogWarning("[Dream] Server transition timeout; returning session=" + item.id);
                }
            }
        }
        internal void Diagnostics(bool create)
        {
            if (create && !DreamConfig.RoomCreationEnabled) { log.LogInfo("[Dream] Room creation disabled in main builds."); return; }
            if (!config.Debug.Value) { log.LogInfo("[Dream] Development diagnostics disabled."); return; }
            if (pool == null) { log.LogInfo("[Dream] Pool unavailable."); return; }
            foreach (var room in pool.Instances)
            {
                if (create) pool.EnsureRoom(room);
                log.LogInfo("[Dream] slot=" + room.Id + " position=" + room.Position + " owner=" + room.Owner + " session=" + room.Session);
            }
        }
        private bool Identity(long sender, out long player, out ZDO character)
        {
            player = 0; character = null;
            if (!ZNet.instance.IsServer()) return false;
            var peer = ZNet.instance.GetPeer(sender);
            var id = sender == ZNet.GetUID() ? ZNet.instance.LocalPlayerCharacterID : peer?.m_characterID ?? default;
            character = ZDOMan.instance.GetZDO(id);
            if (character == null || character.GetOwner() != sender) return false;
            player = character.GetLong(ZDOVars.s_playerID, 0);
            if (peer != null && peer.m_playerID != 0 && peer.m_playerID != player) return false;
            return player != 0;
        }
        private void Reply(long target, string op, string request, DreamSession data = null, ZDOID room = default, string message = "")
        {
            var pkg = DreamManager.Packet(op, request);
            pkg.Write(data == null ? "" : JsonUtility.ToJson(data)); pkg.Write(room); pkg.Write(message);
            router.InvokeRoutedRPC(target, SorceryRpcIds.Dream.Reply, pkg);
        }
        internal void Receive(long sender, ZPackage pkg)
        {
            try
            {
                if (!Identity(sender, out var player, out var character)) return;
                var op = pkg.ReadString(); var id = pkg.ReadString();
                if ((op == "enter" || op == "potion" || op == "create" || op == "list")
                    && (!config.Debug.Value || !(sender == ZNet.GetUID() && !ZNet.instance.IsDedicated()
                        || Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender))))
                { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.DebugDenied); return; }
                if (id.Length > 64) return;
                var existing = pool?.Journal.sessions.Find(s => s.player == player);
                if (op == "potion")
                {
                    permits[player] = Time.realtimeSinceStartup + config.Duration.Value;
                    Reply(sender, "permit", "", message: config.Duration.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return;
                }
                if (op == "returned" && existing == null) { Reply(sender, "complete", id); return; }
                if (op == "hello")
                {
                    if (!greetings.Add(sender + ":" + id)) return;
                    if (existing != null)
                    {
                        // A hello is not proof that the old character has left its room.
                        // Keep the reservation until the returned position is confirmed.
                        existing.state = DreamState.Returning;
                        existing.peer = sender;
                        existing.started = Time.realtimeSinceStartup;
                        pool.Save();
                        Reply(sender, "return", id, existing);
                    }
                    else Reply(sender, "none", id);
                    return;
                }
                if (op == "list" || op == "create")
                {
                    if (op == "create" && !DreamConfig.RoomCreationEnabled) { Reply(sender, "status", id, message: SorceryLocalizationKeys.Dreams.DebugDenied); return; }
                    if (!config.Debug.Value) { Reply(sender, "status", id, message: SorceryLocalizationKeys.Dreams.DebugDenied); return; }
                    if (op == "create" && pool != null) foreach (var room in pool.Instances) pool.EnsureRoom(room);
                    var text = "[Dream] ";
                    if (pool != null) foreach (var r in pool.Instances) text += "slot=" + r.Id + " pos=" + r.Position + " owner=" + r.Owner + " session=" + r.Session + "; ";
                    log.LogInfo(text);
                    Reply(sender, "status", id, message: text);
                    return;
                }
                if (op == "enter")
                {
                    if (rate.TryGetValue(sender, out var last) && Time.realtimeSinceStartup - last < 1) return;
                    rate[sender] = Time.realtimeSinceStartup;
                    if (!DreamConfig.RoomCreationEnabled || !config.Enabled.Value || pool == null || poolFailed) { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.EntryFailed); return; }
                    if (existing != null)
                    {
                        if (existing.request == id && existing.state == DreamState.Entering)
                        { var reused = pool.Instances.Find(r => r.Id == existing.slot); Reply(sender, "enter", id, existing, reused.Room.m_uid); }
                        else Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.SessionBusy);
                        return;
                    }
                    if (acceptedEntries.Contains(sender + ":" + id)) { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.EntryInvalid); return; }
                    var bedId = pkg.ReadZDOID(); var debug = pkg.ReadBool();
                    var origin = character.GetPosition();
                    if (!DreamManager.Ordinary(origin) || character.GetBool(ZDOVars.s_dead, false)) { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.EntryInvalid); return; }
                    if (debug)
                    {
                        if (!config.Debug.Value) { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.DebugDenied); return; }
                    }
                    else
                    {
                        var bed = ZDOMan.instance.GetZDO(bedId);
                        var prefab = bed == null ? null : ZNetScene.instance.GetPrefab(bed.GetPrefab());
                        if (!permits.TryGetValue(player, out var until) || until < Time.realtimeSinceStartup || !prefab || !prefab.GetComponent<Bed>()
                            || Vector3.Distance(bed.GetPosition(), origin) > 5 || (bed.GetLong(ZDOVars.s_owner, 0) != 0 && bed.GetLong(ZDOVars.s_owner, 0) != player))
                        { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.EntryInvalid); return; }
                    }
                    var created = new DreamSession { id = Guid.NewGuid().ToString("N"), request = id, world = ZNet.instance.GetWorldUID(), player = player,
                        peer = sender, state = DreamState.Entering, origin = origin, fallback = DreamManager.Fallback(), rotation = character.GetRotation(), started = Time.realtimeSinceStartup, potion = !debug };
                    var room = pool.Allocate(created);
                    if (room == null) { Reply(sender, "error", id, message: SorceryLocalizationKeys.Dreams.SessionBusy); return; }
                    acceptedEntries.Add(sender + ":" + id);
                    ZDOMan.instance.ForceSendZDO(sender, room.Room.m_uid);
                    Reply(sender, "enter", id, created, room.Room.m_uid);
                    return;
                }
                if (existing == null || existing.id != id || existing.peer != sender) return;
                if (op == "ready")
                {
                    var assigned = pool.Instances.Find(r => r.Id == existing.slot && r.Session == id);
                    if (assigned == null || Vector3.Distance(character.GetPosition(), existing.destination) > assigned.Size) return;
                    if (existing.state != DreamState.Entering && existing.state != DreamState.Active) return;
                    existing.state = DreamState.Active; pool.Save();
                    if (existing.potion) permits.Remove(player);
                    Reply(sender, "active", id, existing);
                    log.LogInfo("[Dream] Server acknowledged active session=" + id);
                }
                else if (op == "exit")
                {
                    existing.state = DreamState.Returning; existing.started = Time.realtimeSinceStartup; pool.Save();
                    Reply(sender, "return", id, existing);
                }
                else if (op == "returned" && existing.state == DreamState.Returning && DreamManager.Ordinary(character.GetPosition()))
                { pool.Retire(existing, true); Reply(sender, "complete", id); }
            }
            catch (Exception error) { log.LogError("[Dream] RPC request rejected/failed sender=" + sender + ": " + error); }
        }
    }
}
