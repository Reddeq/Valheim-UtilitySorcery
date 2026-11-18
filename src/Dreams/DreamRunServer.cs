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
        private readonly Dictionary<string,(int revision,DreamPassageGraph graph)> navigation = new Dictionary<string,(int,DreamPassageGraph)>();
        private readonly Dictionary<long,float> passageRate = new Dictionary<long,float>();
        private float nextOrphanSweep, nextEntryDiagnostic, nextIsolationSweep;
        private long combatSequence;
        internal DreamWorldStore Store { get; private set; }
        internal DreamRunServer(Func<bool> debugEnabled, ManualLogSource log, ZRoutedRpc router)
        { this.debugEnabled = debugEnabled; this.log = log; this.router = router; }
        private bool failed;
        private void SendCombat(long peer, string id, DreamCombatState.Grant grant)
        {
            var packet = new ZPackage(); packet.Write("combat"); packet.Write(""); packet.Write(id);
            packet.Write(grant.Floor); packet.Write(grant.Revision); packet.Write(grant.Sequence); packet.Write(grant.Enabled);
            router.InvokeRoutedRPC(peer, ReplyRpc, packet);
        }
        private void SetCombat(DreamRun run, bool enabled)
        {
            var sequence = ++combatSequence;
            DreamCombatState.Apply(run.id,run.floor,run.revision,sequence,enabled);
            SendCombat(ZRoutedRpc.Everybody,run.id,new DreamCombatState.Grant(run.floor,run.revision,sequence,enabled));
        }
        internal bool Protects(Player player)
        {
            if (Store == null) return false;
            long id = player.GetPlayerID();
            foreach (var run in Store.Journal.runs)
                if (run.player == id) return DreamFloorManager.Contains(run,player.transform.position,2)
                    && !DreamCombatState.Enabled(run.id,run.floor,run.revision);
            return false;
        }
        internal void Tick()
        {
            DreamRoomCatalog.Current?.Poll();
            if (DreamRoomCatalog.Current?.Ready != true) return;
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
                if (!connected || (run.state == DreamRunState.Entering || run.state == DreamRunState.Active
                    && !DreamCombatState.Enabled(run.id,run.floor,run.revision))
                    && Time.realtimeSinceStartup - run.started > DreamSettings.TransitionTimeout * 3)
                { Suspend(run); continue; }
                if (run.state == DreamRunState.Active)
                {
                    Store.Floors.RemoveEscaped(run, Assignment(run));
                    var challenge = run.content?.challenge;
                    if (challenge != null) Store.Floors.EnsureEnemies(run);
                    if (challenge?.CanStart(run.content) == true && DreamCombatState.Enabled(run.id, run.floor, run.revision)
                        && Identity(run.peer, out _, out var character) && !character.GetBool(ZDOVars.s_dead, false)
                        && character.GetFloat(ZDOVars.s_health, 0) > 0)
                    {
                        var candidate = DreamCodec.Copy(run);
                        if (candidate.content.challenge.Start(candidate, DreamFloorPlanner.Sub(character.GetPosition(), run.region)))
                        {
                            Store.Transaction(() => Store.Journal.runs[Store.Journal.runs.IndexOf(run)] = candidate);
                            Store.Floors.EnsureEnemies(candidate); Store.Floors.PublishContent(candidate);
                        }
                    }
                }
            }
            if (Time.realtimeSinceStartup >= nextIsolationSweep)
            {
                nextIsolationSweep = Time.realtimeSinceStartup + 2f;
                foreach (var active in Store.Journal.runs)
                    if (active.peer != 0 && (active.state == DreamRunState.Active || active.state == DreamRunState.Entering))
                        Store.Floors.EvacuateForeignCharacters(active, Assignment(active));
            }
            if (Time.realtimeSinceStartup >= nextOrphanSweep)
            {
                nextOrphanSweep = Time.realtimeSinceStartup + 5; liveRuns.Clear();
                foreach (var run in Store.Journal.runs) liveRuns.Add(run.id);
                foreach (var id in new List<string>(navigation.Keys)) if(!liveRuns.Contains(id))navigation.Remove(id);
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
            string request = "";
            try
            {
                var op = package.ReadString(); request = package.ReadString(); var id = package.ReadString(); var revision = package.ReadInt();
                if (!Guid.TryParseExact(request, "N", out _) || id.Length > 32) return;
                if (op == "bossReward")
                {
                    ReceiveBossReward(sender, player, request, package);
                    return;
                }
                // Exploration has its own small receipts and throttle. It must not
                // replace cached inventory/transition replies or occupy their queue.
                if (op == "passage")
                {
                    try { ReceivePassage(sender,player,character,request,id,revision,package); }
                    catch(Exception error) {log.LogError("[DreamNavigation] Passage persistence/request failed sender="+sender+": "+error);}
                    return;
                }
                if (rate.TryGetValue(sender, out var next) && Time.realtimeSinceStartup < next) return;
                rate[sender] = Time.realtimeSinceStartup + 0.05f;
                if (replies.TryGetValue(sender, out var previous) && previous.request == request)
                { router.InvokeRoutedRPC(sender, ReplyRpc, new ZPackage(previous.reply)); return; }
                if (Store == null) { Reply(sender, failed || DreamRoomCatalog.Current?.FailureReason != null ? "error" : "wait", request); return; }
                var run = Store.Journal.runs.Find(r => r.player == player);
                if (op == "hello")
                {
                    if (run != null)
                    {
                        run.peer = sender;
                        if (run.state == DreamRunState.Active || run.state == DreamRunState.Entering) Suspend(run);
                    }
                    // A newly connected future AI owner starts closed, then receives
                    // the current server grants before taking part in other runs.
                    foreach (var item in DreamCombatState.Grants) SendCombat(sender,item.Key,item.Value);
                    Reply(sender, run == null ? "none" : Terminal(run) ? "settle" : "suspended", request, run); return;
                }
                if (op == "potion")
                { if (Admin(sender)) Reply(sender, "potion", request); else Reply(sender, "error", request); return; }
                if (op == "region")
                {
                    if (!Admin(sender)) { Reply(sender, "error", request); return; }
                    var a = Store.Journal.assignments.Find(item => item.player == player);
                    Reply(sender, "region", request, diagnostic: a == null ? "[DreamRun] No region assigned." : "[DreamRun] slot=" + a.slot + " region=" + ((Vector3)a.position));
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
                            region = a.position, origin = character.GetPosition(), destination = (Vector3)a.position + Vector3.up * 0.15f,
                            seed = Guid.NewGuid().GetHashCode(), state = DreamRunState.Suspended, peer = sender };
                        PrepareFloor(run,a);
                        Store.Transaction(() => Store.Journal.runs.Add(run));
                    }
                    var room = Store.Floors.Ensure(run, Assignment(run));
                    Reply(sender, "created", request, run, room); return;
                }
                if (op == "enter")
                {
                    using var entryTiming = DreamLoadProfile.Measure("server_entry",true);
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
                            seed = Guid.NewGuid().GetHashCode(), region = assignment.position, state = DreamRunState.Preparing,
                            noEntryItems = true };
                        PrepareFloor(run,assignment);
                        Store.Transaction(() => Store.Journal.runs.Add(run));
                    }
                    if (run.confirmed && run.character == null) throw new InvalidOperationException("Dream checkpoint missing.");
                    run.origin = character.GetPosition(); run.heading = character.GetRotation().eulerAngles.y;
                    PrepareFloor(run,assignment);
                    run.peer = sender; run.started = Time.realtimeSinceStartup; run.request = request;
                    run.potion = !run.confirmed && !debug;
                    run.state = DreamRunState.Entering;
                    SetCombat(run,false);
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
                    SetCombat(run,false);
                    Store.Transaction(() => { run.state = DreamRunState.DeathPending; run.rewardFragments = 0; });
                    Reply(sender, "settle", request, run); return;
                }
                if (revision != run.revision) { Reply(sender, "error", request); return; }
                if (op == "combatReady")
                {
                    var root = package.ReadZDOID();
                    if (run.state != DreamRunState.Active || !run.confirmed || !Store.Floors.IsRoot(run,root) || !Store.Floors.HasRoot(run)
                        || !DreamFloorManager.Contains(run,character.GetPosition(),2) || character.GetBool(ZDOVars.s_dead,false)
                        || character.GetFloat(ZDOVars.s_health,0)<=0)
                    { Reply(sender,"error",request); return; }
                    SetCombat(run,true); Reply(sender,"combatActive",request); return;
                }
                if (op == "loot" || op == "sell" || op == "buy" || op == "upgrade" || op == "repair")
                {
                    var floor = package.ReadInt(); var sequence = package.ReadInt();
                    var checkpoint = package.ReadLong(); var state = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                    var target = package.ReadString(); var x = package.ReadInt(); var y = package.ReadInt(); var quality = package.ReadInt();
                    if (run.state != DreamRunState.Active || run.floor != floor || run.content == null || target.Length > 128
                        || character.GetBool(ZDOVars.s_dead, false) || character.GetFloat(ZDOVars.s_health, 0) <= 0)
                    { Reply(sender, "contentDenied", request); return; }
                    var admission = DreamContentTransactions.Admit(run, floor, sequence, checkpoint, request);
                    if (admission == DreamContentAdmission.Replay) { Reply(sender, "content", request, run); return; }
                    DreamCharacterContext.Validate(state);
                    DreamFragments.ValidateInventory(run, state);
                    if (admission != DreamContentAdmission.Apply || !Store.Floors.HasRoot(run)
                        || !DreamFloorManager.Contains(run, character.GetPosition(), 1) || !DreamFloorManager.Contains(run, state.position, 1))
                    { Reply(sender, "contentDenied", request); return; }
                    // Work exclusively on a detached copy. Payment/grant and receipt
                    // share one atomic journal replacement, before any acknowledgement.
                    var candidate = DreamCodec.Copy(run);
                    if (!DreamContentTransactions.Apply(candidate, op, target, x, y, quality, state, character.GetPosition()))
                    { Reply(sender, "contentDenied", request); return; }
                    candidate.character = state; candidate.checkpoint = checked(checkpoint + 1);
                    candidate.content.sequence++; candidate.content.lastOperation = request; candidate.content.operations.Add(request);
                    candidate.objects = Store.Floors.Snapshot(run,candidate);
                    Store.Transaction(() => Store.Journal.runs[Store.Journal.runs.IndexOf(run)] = candidate);
                    Store.Floors.PublishContent(candidate);
                    Reply(sender, "content", request, candidate); return;
                }
                bool schedule = op == "arena" || op == "dungeon";
                if (op == "checkpoint" || op == "ready" || schedule)
                {
                    var validationTiming = DreamPersistenceMetrics.Capture();
                    if (schedule && (!Admin(sender) || run.state != DreamRunState.Active))
                    { Reply(sender, "error", request); return; }
                    if (run.state != DreamRunState.Active && run.state != DreamRunState.Entering) return;
                    var sequence = package.ReadInt();
                    if (sequence != (run.content?.sequence ?? 0)) { if (op != "checkpoint") Reply(sender, "error", request); return; }
                    var checkpoint = package.ReadLong(); var state = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                    DreamCharacterContext.Validate(state);
                    DreamFragments.ValidateInventory(run, state);
                    if (op == "ready" && run.noEntryItems && !run.confirmed && run.character == null
                        && DreamContentTransactions.Decode(state, run.id).NrOfItems() != 0)
                        throw new InvalidOperationException("Weak dream entry requires an empty initial inventory.");
                    if (checkpoint <= run.checkpoint || !DreamFloorManager.Contains(run, state.position, 2))
                    {
                        if(op=="ready" || schedule)
                        {
                            log.LogWarning("[DreamRun] Ready rejected invalid checkpoint/region; run="+run.id+" floor="+run.floor);
                            Reply(sender,"error",request);
                        }
                        return;
                    }
                    if (op == "ready" && !DreamRunRules.AtEntry(run,state.position))
                    {
                        log.LogWarning("[DreamRun] Ready rejected outside accepted entry target; run="+run.id+" floor="+run.floor
                            +" checkpoint="+(Vector3)state.position+" network="+character.GetPosition()+" target="+(Vector3)DreamRunRules.EntryTarget(run));
                        Reply(sender,"error",request);return;
                    }
                    if (op == "ready" && !DreamRunRules.AtEntry(run,character.GetPosition()))
                    {
                        // A shortened native teleport can finish before ZSyncTransform
                        // publishes its new position. Keep the request pending: its
                        // normal retries must still pass both entry checks to commit.
                        if (Time.realtimeSinceStartup >= nextEntryDiagnostic)
                        {
                            nextEntryDiagnostic = Time.realtimeSinceStartup + 5;
                            log.LogWarning("[DreamRun] Ready waiting for network entry position; run="+run.id+" floor="+run.floor
                                +" checkpoint="+(Vector3)state.position+" network="+character.GetPosition()+" target="+(Vector3)DreamRunRules.EntryTarget(run));
                        }
                        return;
                    }
                    using var checkpointTiming = DreamLoadProfile.Measure("server_"+op,op=="ready");
                    Store.Transaction(() =>
                    {
                        run.character = state; run.checkpoint = checkpoint; run.objects = Store.Floors.Snapshot(run,run);
                        if (schedule) { run.nextFloorKind = op == "arena" ? DreamFloorKind.Arena : DreamFloorKind.Dungeon; run.hasFloorOverride = true; }
                        if (op == "ready") { run.state = DreamRunState.Active; run.confirmed = true; run.previousFloor=null; }
                    });
                    Store.Floors.PublishContent(run);
                    if (op == "ready") { Store.Floors.CleanPrevious(run); Reply(sender, "active", request, run); }
                    else if (schedule) Reply(sender, "scheduled", request, run);
                    if (DreamPreparationProfile.Enabled) log.LogInfo("[DreamCheckpoint] side=server " + validationTiming.Report());
                    return;
                }
                if (op == "suspend")
                { Suspend(run); Reply(sender, "suspended", request, run); return; }
                if (op == "wake" || op == "next")
                {
                    using var transitionTiming = DreamLoadProfile.Measure("server_"+op,true);
                    var debug = package.ReadBool(); var anchor=package.ReadZDOID();
                    if (run.state != DreamRunState.Active || !DreamProgression.CanExit(run.layout, run.content, op == "next")
                        || character.GetBool(ZDOVars.s_dead, false) || character.GetFloat(ZDOVars.s_health, 0) <= 0
                        || debug && !Admin(sender) || !debug && !AtExit(run, anchor, character.GetPosition(),op=="next"))
                    { Reply(sender, op == "next" && run.state == DreamRunState.Active ? "nextDenied" : "error", request); return; }
                    if (op == "wake")
                    {
                        if (package.ReadInt() != (run.content?.sequence ?? 0)) { Reply(sender, "error", request); return; }
                        var checkpoint = package.ReadLong(); var state = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                        DreamCharacterContext.Validate(state); DreamFragments.ValidateInventory(run, state);
                        if (checkpoint <= run.checkpoint || !DreamFloorManager.Contains(run, state.position, 2)) return;
                        long amount = DreamFragments.Count(DreamContentTransactions.Decode(state, run.id));
                        SetCombat(run, false);
                        Store.Transaction(() => { run.character = state; run.checkpoint = checkpoint;
                            run.rewardFragments = amount; run.state = DreamRunState.RewardPending; });
                        Reply(sender, "settle", request, run); return;
                    }
                    if (run.character == null) return;
                    if (package.ReadInt() != (run.content?.sequence ?? 0)) { Reply(sender, "error", request); return; }
                    var nextCheckpoint = package.ReadLong();
                    var nextCharacter = DreamCodec.Decode<DreamCharacterState>(package.ReadString());
                    DreamCharacterContext.Validate(nextCharacter);
                    DreamFragments.ValidateInventory(run, nextCharacter);
                    if (nextCheckpoint <= run.checkpoint || !DreamFloorManager.Contains(run, nextCharacter.position, 2)) return;
                    SetCombat(run, false);
                    // Persist both checkpoints before creating the new root. The old floor
                    // remains recoverable until the client confirms physical readiness.
                    Store.Transaction(() =>
                    {
                        var previous=DreamCodec.Copy(run);
                        previous.character=DreamCodec.Copy(nextCharacter);previous.checkpoint=nextCheckpoint;
                        previous.objects=Store.Floors.Snapshot(run,previous);
                        DreamRunRules.Advance(run, nextCharacter, nextCheckpoint);
                        run.previousFloor=previous;PrepareFloor(run,Assignment(run));
                    });
                    run.started = Time.realtimeSinceStartup;
                    var room = Store.Floors.Ensure(run, Assignment(run));
                    ZDOMan.instance.ForceSendZDO(sender, room.m_uid); Reply(sender, "floor", request, run, room); return;
                }
                if (op == "returned" && run.state == DreamRunState.Suspended && DreamTeleportService.Ordinary(character.GetPosition()))
                { Store.Floors.Clean(run); Reply(sender, "done", request); }
            }
            catch(DreamRegionUnavailableException e)
            {log.LogWarning("[DreamRun] "+e.Message);if(request.Length==32)Reply(sender,"full",request);}
            catch (Exception e) { log.LogError("[DreamRun] Request failed sender=" + sender + ": " + e); if (request.Length == 32) Reply(sender, "error", request); }
        }
        private void ReceivePassage(long sender,long player,ZDO character,string request,string id,int revision,ZPackage package)
        {
            if (Store == null || package.Size()>512 || passageRate.TryGetValue(sender,out float next) && Time.realtimeSinceStartup<next) return;
            passageRate[sender]=Time.realtimeSinceStartup+.05f;
            var run=Store.Journal.runs.Find(r=>r.player==player);
            int floor=package.ReadInt(); string passage=package.ReadString();
            DreamPoint before=package.ReadVector3(),after=package.ReadVector3();
            if(passage.Length>80 || !DreamPassageState.CanExplore(run,sender,player,id,revision,floor)) return;
            bool accepted=run.exploredPassages?.Contains(passage)==true;
            if(!accepted && DreamCombatState.Enabled(run.id,run.floor,run.revision) && !character.GetBool(ZDOVars.s_dead,false)
                && character.GetFloat(ZDOVars.s_health,0)>0 && Store.Floors.HasRoot(run))
            {
                if(!navigation.TryGetValue(id,out var cached) || cached.revision!=revision)
                { cached=(revision,new DreamPassageGraph(run.layout,run.region)); navigation[id]=cached; }
                var prefab=ZNetScene.instance.GetPrefab("Player"); var capsule=prefab ? prefab.GetComponent<CapsuleCollider>() : null;
                float radius=capsule?Math.Max(.3f,capsule.radius):.35f,height=capsule?Math.Max(1.8f,capsule.height):1.8f;
                accepted=DreamPassageState.Accept(cached.graph,passage,before,after,DreamFloorPlanner.Sub(character.GetPosition(),run.region),radius,height);
                if(accepted) Store.Transaction(()=> { run.exploredPassages ??= new List<string>(); run.exploredPassages.Add(passage); });
            }
            var reply=new ZPackage(); reply.Write("passage"); reply.Write(request); reply.Write(id); reply.Write(revision); reply.Write(floor);
            reply.Write(passage); reply.Write(accepted); router.InvokeRoutedRPC(sender,ReplyRpc,reply);
        }
        private readonly Dictionary<(long peer, int operation), float> rewardRate = new Dictionary<(long, int), float>();
        private void ReceiveBossReward(long sender, long player, string request, ZPackage package)
        {
            if (Store == null || package.Size() > 512) return;
            string id = package.ReadString(); bool select = package.ReadBool(), acknowledge = package.ReadBool();
            bool unlock = package.ReadBool(); int skill = package.ReadInt(); float from = package.ReadSingle();
            int maxedSkill = package.ReadInt();
            var rateKey = (sender, acknowledge ? 3 : maxedSkill != 0 ? 2 : select ? 1 : 0);
            if (rewardRate.TryGetValue(rateKey, out float next) && Time.realtimeSinceStartup < next) return;
            rewardRate[rateKey] = Time.realtimeSinceStartup + .05f;
            var reward = id.Length == 0 ? Store.Journal.bossRewards?.Find(r => r.player == player && !r.acknowledged)
                : Store.Journal.bossRewards?.Find(r => r.player == player && r.id == id);
            if (reward != null)
            {
                if (maxedSkill != 0)
                    Store.Transaction(() => DreamBossRewards.ReplaceMaxed(reward, maxedSkill, skill, from));
                // Client owns native Skills, but can only propose a choice for an
                // already journalled server victory. The durable choice is immutable.
                if (select && !reward.selected)
                {
                    if (skill != 0 && !DreamSkillReward.Eligible((global::Skills.SkillType)skill)) return;
                    Store.Transaction(() => DreamBossRewards.Select(reward, unlock, skill, from));
                }
                if (acknowledge && reward.selected && !reward.acknowledged)
                {
                    if (reward.skill != skill || reward.unlock != unlock) return;
                    // Audit the owner-derived target after its native profile flush.
                    // This RPC never mutates any character skill or grants a victory.
                    Store.Transaction(() => { reward.from = from;
                        reward.target = skill == 0 ? 0 : Math.Min(global::Skills.c_MaxSkillLevel, from + 1);
                        reward.acknowledged = true; });
                }
            }
            var reply = new ZPackage(); reply.Write("bossReward"); reply.Write(request);
            reply.Write(reward == null ? "" : DreamCodec.Encode(reward));
            router.InvokeRoutedRPC(sender, ReplyRpc, reply);
        }
        private void PrepareFloor(DreamRun run,DreamAssignment assignment)
        {
            using var timing = DreamLoadProfile.Measure("server_plan_content",true);
            DreamLootCatalog.Current.PrepareResources();
            run.region=assignment.position;
            if(run.layout==null)
            {
                using (DreamLoadProfile.Measure("server_layout",true)) run.layout=DreamProgression.Generate(run.seed,run.floor,encounterPlan:DreamEncounterSchedule.Plan(run));
                using (DreamLoadProfile.Measure("server_content",true)) run.content=DreamLootPlanner.Generate(run.layout);
                DreamEncounterSchedule.Record(run);
                if(run.character!=null) run.character.position=DreamFloorPlanner.Add(run.region,run.layout.spawn);
            }
            run.destination=DreamFloorPlanner.Add(run.region,run.layout.spawn);
            using (DreamLoadProfile.Measure("server_placement",true)) DreamContentPlacement.Resolve(run);
            DreamConfiguration.ValidateResources(run.content);
        }
        private bool AtExit(DreamRun run,ZDOID anchor,Vector3 position,bool next)
        {
            var root=ZDOMan.instance.GetZDO(anchor);
            return root!=null && Store.Floors.IsRoot(run,anchor) && root.GetPrefab()==SorceryPrefabIds.World.DreamRoom.GetStableHashCode()
                && root.GetString(DreamFloorManager.RunTag,"")==run.id && root.GetInt(DreamFloorManager.FloorTag,0)==run.floor
                && root.GetInt(DreamFloorManager.RevisionTag,0)==run.revision && root.GetBool(DreamFloorManager.CompleteTag,false)
                && Vector3.Distance(root.GetPosition(),Assignment(run).position)<.1f
                && Vector3.Distance(position,DreamFloorPlanner.Add(run.region,next?run.layout.next:run.layout.wake))<=3.5f;
        }
        internal void Track(ZDO zdo)
        {
            if (Store == null) return;
            if (!string.IsNullOrEmpty(zdo.GetString(DreamFloorManager.RunTag, ""))) Store.Floors.Track(zdo);
        }
        internal void EnemyRemoved(ZDO zdo)
        {
            if (Store == null || !DreamEnemyRuntime.IsEnemy(zdo)) return;
            float health = zdo.GetFloat(ZDOVars.s_health, float.MaxValue);
            if (!DreamPoint.FiniteValue(health) || health > 0) return;
            var enemy = zdo.GetString(SorceryZdoKeys.Dream.Enemy, "");
            if (enemy.Length == 0) return; // Intentional floor unload.
            var run = Store.Journal.runs.Find(r => r.id == zdo.GetString(DreamFloorManager.RunTag,""));
            if (run == null) return;
            int floor = zdo.GetInt(DreamFloorManager.FloorTag,0), revision = zdo.GetInt(DreamFloorManager.RevisionTag,0);
            var candidate = DreamCodec.Copy(run);
            if (!DreamEnemyLedger.Retire(candidate,floor,revision,enemy, DreamFloorPlanner.Sub(zdo.GetPosition(),run.region))) return;
            Store.Transaction(() => Store.Journal.runs[Store.Journal.runs.IndexOf(run)] = candidate);
            Store.Floors.PublishContent(candidate);
        }
        internal void EnemyDied(long sender, ZDOID id)
        {
            if (!ZNet.instance || !ZNet.instance.IsServer() || Store == null) return;
            var data = ZDOMan.instance.GetZDO(id);
            if (data == null || data.GetOwner() != sender || !DreamEnemyRuntime.IsEnemy(data)) return;
            float health = data.GetFloat(ZDOVars.s_health, float.MaxValue);
            if (!DreamPoint.FiniteValue(health) || health > 0) return;
            var run = Store.Journal.runs.Find(r => r.id == data.GetString(DreamFloorManager.RunTag, ""));
            if (run == null || data.GetInt(DreamFloorManager.FloorTag, 0) != run.floor || data.GetInt(DreamFloorManager.RevisionTag, 0) != run.revision) return;
            var enemy = run.content?.enemies?.Find(e => e.id == data.GetString(SorceryZdoKeys.Dream.Enemy, ""));
            if (enemy == null || enemy.wave > 0 && !enemy.spawned) return;
            if (!enemy.dead && (run.state != DreamRunState.Active || !DreamCombatState.Enabled(run.id, run.floor, run.revision))) return;
            try
            {
                if (!enemy.dead) EnemyRemoved(data);
                router.InvokeRoutedRPC(sender, SorceryRpcIds.DreamRun.EnemyDeathAck, id);
            }
            catch (Exception error) { log.LogError("[DreamRun] Death journal failed; run=" + run.id + ": " + error); }
        }
        internal bool Allows(long player, Vector3 from, Vector3 to)
        {
            if (Store == null) return true;
            foreach (var a in Store.Journal.assignments)
            {
                if (!DreamFloorManager.Contains(a, from, 2) && !DreamFloorManager.Contains(a, to, 2)) continue;
                var run=Store.Journal.runs.Find(r=>r.player==player && r.state==DreamRunState.Active);
                return a.player==player && run!=null && DreamFloorManager.Contains(run,from,2) && DreamFloorManager.Contains(run,to,2);
            }
            return true;
        }
        private static bool Terminal(DreamRun run) => run.state == DreamRunState.RewardPending || run.state == DreamRunState.DeathPending;
        private void Suspend(DreamRun run)
        {
            navigation.Remove(run.id);
            SetCombat(run,false);
            Store.Transaction(() => {
                if (run.previousFloor == null && Store.Floors.HasRoot(run)) run.objects = Store.Floors.Snapshot(run,run);
                if (!Terminal(run)) { DreamRunRules.RollbackTransition(run); run.state = DreamRunState.Suspended; } run.peer = 0;
            });
            Store.Floors.Clean(run);
        }
    }
}
