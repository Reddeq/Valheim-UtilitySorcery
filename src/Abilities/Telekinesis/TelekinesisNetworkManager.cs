using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisNetworkManager : MonoBehaviour
    {
        internal static TelekinesisNetworkManager Current { get; private set; }
        internal static bool ChangingOwner;
        internal CreatureForceService CreatureForce { get; private set; }
        internal TelekinesisConfig Config { get; private set; }
        internal ManualLogSource Log { get; private set; }
        internal readonly Dictionary<string, TelekinesisLease> Leases = new Dictionary<string, TelekinesisLease>();
        private readonly Dictionary<string, Dictionary<int, bool>> receipts = new Dictionary<string, Dictionary<int, bool>>();
        private readonly HashSet<string> localRequests = new HashSet<string>();
        private readonly HashSet<string> ended = new HashSet<string>();
        private readonly HashSet<string> released = new HashSet<string>();
        private readonly Dictionary<ZDOID, uint> corrections = new Dictionary<ZDOID, uint>();
        private readonly Dictionary<ZDOID, long> resultOrder = new Dictionary<ZDOID, long>();
        private readonly Dictionary<string,InventoryQuickThrowOperation> inventoryOperations = new Dictionary<string,InventoryQuickThrowOperation>();
        private readonly Dictionary<string,QuickThrowWorldSplit> worldSplits=new Dictionary<string,QuickThrowWorldSplit>();
        internal bool InventoryPending
        {
            get
            {
                foreach(var operation in inventoryOperations.Values)
                    if(operation.State.Phase==InventoryThrowPhase.Inventory || operation.State.Phase==InventoryThrowPhase.WorldPrepared)return true;
                return false;
            }
        }
        internal void RequestInventory(InventoryQuickThrowOperation operation,int prefab,float skill)
        {
            inventoryOperations.Add(operation.Id,operation);
            try { Send(ServerPeer,TelekinesisMessage.InventoryRequest,operation.Id,p=>{p.Write(++requestOrder);p.Write(prefab);p.Write(skill);},false); }
            catch { inventoryOperations.Remove(operation.Id);throw; }
        }
        internal void ForgetInventory(InventoryQuickThrowOperation operation)
        {
            if(!inventoryOperations.Remove(operation.Id))return;
            if(Ready)Send(ServerPeer,TelekinesisMessage.InventoryCancel,operation.Id,null,false);
        }
        private ZRoutedRpc router;
        private TelekinesisServer server;
        private string epoch;
        private long requestOrder;
        private float nextTick, nextHeartbeat, nextHello;
        internal bool Ready => router != null && epoch != null && ZNet.instance && ZNetScene.instance && isActiveAndEnabled;
        internal long ServerPeer => ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;

        internal void Initialize(TelekinesisConfig config, ManualLogSource log) { Config = config; Log = log; CreatureForce = new CreatureForceService(this); Current = this;
            LivingRagdollAttackHooks.Install(log);
            log.LogInfo("[LivingRagdoll] experiment p10.2-4 lifecycle budget and network loaded; enabled=" + config.ExperimentalLivingRagdoll.Value); }
        private void Update()
        {
            if (Config == null || Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 0.2f;
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null) { ResetWorld(); return; }
            try
            {
                TelekinesisPowerState.Publish(Player.m_localPlayer);
                TelekinesisThrowImpulse.Publish(Player.m_localPlayer);
                CreatureForce.Publish(Player.m_localPlayer);
                try { QuickThrowService.Current?.Publish(Player.m_localPlayer); }
                catch(Exception error) { QuickThrowService.Current?.Disable(error,Log); }
                if (router != ZRoutedRpc.instance)
                {
                    ResetWorld(); router = ZRoutedRpc.instance;
                    TelekinesisPermissions.Initialize();
                    LivingRagdollRegistry.Scan(Log);
                    if (ZNet.instance.IsServer()) { epoch = Guid.NewGuid().ToString("N"); server = new TelekinesisServer(this); }
                    router.Register<ZPackage>(SorceryRpcIds.Telekinesis.Request, ReceiveRequest);
                    router.Register<ZPackage>(SorceryRpcIds.Telekinesis.Reply, ReceiveReply);
                    nextHello = 0;
                }
                server?.Tick();
                CreatureForce.Tick();
                if (Time.realtimeSinceStartup >= nextHello)
                {
                    nextHello = Time.realtimeSinceStartup + 3;
                    Send(ServerPeer, TelekinesisMessage.Hello, "", null, false);
                }
                if (Time.realtimeSinceStartup >= nextHeartbeat)
                {
                    nextHeartbeat = Time.realtimeSinceStartup + 1;
                    foreach (var objectId in new List<ZDOID>(corrections.Keys))
                    {
                        var obj = ZNetScene.instance.FindInstance(objectId);
                        if (obj && obj.GetComponent<ItemDrop>()) CorrectLoadedItem(obj.GetComponent<ItemDrop>());
                        else if (ZDOMan.instance.GetZDO(objectId) == null) corrections.Remove(objectId);
                        if (corrections.ContainsKey(objectId)) ZDOMan.instance.RequestZDO(objectId);
                    }
                    foreach (var id in new List<string>(localRequests))
                    {
                        if (ended.Contains(id)) continue;
                        var status = Get(id);
                        if (!LocalPlayerValid(status)) { Release(id); continue; }
                        if (status != null) Send(ServerPeer, TelekinesisMessage.Heartbeat, id,
                            p => { p.Write(status.HeldSeconds); p.Write(status.ConcentrationSpent);
                                p.Write(SuspensionService.Current ? SuspensionService.Current.Level(Player.m_localPlayer) : 0); }, false);
                    }
                }
                foreach (var lease in new List<TelekinesisLease>(Leases.Values))
                    if (TelekinesisNetworkState.Expired(Time.realtimeSinceStartup, lease.Updated, Config.NetworkTimeout.Value * 2))
                    { lease.Diagnostics?.Finish("LeaseExpired");Leases.Remove(lease.Id); receipts.Remove(lease.Id); localRequests.Remove(lease.Id); }
            }
            catch (Exception error) { Log.LogError("Telekinesis network tick: " + error); }
        }
        private bool LocalPlayerValid(TelekinesisLease lease)
        {
            var player = Player.m_localPlayer;
            var controller = player ? player.GetComponent<AbilityController>() : null;
            return PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player) && !player.IsDead()
                && !player.IsTeleporting() && !player.InCutscene() && controller && controller.isActiveAndEnabled
                && (lease?.Phase == TelekinesisPhase.Suspended ? SuspensionService.Current && SuspensionService.Current.Enabled(player)
                    : controller.SelectedAbilityId == AbilityIds.Telekinesis)
                && SorceryAwakeningService.Current?.IsAwakened(player) == true;
        }
        internal TelekinesisLease Get(string id) => id != null && Leases.TryGetValue(id, out var lease) ? lease : null;
        internal static TelekinesisLease Locked(ZDOID id)
        {
            if (!Current || !Current.Ready) return null;
            foreach (var lease in Current.Leases.Values)
                if (lease.Object == id && lease.Phase != TelekinesisPhase.Released
                    && Time.realtimeSinceStartup - lease.Updated <= Current.Config.NetworkTimeout.Value * 2) return lease;
            return null;
        }
        internal static bool PendingItem(ZDOID id) => Current && Current.corrections.ContainsKey(id);
        internal string Acquire(Player player, TelekinesisTargetAdapter target, float skill,bool quick=false,Vector3 aim=default,
            ZDOID opponent=default,Vector3 viewOrigin=default,Vector3 viewDirection=default,string inventoryOperation=null)
        {
            TelekinesisPowerState.Publish(player);
            var id = inventoryOperation ?? Guid.NewGuid().ToString("N");
            localRequests.Add(id);
            Leases[id] = new TelekinesisLease { Id = id, Object = target.View.GetZDO().m_uid,
                Peer = ZNet.GetUID(), Character = player.GetZDOID(), PlayerId = player.GetPlayerID(), Updated = Time.realtimeSinceStartup };
            Send(ServerPeer, inventoryOperation!=null?TelekinesisMessage.InventoryAcquire:quick?TelekinesisMessage.QuickAcquire:TelekinesisMessage.Acquire, id, p =>
            { p.Write(++requestOrder); p.Write(target.View.GetZDO().m_uid); p.Write(skill);
                if(quick){p.Write(aim);p.Write(opponent);p.Write(viewOrigin);p.Write(viewDirection);}
                if(inventoryOperation!=null)p.Write((long)target.View.GetZDO().DataRevision); }, false);
            return id;
        }
        internal void Launch(string id)
        {
            var player=Player.m_localPlayer;
            var lease=Get(id);
            var wants=lease!=null&&TelekinesisThrowImpulse.Wants(player,lease.Quick);
            TelekinesisThrowImpulse.Publish(player);
            Send(ServerPeer,TelekinesisMessage.Launch,id,p=>p.Write(wants),false);
        }
        internal void Suspend(string id) => Send(ServerPeer, TelekinesisMessage.Suspend, id, null, false);
        internal void Resume(string id, float skill)
        {
            var lease = Get(id);
            if (lease == null) return;
            TelekinesisPowerState.Publish(Player.m_localPlayer);
            lease.ResumeOrder = ++requestOrder; lease.ResumeRejected = false;
            var order = lease.ResumeOrder;
            Send(ServerPeer, TelekinesisMessage.Resume, id, p => { p.Write(order); p.Write(skill); }, false);
        }
        internal void Launched(string id,bool impulseApplied) => Send(ServerPeer, TelekinesisMessage.Launched, id, p=>p.Write(impulseApplied), false);
        internal void QuickPrepare(string id)=>Send(ServerPeer,TelekinesisMessage.QuickPrepare,id,null,false);
        internal void Release(string id)
        {
            if (!Ready || id == null || !ended.Add(id)) return;
            Send(ServerPeer, TelekinesisMessage.Release, id, null, false);
        }
        internal void Impact(string id, Collider collider, Vector3 point, Vector3 normal, Vector3 relative)
        {
            var lease = Get(id);
            if (lease == null || lease.Phase != TelekinesisPhase.Launched && lease.Phase != TelekinesisPhase.Launching || ended.Contains(id)) return;
            var root = Projectile.FindHitObject(collider);
            var character = root ? root.GetComponent<Character>() : null;
            var view = character && character.m_nViewOverride ? character.m_nViewOverride : root ? root.GetComponent<ZNetView>() : null;
            if (!view || !view.IsValid()) return;
            var sequence = ++lease.ImpactSequence;
            Send(ServerPeer, TelekinesisMessage.Impact, id, p =>
            { p.Write(sequence); p.Write(view.GetZDO().m_uid); p.Write(point); p.Write(normal); p.Write(relative); }, false);
        }
        internal bool NearImpact(string id)
        {
            var lease=Get(id);
            if(!QuickThrowNearMiss.Enabled(lease)||ended.Contains(id)||lease.Phase!=TelekinesisPhase.Launched&&lease.Phase!=TelekinesisPhase.Launching)return false;
            var sequence=++lease.ImpactSequence;
            // The request supplies neither a trajectory, a contact point nor a force.
            Send(ServerPeer,TelekinesisMessage.NearImpact,id,p=>{p.Write(sequence);p.Write(lease.QuickTarget);},false);
            return true;
        }
        internal void Send(long peer, TelekinesisMessage op, string id, Action<ZPackage> write, bool reply)
        {
            if (router == null || peer == 0 && !reply) return;
            var p = new ZPackage(); p.Write((int)op); p.Write(epoch ?? ""); p.Write(id); write?.Invoke(p);
            router.InvokeRoutedRPC(peer, reply ? SorceryRpcIds.Telekinesis.Reply : SorceryRpcIds.Telekinesis.Request, p);
        }
        private void ReceiveRequest(long sender, ZPackage p)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || server == null || !ZNet.instance.IsServer() || p.Size() > 66000) return;
            try
            {
                var op = (TelekinesisMessage)p.ReadInt(); var token = p.ReadString(); var id = p.ReadString();
                if (id.Length > 32 || token.Length > 32 || op != TelekinesisMessage.Hello && token != epoch) return;
                server.Receive(sender, op, id, p);
            }
            catch (Exception error) { Log.LogWarning("Telekinesis rejected malformed request from " + sender + ": " + error.Message); }
        }
        private void ReceiveReply(long sender, ZPackage p)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNetScene.instance || sender != ServerPeer || p.Size() > 66000) return;
            try
            {
                var op = (TelekinesisMessage)p.ReadInt(); var token = p.ReadString(); var id = p.ReadString();
                if (op == TelekinesisMessage.Welcome) { epoch = token; return; }
                if (token != epoch || id.Length > 32) return;
                switch (op)
                {
                    case TelekinesisMessage.CreatureForceApply: CreatureForce.Apply(id, p); break;
                    case TelekinesisMessage.CreatureForceResult: CreatureForce.Result(id, p.ReadInt()); break;
                    case TelekinesisMessage.CreatureForceVfx: CreatureForce.Visual(id, p); break;
                    case TelekinesisMessage.LivingRagdollFrame: CreatureForce.RagdollNetwork.ReceiveFrame(id, p); break;
                    case TelekinesisMessage.LivingRagdollEnd:
                        CreatureForce.RagdollNetwork.ReceiveEnd(id, p.GetPos() < p.Size() && p.ReadBool()); break;
                    case TelekinesisMessage.LivingRagdollRecover:
                        CreatureForce.RagdollNetwork.ReceiveFrame(id, p, true); break;
                    case TelekinesisMessage.InventoryPermit:
                        var recall=p.ReadBool();
                        if(inventoryOperations.TryGetValue(id,out var permitted))permitted.Permit(recall);
                        break;
                    case TelekinesisMessage.InventoryResolved:
                        var inventoryObject=p.ReadZDOID();var inventoryRevision=p.ReadLong();var survived=p.ReadBool();var recallAuthorized=p.ReadBool();var inventoryLaunched=p.ReadBool();
                        if(inventoryRevision>=0&&inventoryRevision<=uint.MaxValue&&inventoryOperations.TryGetValue(id,out var resolved))
                            resolved.Resolve(inventoryObject,(uint)inventoryRevision,survived,recallAuthorized,inventoryLaunched);
                        break;
                    case TelekinesisMessage.Lease:
                        var lease = TelekinesisLease.Read(p);
                        if (lease.Phase != TelekinesisPhase.Released && released.Contains(lease.Id)) return;
                        var old = Get(lease.Id);
                        if (old != null && old.Revision > lease.Revision) return;
                        lease.ImpactSequence = old?.ImpactSequence ?? 0;
                        lease.Diagnostics=old?.Diagnostics;lease.Motion=old?.Motion;
                        lease.ResumeOrder = old?.ResumeOrder ?? 0; lease.ResumeRejected = old?.ResumeRejected ?? false;
                        lease.Diagnostics?.Confirm(lease);
                        if (lease.Peer == ZNet.GetUID() && old != null)
                        { lease.HeldSeconds = Mathf.Max(lease.HeldSeconds, old.HeldSeconds); lease.ConcentrationSpent = Mathf.Max(lease.ConcentrationSpent, old.ConcentrationSpent); }
                        Leases[lease.Id] = lease;
                        if (lease.Phase == TelekinesisPhase.Released)
                        { lease.Diagnostics?.Finish("LeaseEndedWithoutConfirmedHit");released.Add(lease.Id); localRequests.Remove(lease.Id); receipts.Remove(lease.Id);worldSplits.Remove(lease.Id); }
                        // Existing authoritative data only; the cosmetic bus isolates subscriber failures.
                        Effects.AbilityEffectEvents.Emit(Effects.AbilityEffectKind.TelekinesisStateChanged, null, AbilityIds.Telekinesis);
                        break;
                    case TelekinesisMessage.ResumeResult:
                        var resumeOrder = p.ReadLong(); var resumeAccepted = p.ReadBool();
                        Get(id)?.ReceiveResumeResult(resumeOrder, resumeAccepted);
                        break;
                    case TelekinesisMessage.Prepare: Prepare(id); break;
                    case TelekinesisMessage.LaunchCharge: ChargeLaunch(id,p); break;
                    case TelekinesisMessage.SplitPrepare: SplitWorld(id,p.ReadInt()); break;
                    case TelekinesisMessage.NearResult:
                        var nearSuccess=p.ReadBool();var nearReason=p.ReadString();var nearPoint=p.ReadVector3();
                        var nearLease=Get(id);if(nearSuccess)nearLease?.Diagnostics?.Mark(nearPoint);
                        if(nearSuccess&&nearReason=="ConfirmedNearHit"&&nearLease?.Quick==true&&nearLease.Peer==ZNet.GetUID())
                            TelekinesisImpactStop.Apply(TelekinesisNetworkObject.Instance(nearLease.Object));
                        nearLease?.Diagnostics?.Finish(nearReason);
                        break;
                    case TelekinesisMessage.ApplyDamage: ApplyDamage(id, p); break;
                    case TelekinesisMessage.Result:
                        var serial = p.ReadLong(); var objectId = p.ReadZDOID(); var revision = (uint)p.ReadLong();
                        if (resultOrder.TryGetValue(objectId, out var previous) && serial <= previous) return;
                        resultOrder[objectId] = serial;
                        corrections[objectId] = revision;
                        ZDOMan.instance.RequestZDO(objectId);
                        break;
                    case TelekinesisMessage.Reject:
                        p.ReadString(); // Consume the legacy message field; rejections no longer carry localized text.
                        if(inventoryOperations.TryGetValue(id,out var inventoryRejected))inventoryRejected.Rejected=true;
                        if (Get(id) is TelekinesisLease rejected){rejected.Diagnostics?.Finish("ServerRequestRejected");rejected.Phase = TelekinesisPhase.Released;}
                        localRequests.Remove(id);
                        break;
                }
            }
            catch (Exception error) { Log.LogError("Telekinesis server response failed: " + error); }
        }
        private void Prepare(string id)
        {
            var lease = Get(id); if (lease == null) return;
            var target = TelekinesisNetworkObject.Instance(lease.Object);
            var okay = target != null && target.CanControl(null)
                && TelekinesisPermissions.Allowed(lease.PlayerId, target.Body.position, target.Body.position, lease.Radius);
            if(okay&&lease.Quick&&lease.Phase==TelekinesisPhase.Requesting)
            {
                var character=ZDOMan.instance.GetZDO(lease.Character);
                okay=character!=null&&target.AllowsQuickThrow&&QuickThrowTargeting.Spatial(target,character.GetPosition(),
                    character.GetPosition()+Vector3.up*1.6f,lease.QuickRadius,lease.PlayerId,lease.Combat);
            }
            var bytes = okay ? TelekinesisNetworkObject.SaveLoadedItem(target.View.GetZDO()) : Array.Empty<byte>();
            uint revision = 0;
            if (okay)
            {
                // Stop this owner's writes BEFORE acknowledging. The server waits for this
                // exact native data revision; a late old-owner packet cannot revert the transfer.
                revision = target.View.GetZDO().DataRevision;
                TelekinesisNetworkObject.SetOwner(target.View.GetZDO(), ServerPeer);
            }
            Send(ServerPeer, TelekinesisMessage.Prepared, id, p => { p.Write(okay); p.Write(bytes); p.Write((long)revision); }, false);
        }
        private void ChargeLaunch(string id,ZPackage packet)
        {
            var count=packet.ReadInt();var quality=packet.ReadInt();var durability=packet.ReadSingle();
            var lease=Get(id);var target=lease!=null?TelekinesisNetworkObject.Instance(lease.Object):null;
            if(lease==null || lease.Phase!=TelekinesisPhase.Launched || lease.Peer!=ZNet.GetUID()
                ||target==null || !target.View.IsOwner())return;
            var drop=target.Body.GetComponent<ItemDrop>();if(!drop)return;
            var zdo=target.View.GetZDO();var data=drop.m_itemData;
            var charged=zdo.GetString(SorceryZdoKeys.Telekinesis.CommittedLease,"")==id;
            if(!charged && data.m_stack==count && data.m_quality==quality && data.m_durability==durability)
            {
                // The server authorized this exact snapshot. Persist the receipt with
                // the native item, before acknowledging; duplicate RPCs cannot charge twice.
                var destroy=TelekinesisLaunchCost.Apply(data);
                zdo.Set(SorceryZdoKeys.Telekinesis.CommittedLease,id);
                zdo.Set(SorceryZdoKeys.Telekinesis.Spent, destroy);
                TelekinesisLaunchCost.Save(data,zdo);charged=true;
            }
            if(!charged)return;
            ZDOMan.instance.ForceSendZDO(zdo.m_uid);
            Send(ServerPeer,TelekinesisMessage.LaunchCharged,id,p=>p.Write((long)zdo.DataRevision),false);
        }
        private void SplitWorld(string id,int count)
        {
            var lease=Get(id);
            if(lease==null || lease.Phase!=TelekinesisPhase.Requesting || !lease.Quick)return;
            if(!worldSplits.TryGetValue(id,out var split))
            {
                // Register BEFORE native factory callbacks to close reentrant creation.
                split=new QuickThrowWorldSplit();worldSplits.Add(id,split);
                try {split.Execute(lease,count);}
                catch(Exception error){Log.LogError("Quick Throw world split stopped; preserving committed world items: "+error);}
            }
            Send(ServerPeer,TelekinesisMessage.SplitPrepared,id,p=>
            {p.Write(split.Committed);p.Write(split.Child);p.Write((long)split.SourceRevision);p.Write((long)split.ChildRevision);},false);
        }
        private void ApplyDamage(string id, ZPackage p)
        {
            var sequence = p.ReadInt(); var targetId = p.ReadZDOID(); var point = p.ReadVector3(); var normal = p.ReadVector3(); var damage = TelekinesisThrowDamage.Read(p);
            var lease = Get(id);
            if (lease == null || lease.Phase == TelekinesisPhase.Released) return;
            if (!receipts.TryGetValue(id, out var known)) receipts[id] = known = new Dictionary<int, bool>();
            if (!known.TryGetValue(sequence, out var applied))
            {
                known[sequence] = false; // Mark BEFORE calling native Damage, including reentrant RPC callbacks.
                var target = ZNetScene.instance.FindInstance(targetId);
                var source = ZNetScene.instance.FindInstance(lease.Character);
                var player = source ? source.GetComponent<Player>() : null;
                Collider closest = null; var distance = float.PositiveInfinity;
                var targetCharacter = target ? target.GetComponent<Character>() : null;
                if (target)
                    foreach (var collider in target.GetComponentsInChildren<Collider>())
                    {
                        if (!collider.enabled || !TelekinesisGeometry.SupportsClosest(collider)
                            || collider.isTrigger && (!targetCharacter || collider.GetComponentInParent<Character>() != targetCharacter)) continue;
                        var d = (collider.ClosestPoint(point) - point).sqrMagnitude;
                        if (d < distance) { closest = collider; distance = d; }
                    }
                applied = distance <= 9 && closest && player
                    && TelekinesisDamagePolicy.TryDamage(closest, player, point, -normal, damage, Config, out _);
                known[sequence] = applied;
                QuickThrowDiagnostics.Server(lease,"DamageReceipt target="+targetId+" object="+(target?target.name:"unavailable")
                    +" applied="+applied+" geometry="+(closest?closest.GetType().Name:"unsupported-or-missing")+" distanceSquared="+distance
                    +" attackerAvailable="+(bool)player);
            }
            Send(ServerPeer, TelekinesisMessage.Receipt, id, reply => { reply.Write(sequence); reply.Write(applied); }, false);
        }
        internal void CorrectLoadedItem(ItemDrop item)
        {
            var view = item.GetComponent<ZNetView>();
            if (view && view.IsValid() && corrections.TryGetValue(view.GetZDO().m_uid, out var revision)
                && view.GetZDO().DataRevision >= revision)
            {
                // Never write replica ZDOs: native synchronization remains the source of truth.
                ItemDrop.LoadFromZDO(item.m_itemData, view.GetZDO());
                corrections.Remove(view.GetZDO().m_uid);
            }
        }
        private void ResetWorld()
        {
            foreach(var operation in new List<InventoryQuickThrowOperation>(inventoryOperations.Values))operation.Cancel();
            inventoryOperations.Clear();
            worldSplits.Clear();
            TelekinesisImpactHandler.StopAll();
            CreatureForce?.Clear();
            server = null; router = null; epoch = null;
            Leases.Clear(); receipts.Clear(); localRequests.Clear(); ended.Clear(); released.Clear(); corrections.Clear(); resultOrder.Clear();
            LivingRagdollRegistry.Clear();
            TelekinesisPermissions.Clear();
            TelekinesisNetworkObject.Clear();
        }
        internal void Shutdown()
        {
            if (Ready)
                foreach (var id in new List<string>(localRequests)) Release(id);
            server?.Shutdown(); ResetWorld();
            if (Current == this)
            {
                LivingRagdollAttackHooks.Uninstall(Log);
                Current = null;
            }
            enabled = false;
        }
        private void OnDestroy() => Shutdown();
    }
}
