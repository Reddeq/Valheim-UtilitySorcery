using System;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamRunManager : MonoBehaviour
    {
        internal const string PermitTag = SorceryZdoKeys.Dream.Permit;
        internal static DreamRunManager Current { get; private set; }
        internal readonly DreamTeleportService Teleport = new DreamTeleportService();
        private readonly DreamBedEntry bedEntry = new DreamBedEntry();
        private Func<bool> debugEnabled;
        private ManualLogSource log;
        private SorceryPersistence progression;
        private ZRoutedRpc router;
        private DreamRunServer server;
        private Player player;
        private DreamRun run;
        private DreamCharacterContext context;
        private Bed bed;
        private string pending, pendingOp, pendingContentTarget;
        private byte[] requestBytes;
        private float deadline, nextRetry, nextSave, nextServerTick;
        private bool entering, returning, initialized, brokenArchive, settlementAuthorized, checkpointFailed, retryFinish;
        private bool contentPending;
        private float nextSaveError;
        private float nextPermit, nextLifecycleError;
        private int returnAttempt;
        private DreamLoadProfile loadProfile;
        private readonly DreamWakeSequence wakeSequence = new DreamWakeSequence();
        private DreamWakeTotem requestedTotem, spinningTotem;
        private DreamCandle transitionCandle;
        private Audio.SorceryAudioRegistry candleAudio;
        private AudioSource candleSound;
        private bool candleSoundFailed;
        private float nextRewardPoll;
        private string rewardRequest;
        private void BeginLoadProfile()
        {
            if (!DreamPreparationProfile.Enabled) return;
            loadProfile?.Finish(false); loadProfile = new DreamLoadProfile();
        }
        internal bool HoldsCombat(ZDO enemy) => Teleport.Protected && run != null
            && enemy.GetString(DreamFloorManager.RunTag, "") == run.id
            && (entering || returning || run.state != DreamRunState.Active || pendingOp == "next" || pendingOp == "wake" || pendingOp == "suspend");
        internal static bool ProtectsFromDamage(Character target) => target is Player player
            && Current && ZNet.instance && ZNet.instance.IsServer() && Current.server?.Protects(player) == true;
        internal bool Active => context != null && !returning;
        internal string RunId => context?.DreamItemsInstalled == true ? run?.id : null;
        internal int Floor => run?.floor ?? 0;
        internal DreamSpawnScope.Stamp SpawnStamp => RunId != null ? DreamSpawnScope.Stamp.FromRun(run) : default;
        internal DreamSpawnScope.Stamp CharacterStamp(Player local) => DreamCharacterContext.IsDreamInventory(local)
            && DreamCharacterContext.Current.RunId == run?.id ? DreamSpawnScope.Stamp.FromRun(run) : default;
        internal int Revision => run?.revision ?? 0;
        internal DreamRun NavigationRun => run;
        internal bool NavigationTracks => CanUseContent && !entering && DreamCombatState.Enabled(RunId,Floor,Revision);
        internal bool NavigationApplies(DreamRoom room) => AtmosphereApplies(room) && run.state == DreamRunState.Active && !entering;
        internal void InvalidateNavigation() => DreamRoom.ForRun(RunId)?.GetComponentInChildren<DreamNavigationController>(true)?.ResetSample();
        internal void SendPassage(string request,string id,DreamPoint before,DreamPoint after)
        {
            if(!NavigationTracks)return;
            var packet=Packet("passage",request);packet.Write(Floor);packet.Write(id);packet.Write((Vector3)before);packet.Write((Vector3)after);Send(packet.GetArray());
        }
        internal void ConfirmPassage(string id)
        {
            if(run==null)return;
            run.exploredPassages ??= new System.Collections.Generic.List<string>();
            if(run.exploredPassages.Contains(id))return;
            run.exploredPassages.Add(id);DreamPersistence.Store(player,run);
        }
        internal DreamFloorLayout AmbientLayout => MusicApplies ? run?.layout : null;
        internal bool MusicApplies => isActiveAndEnabled && Active && run != null && player && player == Player.m_localPlayer
            && !player.IsDead() && player.GetHealth() > 0 && run.state != DreamRunState.DeathPending && run.state != DreamRunState.RewardPending
            && ZNet.instance && ZNetScene.instance && !ZNet.instance.IsDedicated();
        internal bool AtmosphereApplies(DreamRoom room) => MusicApplies && run?.layout != null
            && run.state != DreamRunState.DeathPending && run.state != DreamRunState.RewardPending
            && room.Data != null && room.Data.GetString(DreamFloorManager.RunTag, "") == run.id
            && room.Data.GetInt(DreamFloorManager.RevisionTag, 0) == run.revision && Inside(player.transform.position, 2);
        internal bool Inside(Vector3 point, float margin = 0) => run?.layout != null
            && run.layout.bounds.Contains(DreamFloorPlanner.Sub(point,run.region),margin);
        // The NPC's network owner may be on the server rather than the sleeping player's client.
        internal bool TryOrdinaryOriginAt(Vector3 position, out Vector3 origin)
        {
            origin = Vector3.positiveInfinity;
            bool Match(DreamRun candidate) => candidate != null
                && Mathf.Abs(position.x - candidate.region.x) <= DreamFloorPlanner.RegionHalfSize + 40
                && Mathf.Abs(position.z - candidate.region.z) <= DreamFloorPlanner.RegionHalfSize + 40
                && position.y >= candidate.region.y - 52 && position.y <= candidate.region.y + 60;
            if (Match(run) && DreamTeleportService.Ordinary(run.origin))
            { origin = run.origin; return true; }
            if (ZNet.instance && ZNet.instance.IsServer() && server?.Store != null)
                foreach (var candidate in server.Store.Journal.runs)
                    if (Match(candidate) && DreamTeleportService.Ordinary(candidate.origin))
                    { origin = candidate.origin; return true; }
            return false;
        }
        internal void UseExit(bool next,ZDOID root, DreamWakeTotem totem = null, DreamCandle candle = null)
        {
            if (!CanUseContent) return;
            requestedTotem = next ? null : totem;
            Action(next?"next":"wake",false,root,candle);
        }
        private void RestoreDescent()
        {
            if (transitionCandle) transitionCandle.SetLit(true);
            transitionCandle = null; Teleport.CandleFade.Clear();
        }
        private void PlayCandleBlow()
        {
            if (candleSoundFailed || ZNet.instance && ZNet.instance.IsDedicated()) return;
            try
            {
                if (candleAudio == null)
                {
                    candleAudio = new Audio.SorceryAudioRegistry(log);
                    candleAudio.Register("dream_candle_blow", "UtilitySorcery.Dreams.CandleBlow");
                }
                var clip = candleAudio.Resolve("dream_candle_blow");
                if (!clip) { candleSoundFailed = true; return; }
                if (!candleSound)
                {
                    // The manager outlives the old room; unloading a floor cannot
                    // cut off this one-shot. Native AudioListener master gain applies.
                    candleSound = gameObject.AddComponent<AudioSource>();
                    candleSound.playOnAwake = false; candleSound.loop = false;
                    candleSound.spatialBlend = 0; candleSound.volume = 1;
                }
                // AudioMan returns power gain (10^(dB/10)); AudioSource expects amplitude.
                candleSound.PlayOneShot(clip, Mathf.Sqrt(AudioMan.GetSFXVolume()));
            }
            catch (Exception error)
            { candleSoundFailed = true; log.LogWarning("[DreamCandle] Blow sound unavailable: " + error); }
        }
        internal static bool AllowsInteraction(long player, Vector3 from, Vector3 to)
        {
            var manager = Current;
            if (!manager) return true;
            if (ZNet.instance && ZNet.instance.IsServer()) return manager.server?.Allows(player, from, to) ?? true;
            return manager.RunId == null || manager.player.GetPlayerID() != player || manager.Inside(from, 2) && manager.Inside(to, 2);
        }
        internal void Track(ZDO zdo)
        {
            if (!ZNet.instance || !ZNetScene.instance) return;
            if (string.IsNullOrEmpty(zdo.GetString(DreamFloorManager.RunTag, ""))) return;
            var prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            if (!prefab || prefab.GetComponent<Player>()) return;
            if (ZNet.instance.IsServer()) server?.Track(zdo);
        }
        internal void EnemyRemoved(ZDO zdo) => server?.EnemyRemoved(zdo);
        internal DreamRun DisplayRun => Active && !entering ? run : null;
        internal bool CanUseContent => DisplayRun?.state == DreamRunState.Active && !returning && pending == null && !Teleport.Protected;
        internal void UseContent(string operation, string target, int x = -1, int y = -1, int quality = 0)
        {
            if (!CanUseContent || run.content == null || !player || player.IsDead() || player.GetHealth() <= 0) return;
            Teleport.Protect(player);
            try
            {
                Checkpoint(false);
                contentPending = true;
                pendingContentTarget = target;
                Request(operation, p =>
                {
                    p.Write(run.floor); p.Write(run.content.sequence); p.Write(run.checkpoint); p.Write(DreamCodec.Encode(run.character));
                    p.Write(target); p.Write(x); p.Write(y); p.Write(quality);
                });
            }
            catch { contentPending = false; SuspendAndReturn(false); throw; }
        }
        internal bool CanResume => initialized && !brokenArchive && run != null && run.state == DreamRunState.Suspended;
        internal bool CanOpenShowroom => initialized && !brokenArchive && context == null && !returning && !entering && pending == null && !Teleport.Protected;
        internal bool CanConsume(Player local) => PlayerAuthority.IsLocalOwner(local) && context == null && !returning && !(DreamRoomShowroom.Current && DreamRoomShowroom.Current.Busy);
        internal Vector3? OrdinarySavePosition => returning && run != null ? (Vector3?)run.origin : null;
        internal void Initialize(SorceryPersistence progression, Func<bool> debugEnabled, ManualLogSource log)
        { this.debugEnabled = debugEnabled; this.progression = progression; this.log = log; Current = this; }
        internal void UnsupportedSaveLayout() => log?.LogError("[DreamRun] Unsupported native Player.Save format/layout; dream entry disabled, ordinary save method left unchanged.");
        private long Server => ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
        internal bool DebugAllowed => debugEnabled() && PlayerAuthority.IsLocalOwner(Player.m_localPlayer) && ZNet.instance
            && (ZNet.instance.IsServer() || Jotunn.Managers.SynchronizationManager.Instance.PlayerIsAdmin);
        private void Update()
        {
            if (debugEnabled == null) return;
            DreamPreparationProfile.Flush();
            DreamLoadProfile.Flush();
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null)
            { if (router != null) ResetWorld(); return; }
            if (router != ZRoutedRpc.instance)
            {
                ResetWorld(); router = ZRoutedRpc.instance;
                server = new DreamRunServer(debugEnabled, log, router);
                router.Register<ZPackage>(SorceryRpcIds.DreamRun.Request, server.Receive);
                router.Register<ZDOID>(SorceryRpcIds.DreamRun.EnemyDeath, server.EnemyDied);
                router.Register<ZDOID>(SorceryRpcIds.DreamRun.EnemyDeathAck, DreamEnemyDeath.Acknowledge);
                router.Register<ZPackage>(SorceryRpcIds.DreamRun.Reply, Receive);
                router.Register<ZPackage>(SorceryRpcIds.DreamRun.IsolationReturn, DreamEntityIsolation.ReceiveReturn);
            }
            try
            {
                // Poll each rendered/server frame, independent of journal Tick.
                DreamRoomCatalog.Current?.Poll();
                loadProfile?.ObserveFrame();
                if (ZNet.instance.IsServer() && Time.realtimeSinceStartup >= nextServerTick)
                { nextServerTick = Time.realtimeSinceStartup + 1; server.Tick(); }
                if (ZNet.instance.IsDedicated()) return;
                var local = Player.m_localPlayer;
                if (!PlayerAuthority.IsLocalOwner(local)) return;
                if (player != local)
                {
                    player = local;
                    try { run = DreamPersistence.Find(player, ZNet.instance.GetWorldUID()); }
                    catch (Exception e) { brokenArchive = true; log.LogError("[DreamRun] Character archive preserved; dream entry disabled: " + e); }
                    Request(run?.state == DreamRunState.DeathPending ? "death" : "hello");
                }
                if (!initialized && pending == null && Time.realtimeSinceStartup >= nextRetry) Request("hello");
                if (initialized && Time.realtimeSinceStartup >= nextRewardPoll && progression.CanWrite(player))
                    PollBossReward();
                if (Time.realtimeSinceStartup >= nextPermit)
                {
                    nextPermit = Time.realtimeSinceStartup + 0.2f;
                    player.GetComponent<ZNetView>().GetZDO().Set(PermitTag,
                        player.GetSEMan().HaveStatusEffect(SorceryPrefabIds.Effects.Dreaming.GetStableHashCode()));
                }
                Teleport.Tick();
                if (wakeSequence.Active)
                {
                    // Presentation may disappear when a room unloads. Settlement
                    // still completes; there is no coroutine/object callback to await.
                    if (wakeSequence.Ready(Time.realtimeSinceStartup, spinningTotem && spinningTotem.isActiveAndEnabled))
                    { ClearWake(); Settle(); }
                    else spinningTotem.Spin(wakeSequence.Elapsed(Time.realtimeSinceStartup));
                    return;
                }
                if (retryFinish && Time.realtimeSinceStartup >= nextSave) { nextSave = Time.realtimeSinceStartup + 5; FinishReturn(); }
                if (checkpointFailed && context != null && !returning) { checkpointFailed = false; SuspendAndReturn(false); return; }
                if (pending != null && Time.realtimeSinceStartup >= nextRetry)
                {
                    if (pendingOp == "next" && Teleport.CandleFade.Active && !Teleport.CandleFade.ReadyToSend(Time.realtimeSinceStartup))
                        nextRetry = Time.realtimeSinceStartup;
                    else { nextRetry = Time.realtimeSinceStartup + 1; Send(requestBytes); }
                }
                if (pending != null && Time.realtimeSinceStartup > deadline)
                {
                    var operation = pendingOp; ClearRequest();
                    log.LogWarning("[DreamRun] Request timed out; operation="+operation+" floor="+run?.floor+" seed="+run?.seed);
                    if (operation == "hello") { Request("hello"); return; }
                    Message(ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.Dreams.EntryFailed);
                    if (context != null)
                    {
                        if (run.state == DreamRunState.DeathPending) BeginReturn();
                        else SuspendAndReturn(!contentPending);
                    }
                }
                if (bedEntry.Waiting)
                {
                    if (!bedEntry.Valid) { SuspendAndReturn(); return; }
                    if (bedEntry.Ready) { bedEntry.FadeStarted(); StartTeleport(true); }
                }
                if (Teleport.InFlight)
                {
                    if(Teleport.GeometryFailure is string geometryFailure)
                    {
                        log.LogError("[DreamRun] Floor rejected; returning immediately: "+geometryFailure);
                        Teleport.Cancel();SuspendAndReturn(false);return;
                    }
                    if (Time.realtimeSinceStartup > Teleport.Deadline)
                    {
                        log.LogWarning("[DreamRun] Teleport timed out; returning="+returning+" floor="+run?.floor+" seed="+run?.seed
                            +" position="+player.transform.position+" target="+Teleport.Target+" room="+Teleport.Room
                            +" areaReady="+(ZNetScene.instance && ZNetScene.instance.IsAreaReady(Teleport.Target))+" readiness="+Teleport.ReadinessBlocker);
                        Teleport.Cancel(); if (returning) RetryReturn(); else SuspendAndReturn(); return;
                    }
                    if (!player.IsTeleporting() && Teleport.Ready() && Vector3.Distance(player.transform.position, Teleport.Target) < 3 && Teleport.Ready(true))
                    {
                        Teleport.InFlight = false;
                        if (returning) FinishReturn();
                        else if (entering) { loadProfile?.Phase("server_confirmation_wait"); SendCheckpoint("ready"); }
                    }
                }
                if (context != null && !entering && !returning && pending == null)
                {
                    if (!Inside(player.transform.position, 1))
                    { SuspendAndReturn(); return; }
                    if (Time.realtimeSinceStartup >= nextSave) { nextSave = Time.realtimeSinceStartup + 5; Checkpoint(); }
                }
            }
            catch (Exception e)
            {
                if (Time.realtimeSinceStartup >= nextLifecycleError)
                { nextLifecycleError = Time.realtimeSinceStartup + 10; log.LogError("[DreamRun] Lifecycle failed; ordinary save projection retained: " + e); }
                if (context != null && !returning) SuspendAndReturn();
            }
        }
        private void ResetWorld()
        {
            RestoreDescent();
            if (candleSound) candleSound.Stop();
            ClearWake(); requestedTotem = null;
            DreamMusicController.ResetCurrent();
            DreamArenaValidationCache.Clear();
            DreamCombatState.Clear();
            DreamLayoutValidationCache.Clear();
            DreamEntityIsolation.Clear();
            loadProfile?.Finish(false); loadProfile = null;
            DreamAtmosphereController.RestoreCurrent();
            bedEntry.Stop();
            if (context != null)
            {
                if (context.Player)
                {
                    try { Checkpoint(false); } catch (Exception e) { log.LogError("[DreamRun] World teardown retained the last valid checkpoint: " + e); }
                    context.Restore();
                }
                else DreamCharacterContext.ForgetDestroyed();
            }
            context = null; Teleport.Release(); router = null; server = null; player = null; run = null;
            entering = returning = initialized = brokenArchive = settlementAuthorized = checkpointFailed = retryFinish = contentPending = false; ClearRequest();
            rewardRequest = null; nextRewardPoll = 0;
        }
        internal bool RequestBed(Bed source, Player local)
        {
            if (DreamRoomShowroom.Current && DreamRoomShowroom.Current.Busy) return true;
            if (!PlayerAuthority.IsLocalOwner(local)) return false;
            if (local != player || !initialized || brokenArchive || context != null || pending != null || !source || !source.m_spawnPoint
                || local.IsDead() || local.GetHealth() <= 0 || local.IsTeleporting() || local.IsAttached() || local.InCutscene()
                || !PrivateArea.CheckAccess(source.transform.position, 0f, true, false))
            { Message(ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.Dreams.EntryInvalid); return true; }
            var view = source.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) { Message(ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.Dreams.EntryInvalid); return true; }
            bed = source;
            Request("enter", p => { p.Write(view.GetZDO().m_uid); p.Write(false); }); return true;
        }
        private void Request(string operation, Action<ZPackage> body = null, float sendDelay = 0)
        {
            if (router == null || !player || pending != null) return;
            pending = Guid.NewGuid().ToString("N"); pendingOp = operation;
            if (operation == "enter") BeginLoadProfile();
            var package = Packet(operation, pending); body?.Invoke(package);
            requestBytes = package.GetArray(); deadline = Time.realtimeSinceStartup + DreamSettings.TransitionTimeout * 2;
            // Respect the existing server's 50ms admission throttle, including a
            // local host whose active response arrives in the ready call stack.
            nextRetry = Time.realtimeSinceStartup + (sendDelay > 0 ? sendDelay : operation == "combatReady" ? .06f : 1);
            if (operation != "combatReady" && sendDelay <= 0) Send(requestBytes);
        }
        private ZPackage Packet(string op, string request)
        { var p = new ZPackage(); p.Write(op); p.Write(request); p.Write(run?.id ?? ""); p.Write(run?.revision ?? 0); return p; }
        private void Send(byte[] bytes)
        { if (router != null && ZNet.instance && Server != 0 && bytes != null) router.InvokeRoutedRPC(Server, DreamRunServer.RequestRpc, new ZPackage(bytes)); }
        private void ClearRequest() { pending = pendingOp = pendingContentTarget = null; requestBytes = null; requestedTotem = null; }
        internal void Checkpoint(bool send = true)
        {
            if (context == null || context.Switching || returning || contentPending || run == null || player.GetHealth() <= 0) return;
            using var workTiming = DreamLoadProfile.Measure("client_checkpoint");
            var validationTiming = DreamPersistenceMetrics.Capture();
            var candidate = DreamCodec.Copy(run);
            candidate.character = DreamCharacterContext.Capture(player); candidate.checkpoint = checked(run.checkpoint + 1);
            DreamPersistence.Store(player, candidate); run = candidate;
            if (DreamPreparationProfile.Enabled) log.LogInfo("[DreamCheckpoint] side=client " + validationTiming.Report());
            if (send && !entering)
            {
                var package = Packet("checkpoint", Guid.NewGuid().ToString("N"));
                package.Write(run.content?.sequence ?? 0); package.Write(run.checkpoint); package.Write(DreamCodec.Encode(run.character)); Send(package.GetArray());
            }
        }
        private void SendCheckpoint(string op)
        {
            if (pending != null) return;
            Checkpoint(false);
            Request(op, p => { p.Write(run.content?.sequence ?? 0); p.Write(run.checkpoint); p.Write(DreamCodec.Encode(run.character)); });
        }
        private void Receive(long sender, ZPackage package)
        {
            if (!this || !isActiveAndEnabled || !player || !ZNet.instance || sender != Server || package.Size() > 12 * 1024 * 1024) return;
            try
            {
                var operation = package.ReadString(); var request = package.ReadString();
                if (operation == "bossReward")
                {
                    if (request != rewardRequest) return;
                    rewardRequest = null;
                    string saved = package.ReadString();
                    if (saved.Length > 0) ReceiveBossReward(DreamCodec.Decode<DreamBossReward>(saved));
                    return;
                }
                if(operation=="passage")
                {
                    var id=package.ReadString();var revision=package.ReadInt();var floor=package.ReadInt();
                    var passage=package.ReadString();var accepted=package.ReadBool();
                    if(id==RunId && revision==Revision && floor==Floor)
                        DreamRoom.ForRun(id)?.GetComponentInChildren<DreamNavigationController>(true)?.Acknowledge(request,passage,accepted);
                    return;
                }
                if (operation == "combat")
                {
                    if (ZNet.instance.IsServer()) return; // Server already applied its authoritative change.
                    var id = package.ReadString(); var floor = package.ReadInt(); var revision = package.ReadInt();
                    var sequence = package.ReadLong(); var enabled = package.ReadBool();
                    if (Guid.TryParseExact(id,"N",out _) && floor>0 && revision>0 && sequence>0)
                        DreamCombatState.Apply(id,floor,revision,sequence,enabled);
                    return;
                }
                if (request != pending) return;
                loadProfile?.Phase("client_response_"+operation);
                using var responseTiming = DreamLoadProfile.Measure("client_response_"+operation);
                var payload = package.ReadString(); var room = package.ReadZDOID();
                var contentOperation = pendingOp; var contentTarget = pendingContentTarget;
                var wakeTotem = requestedTotem; requestedTotem = null;
                ClearRequest();
                if (operation == "combatActive") return;
                if (operation == "contentDenied")
                {
                    contentPending = false; Teleport.Release();
                    if (contentOperation == "loot" || contentOperation == "sell") Message(Localization.SorceryLocalizationKeys.Dreams.FindDenied);
                    return;
                }
                if (operation == "nextDenied" || operation == "wait" && contentOperation == "next")
                {
                    if (contentOperation != "next") return;
                    loadProfile?.Finish(false); loadProfile = null;
                    RestoreDescent(); Teleport.Release(); nextSave = Time.realtimeSinceStartup + 5; return;
                }
                if (operation == "wait") { nextRetry = Time.realtimeSinceStartup + 5; return; }
                if (operation == "error") { nextRetry = Time.realtimeSinceStartup + 5; Message(ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.Dreams.EntryFailed); if (context != null) SuspendAndReturn(); return; }
                if(operation=="full")
                {nextRetry=Time.realtimeSinceStartup+5;Message(Localization.SorceryLocalizationKeys.Dreams.RegionsFull);if(context!=null)SuspendAndReturn();return;}
                if (operation == "potion")
                { player.GetInventory().AddItem(Jotunn.Managers.PrefabManager.Instance.GetPrefab(SorceryPrefabIds.Items.DreamPotion), 1); return; }
                if (operation == "region") { log.LogInfo(package.ReadString()); return; }
                if (operation == "none")
                {
                    initialized = true;
                    if (run != null) { brokenArchive = true; log.LogError("[DreamRun] Server journal lacks the character's saved run; local diagnostic archive retained. Ordinary play remains available."); }
                    return;
                }
                if (operation == "done") return;
                var received = DreamCodec.Decode<DreamRun>(payload); DreamPersistence.ValidateRun(received);
                if (received.player != player.GetPlayerID() || received.world != ZNet.instance.GetWorldUID()) return;
                if (operation == "content")
                {
                    if (!contentPending || received.id != run.id || received.revision != run.revision || received.floor != run.floor
                        || !received.content.operations.Contains(request)) throw new InvalidOperationException("Mismatched dream operation receipt.");
                    var pickup = DreamPickupFeedback.ConfirmedFind(run, received, request, contentOperation, contentTarget);
                    var sold = contentOperation == "sell" && !run.content.operations.Contains(request)
                        ? DreamFloorContent.AllFinds(run.content).FirstOrDefault(f => f.id == contentTarget && !f.taken) : null;
                    var offer = contentOperation == "buy" ? run.content.encounter?.offers.Find(o => o.id == contentTarget) : null;
                    var duplicate = pickup != null && DreamContentTransactions.Gear(pickup)
                        ? DreamContentTransactions.Duplicate(player.GetInventory(), pickup.prefab)
                        : offer != null ? DreamContentTransactions.Duplicate(player.GetInventory(), offer.prefab) : null;
                    bool improved = DreamContentTransactions.CanImproveDuplicate(duplicate, run.id);
                    bool repaired = contentOperation == "repair" || improved && duplicate.m_quality >= duplicate.m_shared.m_maxQuality;
                    bool upgraded = improved && !repaired;
                    var beforePurchase = run;
                    // Server checkpoint is durable already. If local installation fails,
                    // return without uploading the old inventory; resume uses the journal.
                    context.InstallEconomyInventory(received.character);
                    DreamPersistence.Store(player, received); run = received;
                    contentPending = false; Teleport.Release(); nextSave = Time.realtimeSinceStartup + 5;
                    if (contentOperation == "buy")
                    {
                        try { DreamMerchantDisplay.ConfirmPurchase(beforePurchase, received, request, contentTarget); }
                        catch (Exception e) { log.LogWarning("[DreamMerchant] Purchase presentation failed: " + e); }
                    }
                    if (sold != null) Message(Localization.SorceryLocalization.Format(Localization.SorceryLocalizationKeys.Dreams.SoldFind,
                        DreamContentTransactions.Sale(sold)));
                    if (repaired) Message(Localization.SorceryLocalizationKeys.Dreams.RepairedItem);
                    else if (upgraded) Message(Localization.SorceryLocalizationKeys.Dreams.UpgradedFind);
                    else if (pickup != null)
                    {
                        // Presentation must not turn a committed pickup into a recovery transition.
                        try { DreamPickupFeedback.Show(player, pickup); }
                        catch (Exception e) { log.LogError("[DreamRun] Pickup feedback failed: " + e); }
                    }
                    return;
                }
                MergePreparedCheckpoint(received, run);
                run = received; initialized = true;
                if (run.confirmed && operation != "active") ConfirmAwakening(false);
                if (operation == "created") { DreamPersistence.Store(player, run); log.LogInfo("[DreamRun] Test floor created: " + run.id); return; }
                if (operation == "scheduled")
                { DreamPersistence.Store(player, run); log.LogInfo("[DreamRun] Next floor kind=" + run.nextFloorKind + "; use the floor vegvisir for the normal saved transition."); return; }
                if (operation == "suspended")
                { DreamPersistence.Store(player, run); if (context != null) BeginReturn(); return; }
                if (operation == "enter" || operation == "floor")
                {
                    DreamConfiguration.ValidateResources(run.content);
                    Teleport.Protect(player);
                    if (context == null)
                    {
                        if (run.character == null) { run.character = DreamCharacterContext.New(player, SelectedSlot()); run.character.position = run.destination; }
                        DreamPersistence.Store(player, run); PersistProfile();
                        context = DreamCharacterContext.Enter(player, run.character, run.id);
                    }
                    entering = true; returning = false;
                    if (operation == "enter") DreamMusicController.ResetCurrent();
                    Teleport.Room = room;
                    Teleport.Expect(run);
                    if (operation == "enter" && bed && bedEntry.Begin(player, bed)) return;
                    StartTeleport(true); return;
                }
                if (operation == "active")
                {
                    if (entering && !Teleport.Ready(true)) { SuspendAndReturn(false); return; }
                    entering = false; run.state = DreamRunState.Active; run.confirmed = true;
                    ConfirmAwakening(true);
                    context?.ConsumePermit();
                    DreamPersistence.Store(player, run);
                    // No grant exists yet: finish all fallible installation before
                    // restoring control, then acknowledge that release to the server.
                    RestoreDescent(); Teleport.Release();
                    loadProfile?.Finish(true); loadProfile = null;
                    Request("combatReady",p=>p.Write(Teleport.Room));
                    nextSave = Time.realtimeSinceStartup + 5; return;
                }
                if (operation == "settle")
                {
                    if (contentOperation == "wake" && context != null && run.state == DreamRunState.RewardPending && wakeTotem)
                    {
                        Teleport.Protect(player); bedEntry.Stop();
                        DreamPersistence.Store(player, run);
                        spinningTotem = wakeTotem; wakeSequence.Begin(Time.realtimeSinceStartup);
                    }
                    else Settle();
                    return;
                }
            }
            catch (Exception e)
            {
                log.LogError("[DreamRun] Response failed; retaining recovery checkpoint: " + e);
                if (context != null) SuspendAndReturn(!contentPending);
                else if (DreamCharacterContext.Current == null && !returning && !Teleport.InFlight)
                {
                    // Enter can fail before installing a context. The ordinary
                    // character is still intact and needs no return teleport.
                    bedEntry.Stop(); entering = false; ClearRequest();
                    RestoreDescent(); loadProfile?.Finish(false); loadProfile = null;
                    Teleport.Release();
                    if (run?.state == DreamRunState.Entering) Request("suspend");
                }
            }
        }
        private static int SelectedSlot()
        {
            var bar = UnityEngine.Object.FindFirstObjectByType<HotkeyBar>();
            return bar ? Mathf.Clamp(AccessTools.FieldRefAccess<HotkeyBar, int>("m_selected")(bar), 0, 7) : 0;
        }
        private void ConfirmAwakening(bool notify)
        {
            var data = progression.Snapshot(player);
            if (data == null || data.DreamAwakeningCompleted) return;
            bool newMark = !data.FirstAwakeningCompleted;
            bool newShift = SorceryProgression.FindAbility(data, AbilityIds.Shift) == null;
            if (!progression.Update(player, SorceryProgression.AwakenInDream))
                throw new InvalidOperationException("Confirmed dream awakening could not commit.");
            if (newMark)
            {
                var pool = Concentration.ConcentrationService.Current?.Get(player);
                pool?.Refund(pool.AvailableMaximum);
            }
            PersistProfile();
            if (newShift)
            {
                if (notify) AbilityDiscovered();
                if (Chat.instance) Chat.instance.SendText(Talker.Type.Shout,
                    Localization.SorceryLocalization.Translate(Localization.SorceryLocalizationKeys.Dreams.AwakeningThought));
            }
        }
        private void AbilityDiscovered() => player.Message(MessageHud.MessageType.Center,
            Localization.SorceryLocalization.Translate(Localization.SorceryLocalizationKeys.Messages.AbilityDiscovered));
        private void PollBossReward(string id = "", bool select = false, bool acknowledge = false,
            bool unlock = false, int skill = 0, float from = 0, int maxedSkill = 0)
        {
            nextRewardPoll = Time.realtimeSinceStartup + 5;
            rewardRequest = Guid.NewGuid().ToString("N");
            var packet = new ZPackage(); packet.Write("bossReward"); packet.Write(rewardRequest); packet.Write(""); packet.Write(0);
            packet.Write(id); packet.Write(select); packet.Write(acknowledge); packet.Write(unlock); packet.Write(skill); packet.Write(from);
            packet.Write(maxedSkill);
            Send(packet.GetArray());
        }
        private void ReceiveBossReward(DreamBossReward reward)
        {
            DreamBossRewards.Validate(reward);
            if (reward.player != player.GetPlayerID() || !progression.CanWrite(player)) return;
            if (reward.acknowledged) { nextRewardPoll = Time.realtimeSinceStartup; return; }
            var data = progression.Snapshot(player);
            var receipt = data.dreamBossReceipts?.Find(r => r.id == reward.id);
            if (!reward.selected)
            {
                bool unlock = receipt?.unlock ?? (DreamBossRewards.Eikthyr(reward) && !data.DreamEikthyrDefeated);
                var skill = receipt != null || unlock ? null : DreamSkillReward.Choose(player.GetSkills(), reward.seed);
                // Freeze the choice in the server journal before applying any reward.
                PollBossReward(reward.id, select: true, unlock: unlock,
                    skill: receipt?.skill ?? (skill == null ? 0 : (int)skill.m_info.m_skill), from: receipt?.from ?? skill?.m_level ?? 0);
                return;
            }
            bool discovered = false;
            if (receipt == null)
            {
                if (reward.skill != 0)
                {
                    // A proposed/echoed level is never authority over native Skills.
                    // Derive the exact +1 from this character, then persist that target.
                    if (!DreamSkillReward.TryTarget(player.GetSkills(), reward.skill, out float from, out float target))
                    {
                        if (DreamSkillReward.AtMaximum(player.GetSkills(), reward.skill))
                        {
                            var replacement = DreamSkillReward.Choose(player.GetSkills(), reward.seed, reward.skippedSkills);
                            PollBossReward(reward.id, maxedSkill: reward.skill,
                                skill: replacement == null ? 0 : (int)replacement.m_info.m_skill, from: replacement?.m_level ?? 0);
                        }
                        else log.LogWarning("[DreamReward] Chosen native skill unavailable; reward retained: " + reward.id);
                        return;
                    }
                    reward.from = from; reward.target = target;
                }
                discovered = reward.unlock && SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) == null;
                if (!progression.Update(player, current => DreamRewardService.PrepareBoss(current, reward))) return;
                receipt = progression.Snapshot(player).dreamBossReceipts.Find(r => r.id == reward.id);
            }
            if (!receipt.completed)
            {
                if (receipt.skill != 0 && !DreamSkillReward.Apply(player.GetSkills(), receipt.skill, receipt.target))
                { log.LogWarning("[DreamReward] Registered skill unavailable; reward retained: " + reward.id); return; }
                if (!progression.Update(player, current =>
                { current.dreamBossReceipts.Find(r => r.id == reward.id).completed = true; return true; })) return;
                if (receipt.skill == 0 && !reward.unlock)
                    log.LogInfo("[DreamReward] All eligible Skills are at maximum; no target for " + reward.id);
            }
            // Native Skills and custom progression share this ordinary character save.
            // Never acknowledge the durable server receipt before the flush succeeds.
            PersistProfile();
            if (discovered && Active && run?.id == reward.run) AbilityDiscovered();
            PollBossReward(reward.id, select: true, acknowledge: true, unlock: receipt.unlock, skill: receipt.skill, from: receipt.from);
        }
        internal static void MergePreparedCheckpoint(DreamRun received, DreamRun local)
        {
            if (local == null || local.id != received.id || local.player != received.player || local.world != received.world) return;
            received.checkpoint = Math.Max(local.checkpoint, received.checkpoint);
            // Entry can crash after the profile flush but before the first ready RPC.
            // Reuse that exact initial item copy instead of copying a new real item.
            if (!received.confirmed && received.character == null && local.character != null && local.revision == received.revision && local.floor == received.floor)
            {
                received.character = DreamCodec.Copy(local.character);
                received.character.position = received.destination;
            }
        }
        private void StartTeleport(bool toRoom)
        {
            loadProfile?.Phase(toRoom ? "teleport_area_geometry_wait" : "return_wait");
            if (toRoom)
            {
                if (!Teleport.Begin(player, DreamRunRules.EntryTarget(run), Quaternion.Euler(0,run.layout.spawnYaw,0), Teleport.Room, true, DreamSettings.TransitionTimeout)) SuspendAndReturn();
            }
            else if (!Teleport.Begin(player, run.origin, Quaternion.Euler(0, run.heading, 0), default, false, DreamSettings.TransitionTimeout)) RetryReturn();
        }
        internal void BeforeTeleportMove(Player local, float timer) => bedEntry.BeforeMove(local, timer);
        internal void SuspendAndReturn(bool capture = true)
        {
            if (run == null || returning) return;
            RestoreDescent();
            loadProfile?.Finish(false); loadProfile = null;
            Teleport.Protect(player); bedEntry.Stop(); ClearRequest();
            if (run.state == DreamRunState.DeathPending || run.state == DreamRunState.RewardPending) { BeginReturn(); return; }
            try { if (capture && !contentPending) Checkpoint(); run.state = DreamRunState.Suspended; DreamPersistence.Store(player, run); }
            catch (Exception e) { log.LogError("[DreamRun] Last valid checkpoint retained during recovery: " + e); }
            contentPending = false; Request("suspend"); BeginReturn();
        }
        private void BeginReturn()
        {
            RestoreDescent();
            ClearWake(); requestedTotem = null;
            contentPending = false;
            DreamAtmosphereController.RestoreCurrent();
            Teleport.Protect(player); bedEntry.Stop();
            context?.Restore(); context = null;
            entering = false; returning = true; returnAttempt = 0;
            if (!DreamTeleportService.Ordinary(run.origin)) run.origin = DreamTeleportService.Fallback();
            try { PersistProfile(); }
            catch (Exception e) { log.LogError("[DreamRun] Profile flush failed during recovery; last pre-entry profile remains authoritative: " + e); }
            StartTeleport(false);
        }
        private void RetryReturn()
        {
            returnAttempt++;
            var target = returnAttempt < 9 ? (Vector3)run.origin + new Vector3(Mathf.Cos(returnAttempt) * 3, 1, Mathf.Sin(returnAttempt) * 3) : DreamTeleportService.Fallback();
            if (returnAttempt >= 9 && ZNetScene.instance.IsAreaReady(target) && ZoneSystem.instance.GetGroundHeight(target, out var height)) target.y = height + 0.15f;
            if (DreamTeleportService.SafeSurface(target, out var safe)) target = safe;
            Teleport.Begin(player, target, Quaternion.Euler(0, run.heading, 0), default, false, DreamSettings.TransitionTimeout);
        }
        private void FinishReturn()
        {
            retryFinish = false;
            run.origin = player.transform.position;
            Teleport.Release();
            var finished = run.state == DreamRunState.RewardPending || run.state == DreamRunState.DeathPending;
            if (finished && !settlementAuthorized)
            {
                returning = false; ClearRequest(); Request("death"); return;
            }
            var previous = player.m_customData.TryGetValue(DreamPersistence.RunsKey, out var archive) ? archive : null;
            if (finished) DreamPersistence.Remove(player, run.world, run.id);
            else { run.state = DreamRunState.Suspended; DreamPersistence.Store(player, run); }
            try { PersistProfile(); }
            catch (Exception e)
            {
                if (previous != null) player.m_customData[DreamPersistence.RunsKey] = previous;
                retryFinish = true; nextSave = Time.realtimeSinceStartup + 5;
                log.LogError("[DreamRun] Return is safe; settlement acknowledgement waits for a successful profile flush: " + e); return;
            }
            returning = false;
            ClearRequest(); Request("returned");
            if (finished) { run = null; settlementAuthorized = false; }
        }
        private void PersistProfile()
        {
            var profile = Game.instance.GetPlayerProfile(); profile.SavePlayerData(player);
            profile.SetLogoutPoint(returning && run != null ? (Vector3)run.origin : player.transform.position);
            if (!profile.Save()) throw new InvalidOperationException("Ordinary profile flush failed; transition retained.");
        }
        private void Settle()
        {
            Teleport.Protect(player); bedEntry.Stop();
            if (!DreamRewardService.Settle(player, run, progression)) throw new InvalidOperationException("Dream settlement could not commit.");
            settlementAuthorized = true;
            DreamPersistence.Store(player, run);
            BeginReturn();
        }
        private void ClearWake() { wakeSequence.Clear(); spinningTotem = null; }
        internal bool OnDreamDeath(Player local)
        {
            if (local != player || context == null || returning) return false;
            Teleport.Protect(player);
            if (run.state != DreamRunState.DeathPending)
            {
                ClearRequest(); run.state = DreamRunState.DeathPending; run.rewardFragments = 0;
                // A local, real OnDeath is enough to commit the negative outcome.
                // Its receipt and native skills are flushed in the same profile save.
                DreamPersistence.Store(player, run); Request("death");
                try { DreamRewardService.Settle(player, run, progression); }
                catch (Exception e) { log.LogError("[DreamRun] Death receipt unavailable; server acknowledgement retained for recovery: " + e); }
                try { PersistProfile(); } catch (Exception e) { log.LogError("[DreamRun] Death settlement will retry its profile flush: " + e); }
            }
            return true;
        }
        private void Action(string operation, bool debug = false, ZDOID root = default, DreamCandle candle = null)
        {
            if (run == null || pending != null || returning || wakeSequence.Active) return;
            if ((operation == "wake" || operation == "next") && run.state != DreamRunState.Active) return;
            if (context != null && (player.IsDead() || player.GetHealth() <= 0)) { OnDreamDeath(player); return; }
            if (operation == "next") BeginLoadProfile();
            if (context != null) Teleport.Protect(player);
            try { Checkpoint(false); }
            catch(Exception error)
            { log.LogError("[DreamRun] Transition checkpoint failed; keeping the accepted floor: "+error); SuspendAndReturn(false); return; }
            if (operation == "next" && candle)
            {
                transitionCandle = candle; Teleport.CandleFade.Begin(Time.realtimeSinceStartup);
                candle.SetLit(false); PlayCandleBlow();
            }
            // Give the local host a rendered black frame before synchronous server
            // planning. This waits only for the .15 s fade, never the audio tail.
            Request(operation, p => { p.Write(debug); p.Write(root); if (operation == "next" || operation == "wake") { p.Write(run.content?.sequence ?? 0); p.Write(run.checkpoint); p.Write(DreamCodec.Encode(run.character)); } },
                Teleport.CandleFade.Active ? DreamCandleFade.Seconds : 0);
            if (pending == null && Teleport.CandleFade.Active) { RestoreDescent(); Teleport.Release(); }
        }
        internal void DebugCommand(string operation)
        {
            if (DreamRoomShowroom.Current && DreamRoomShowroom.Current.Busy) return;
            if (operation == "recover") { SuspendAndReturn(); return; }
            if (!DebugAllowed) { Message(ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.Dreams.DebugDenied); return; }
            switch (operation)
            {
                case "veilreload": DreamVeilSettings.Reload(log); break;
                case "passages": DreamRoom.ForRun(RunId)?.GetComponentInChildren<DreamNavigationController>(true)?.ToggleDiagnostics(); break;
                case "profile":
                    DreamPreparationProfile.Enabled=!DreamPreparationProfile.Enabled;
                    log.LogInfo("[DreamProfile] Capture="+DreamPreparationProfile.Enabled);break;
                case "profilebench":
#if DREAM_DIAGNOSTICS
                    if (run?.layout?.kind == DreamFloorKind.Arena) log.LogInfo("[DreamProfile] Arena preparation is measured automatically; profilebench compares dungeon geometry.");
                    else if(!Teleport.Protected)DreamProfilingBench.Run(server?.Store,run?.layout);
                    else log.LogWarning("[DreamProfile] Wait for the active transition to finish before benchmarking.");
#else
                    log.LogWarning("[DreamProfile] Native dungeon diagnostics require a build with DreamDiagnostics=true.");
#endif
                    break;
                case "potion": Request("potion"); break;
                case "create": if (initialized && context == null && !brokenArchive) Request("create"); break;
                case "enter": if (initialized && context == null && !brokenArchive) Request("enter", p => { p.Write(default(ZDOID)); p.Write(true); }); break;
                case "arena": case "dungeon":
                    if (Active && !entering && pending == null) SendCheckpoint(operation);
                    break;
                case "exit": case "wake": Action("wake", true); break;
                case "death": if (context != null) OnDreamDeath(player); break;
                case "save": Checkpoint(); PersistProfile(); break;
                case "check": if (run != null)
                    {
                        var checkpoint = DreamCodec.Copy(DreamPersistence.Find(player, run.world)); DreamPersistence.ValidateRun(checkpoint);
                        log.LogInfo("[DreamRun] Checksum and schema valid; native inventory save/load equal="
                            + (checkpoint.character != null && DreamCharacterContext.VerifyCheckpoint(player, checkpoint.character)));
                    } break;
                case "layout": case "graph":
                    if(run?.layout!=null)
                    {
                        if (run.layout.kind == DreamFloorKind.Arena)
                        {
                            log.LogInfo("[DreamArena] seed=" + run.seed + " generator=" + run.layout.arena.generator + " preset=" + run.layout.arena.preset
                                + " decorations=" + run.layout.arena.decorations.Count + " bounds=" + ((Vector3)run.layout.bounds.min) + ".." + ((Vector3)run.layout.bounds.max));
                            foreach (var m in run.layout.arena.markers) log.LogInfo("[DreamArena] marker=" + m.kind + " pos=" + ((Vector3)m.position) + " radius=" + m.radius);
                            break;
                        }
                        log.LogInfo("[DreamFloor] seed="+run.layout.seed+" generator="+run.layout.generator+" catalog="+run.layout.catalog
                            +" rooms="+run.layout.rooms.Count+" entrance=0 exit="+run.layout.exit+" depth="+DreamFloorPlanner.Depth(run.layout,run.layout.exit)
                            +" rejected="+run.layout.rejected+" attempt="+run.layout.attempt);
                        for(int i=0;i<run.layout.rooms.Count;i++)
                        {var r=run.layout.rooms[i];log.LogInfo("[DreamFloor] room="+i+" id="+r.room+" pos="+((Vector3)r.position)+" turn="+r.turn+" parent="+r.parent+" ports="+r.parentPort+"/"+r.port);}
                        foreach(var cap in run.layout.caps)
                        {
                            var placed=DreamEndCaps.Placement(run.layout.rooms[cap.room],cap.port,run.layout.catalog,cap.template);
                            log.LogInfo("[DreamFloor] cap room="+cap.room+" port="+cap.port+" id="+placed.room+" pos="+((Vector3)placed.position)+" turn="+placed.turn);
                        }
                    }
                    break;
                case "seedcheck":
                    if(run?.layout!=null)log.LogInfo("[DreamFloor] "+DreamFloorPlanner.SeedCheck(run.layout));
                    break;
                case "list": Request("region"); break;
                case "status": log.LogInfo("[DreamRun] RunId=" + run?.id + " world=" + run?.world + " floor=" + run?.floor + " state=" + run?.state
                    + " kind=" + run?.layout?.kind + " next=" + run?.nextFloorKind + " slot=" + run?.slot + " region=" + (run == null ? "none" : ((Vector3)run.destination).ToString()) + " revision=" + run?.revision + " checkpoint=" + run?.checkpoint); break;
            }
        }
        private void Message(string token) { if (player) player.Message(MessageHud.MessageType.Center, token); }
        private void OnDestroy() { ResetWorld(); candleAudio?.Dispose(); if (Current == this) Current = null; }
        [HarmonyPatch(typeof(Player), nameof(Player.Save))]
        private static class Save
        {
            private static void Prefix(Player __instance)
            {
                if (!Current || Current.player != __instance) return;
                try { Current.Checkpoint(); }
                catch (Exception e)
                {
                    Current.checkpointFailed = true;
                    if (Time.realtimeSinceStartup >= Current.nextSaveError)
                    { Current.nextSaveError = Time.realtimeSinceStartup + 10; Current.log.LogError("[DreamRun] Dream checkpoint failed; ordinary save projection is still safe: " + e); }
                }
            }
        }
        [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
        private static class Death
        { private static bool Prefix(Player __instance) => !Current || !Current.OnDreamDeath(__instance); }
    }
}

