using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamRunServer
    {
        internal const string RequestRpc = SorceryRpcIds.DreamRun.Request;
        internal const string ReplyRpc = SorceryRpcIds.DreamRun.Reply;
        private readonly Func<bool> debugEnabled;
        private readonly ManualLogSource log;
        private readonly ZRoutedRpc router;
        private readonly Dictionary<long, float> rate = new Dictionary<long, float>();
        private readonly Dictionary<long, (string request, byte[] reply)> replies = new Dictionary<long, (string, byte[])>();
        private readonly HashSet<string> liveRuns = new HashSet<string>();
        private float nextOrphanSweep;
        internal DreamWorldStore Store { get; private set; }
        internal DreamRunServer(Func<bool> debugEnabled, ManualLogSource log, ZRoutedRpc router)
        { this.debugEnabled = debugEnabled; this.log = log; this.router = router; }
        private bool failed;
        internal void Tick()
        {
            if (Store == null && !failed && ZNetScene.instance.GetPrefab(SorceryPrefabIds.World.DreamRoom))
            {
                try { Store = new DreamWorldStore(); }
                catch (Exception e) { failed = true; log.LogError("[DreamRun] Journal unavailable; entry disabled, ordinary character remains safe: " + e); }
            }
            if (Store == null) return;
            foreach (var run in Store.Journal.runs.ToArray())
            {
                if (run.peer == 0) continue;
                var connected = run.peer == ZNet.GetUID() ? Player.m_localPlayer != null && !ZNet.instance.IsDedicated() : ZNet.instance.GetPeer(run.peer) != null;
                if (!connected || run.state == DreamRunState.Entering && Time.realtimeSinceStartup - run.started > DreamSettings.TransitionTimeout * 3)
                { Suspend(run); continue; }
                if (run.state == DreamRunState.Active) Store.Floors.RemoveEscaped(run, Assignment(run));
            }
            if (Time.realtimeSinceStartup >= nextOrphanSweep)
            {
                nextOrphanSweep = Time.realtimeSinceStartup + 5; liveRuns.Clear();
                foreach (var run in Store.Journal.runs) liveRuns.Add(run.id);
                Store.Floors.CleanOrphans(liveRuns);
            }
        }
        private DreamAssignment Assignment(DreamRun run) => Store.Journal.assignments.Find(a => a.player == run.player && a.slot == run.slot);
        private bool Identity(long sender, out long player, out ZDO character)
        {
            player = 0; character = null;
            if (!ZNet.instance || !ZNet.instance.IsServer()) return false;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null && (sender != ZNet.GetUID() || ZNet.instance.IsDedicated())) return false;
            character = ZDOMan.instance.GetZDO(sender == ZNet.GetUID() ? ZNet.instance.LocalPlayerCharacterID : peer.m_characterID);
            if (character == null || character.GetOwner() != sender) return false;
            player = character.GetLong(ZDOVars.s_playerID, 0);
            return player != 0 && (peer == null || peer.m_playerID == 0 || peer.m_playerID == player);
        }
        private bool Admin(long sender) => debugEnabled() && (sender == ZNet.GetUID() && !ZNet.instance.IsDedicated() || Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender));
        private void Reply(long sender, string op, string request, DreamRun run = null, ZDO room = null, string diagnostic = "")
        {
            var pkg = new ZPackage(); pkg.Write(op); pkg.Write(request);
            pkg.Write(run == null ? "" : DreamCodec.Encode(run)); pkg.Write(room?.m_uid ?? default);
            pkg.Write(diagnostic);
            replies[sender] = (request, pkg.GetArray());
            router.InvokeRoutedRPC(sender, ReplyRpc, pkg);
        }
        internal void Receive(long sender, ZPackage package)
        {
            if (!Identity(sender, out var player, out var character) || package.Size() > 6 * 1024 * 1024) return;
            if (rate.TryGetValue(sender, out var next) && Time.realtimeSinceStartup < next) return;
            rate[sender] = Time.realtimeSinceStartup + 0.05f;
            string request = "";
            try
            {
                var op = package.ReadString(); request = package.ReadString(); var id = package.ReadString(); var revision = package.ReadInt();
                if (request.Length != 32 || id.Length > 32) return;
                if (replies.TryGetValue(sender, out var previous) && previous.request == request)
                { router.InvokeRoutedRPC(sender, ReplyRpc, new ZPackage(previous.reply)); return; }
                if (Store == null) { Reply(sender, "wait", request); return; }
                var run = Store.Journal.runs.Find(r => r.player == player);
                if (op == "hello")
                {
                    if (run != null)
                    {
                        run.peer = sender;
                        if (run.state == DreamRunState.Active || run.state == DreamRunState.Entering) Suspend(run);
                    }
                    Reply(sender, run == null ? "none" : Terminal(run) ? "settle" : "suspended", request, run); return;
                }
                if (op == "potion")
                { if (Admin(sender)) Reply(sender, "potion", request); else Reply(sender, "error", request); return; }
                if (op == "region")
                {
                    if (!Admin(sender)) { Reply(sender, "error", request); return; }
                    var a = Store.Journal.assignments.Find(item => item.player == player);
                    Reply(sender, "region", request, diagnostic: a == null ? "[DreamRun] No region assigned." : "[DreamRun] slot=" + a.slot + " region=" + ((Vector3)a.position) + " size=" + a.size);
                    return;
                }
                if (op == "create")
                {
                    if (!Admin(sender) || !DreamTeleportService.Ordinary(character.GetPosition()) || run != null && run.state != DreamRunState.Suspended)
                    { Reply(sender, "error", request); return; }
                    if (run == null)
                    {
                        var a = Store.Assign(player);
                        run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = Store.Journal.world, player = player, slot = a.slot,
                            size = a.size, origin = character.GetPosition(), destination = (Vector3)a.position + Vector3.up * 0.15f,
                            seed = Guid.NewGuid().GetHashCode(), state = DreamRunState.Suspended, peer = sender };
                        Store.Transaction(() => Store.Journal.runs.Add(run));
                    }
                    var room = Store.Floors.Ensure(run, Assignment(run));
                    Reply(sender, "created", request, run, room); return;
                }
                if (op == "enter")
                {
                    var bedId = package.ReadZDOID(); var debug = package.ReadBool();
                    if (!DreamSaveBoundary.Ready || !DreamTeleportService.Ordinary(character.GetPosition())
                        || character.GetBool(ZDOVars.s_dead, false) || character.GetFloat(ZDOVars.s_health, 0) <= 0
                        || debug && !Admin(sender)) { Reply(sender, "error", request); return; }
                    if (run != null && Terminal(run)) { Reply(sender, "settle", request, run); return; }
                    if (!debug)
                    {
                        var bed = ZDOMan.instance.GetZDO(bedId);
                        var prefab = bed == null ? null : ZNetScene.instance.GetPrefab(bed.GetPrefab());
                        if (!prefab || !prefab.GetComponent<Bed>() || Vector3.Distance(bed.GetPosition(), character.GetPosition()) > 5
                            || bed.GetLong(ZDOVars.s_owner, 0) != 0 && bed.GetLong(ZDOVars.s_owner, 0) != player
                            || run == null && !character.GetBool(DreamRunManager.PermitTag, false)) { Reply(sender, "error", request); return; }
                    }
                    if (run != null && run.state != DreamRunState.Suspended)
                    { Reply(sender, "error", request); return; }
                    var assignment = Store.Assign(player);
                    if (run == null)
                    {
                        run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = Store.Journal.world, player = player, slot = assignment.slot,
                            seed = Guid.NewGuid().GetHashCode(), size = assignment.size, state = DreamRunState.Preparing };
                        Store.Transaction(() => Store.Journal.runs.Add(run));
                    }
                    if (run.confirmed && run.character == null) throw new InvalidOperationException("Dream checkpoint missing.");
                    run.origin = character.GetPosition(); run.heading = character.GetRotation().eulerAngles.y;
                    run.destination = (Vector3)assignment.position + Vector3.up * 0.15f;
                    run.peer = sender; run.started = Time.realtimeSinceStartup; run.request = request;
                    run.potion = !run.confirmed && !debug;
                    run.state = DreamRunState.Entering;
                    Store.Save();
                    var room = Store.Floors.Ensure(run, assignment);
                    ZDOMan.instance.ForceSendZDO(sender, room.m_uid);
                    Reply(sender, "enter", request, run, room); return;
                }
                if (run == null)
                { if (op == "returned") Reply(sender, "done", request); return; }
                if (run.id != id) return;
                if (op == "death") run.peer = sender; // Only the authenticated owner can forfeit their own run.
                if (op == "returned" && run.state == DreamRunState.Suspended && DreamTeleportService.Ordinary(character.GetPosition()))
                { Reply(sender, "done", request); return; }
                if (run.peer != sender) return;
                if (Terminal(run))
                {
                    if (op == "returned" && DreamTeleportService.Ordinary(character.GetPosition()))
                    { Store.Floors.Clean(run); Store.Transaction(() => Store.Journal.runs.Remove(run)); Reply(sender, "done", request); }
                    else Reply(sender, "settle", request, run);
                    return;
                }
                if (op == "death")
                {
                    Store.Transaction(() => { run.state = DreamRunState.DeathPending; run.fragments = 0; });
                    Reply(sender, "settle", request, run); return;
                }
                if (revision != run.revision) { Reply(sender, "error", request); return; }
                if (op == "checkpoint" || op == "ready")
                {
                    if (run.state != DreamRunState.Active && run.state != DreamRunState.Entering) return;
                    var checkpoint = package.ReadLong(); var state = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                    DreamCharacterContext.Validate(state);
                    if (checkpoint <= run.checkpoint || !DreamFloorManager.Contains(Assignment(run), state.position, 2)) return;
                    if (op == "ready" && Vector3.Distance(character.GetPosition(), run.destination) > 5) return;
                    Store.Transaction(() =>
                    {
                        run.character = state; run.checkpoint = checkpoint; run.objects = Store.Floors.Snapshot(run);
                        if (op == "ready") { run.state = DreamRunState.Active; run.confirmed = true; }
                    });
                    if (op == "ready") Reply(sender, "active", request, run);
                    return;
                }
                if (op == "suspend")
                { Suspend(run); Reply(sender, "suspended", request, run); return; }
                if (op == "choice" || op == "wake" || op == "next")
                {
                    var debug = package.ReadBool();
                    if (run.state != DreamRunState.Active || debug && !Admin(sender) || !debug && !AtExit(run, character.GetPosition()))
                    { Reply(sender, "error", request); return; }
                    if (op == "choice")
                    {
                        Store.Transaction(() => DreamRunRules.ClaimFloor(run));
                        Reply(sender, "choice", request, run); return;
                    }
                    if (op == "wake")
                    { Store.Transaction(() => run.state = DreamRunState.RewardPending); Reply(sender, "settle", request, run); return; }
                    if (run.character == null) return;
                    var nextCheckpoint = package.ReadLong();
                    var nextCharacter = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                    DreamCharacterContext.Validate(nextCharacter);
                    if (nextCheckpoint <= run.checkpoint || !DreamFloorManager.Contains(Assignment(run), nextCharacter.position, 2)) return;
                    // Commit the next revision before destroying the old floor. On restart
                    // old geometry is discarded and exactly this checkpoint is rebuilt.
                    Store.Transaction(() => DreamRunRules.Advance(run, nextCharacter, nextCheckpoint));
                    Store.Floors.Clean(run);
                    run.started = Time.realtimeSinceStartup;
                    var room = Store.Floors.Ensure(run, Assignment(run));
                    ZDOMan.instance.ForceSendZDO(sender, room.m_uid); Reply(sender, "floor", request, run, room); return;
                }
                if (op == "returned" && run.state == DreamRunState.Suspended && DreamTeleportService.Ordinary(character.GetPosition()))
                { Store.Floors.Clean(run); Reply(sender, "done", request); }
            }
            catch (Exception e) { log.LogError("[DreamRun] Request failed sender=" + sender + ": " + e); if (request.Length == 32) Reply(sender, "error", request); }
        }
        private bool AtExit(DreamRun run, Vector3 position) => Vector3.Distance(position,
            (Vector3)Assignment(run).position + new Vector3(0, 0.65f, 5 * Assignment(run).size / 16)) <= 3.5f;
        internal void Track(ZDO zdo)
        {
            if (Store == null) return;
            if (!string.IsNullOrEmpty(zdo.GetString(DreamFloorManager.RunTag, ""))) Store.Floors.Track(zdo);
        }
        internal bool Allows(long player, Vector3 from, Vector3 to)
        {
            if (Store == null) return true;
            foreach (var a in Store.Journal.assignments)
            {
                if (!DreamFloorManager.Contains(a, from, 2) && !DreamFloorManager.Contains(a, to, 2)) continue;
                return a.player == player && Store.Journal.runs.Exists(r => r.player == player && r.state == DreamRunState.Active)
                    && DreamFloorManager.Contains(a, from, 2) && DreamFloorManager.Contains(a, to, 2);
            }
            return true;
        }
        private static bool Terminal(DreamRun run) => run.state == DreamRunState.RewardPending || run.state == DreamRunState.DeathPending;
        private void Suspend(DreamRun run)
        {
            Store.Transaction(() => { if (!Terminal(run)) run.state = DreamRunState.Suspended; run.peer = 0; });
            Store.Floors.Clean(run);
        }
    }
}
