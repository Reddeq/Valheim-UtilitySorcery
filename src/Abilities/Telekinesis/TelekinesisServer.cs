using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Owns reservations and damage authorization, never assumes a server Rigidbody exists.
    internal sealed class TelekinesisServer
    {
        private sealed class Impact
        {
            internal int Sequence;
            internal long Recipient;
            internal float Started;
            internal HitData.DamageTypes BaseDamage;
            internal ZDOID Target;
            internal Vector3 Point, Normal;
        }
        private readonly TelekinesisNetworkManager network;
        private TelekinesisConfig Config => network.Config;
        private readonly Dictionary<string, TelekinesisLease> sessions = new Dictionary<string, TelekinesisLease>();
        private readonly Dictionary<string, Dictionary<int, Impact>> pending = new Dictionary<string, Dictionary<int, Impact>>();
        private readonly Dictionary<string, Dictionary<ZDOID, float>> hits = new Dictionary<string, Dictionary<ZDOID, float>>();
        private readonly Dictionary<string, HashSet<ZDOID>> separated = new Dictionary<string, HashSet<ZDOID>>();
        private readonly Dictionary<long, float> rates = new Dictionary<long, float>();
        private readonly TelekinesisRequestOrder requests = new TelekinesisRequestOrder();
        private readonly TelekinesisReservationBook reservations = new TelekinesisReservationBook();
        private readonly InventoryThrowPermits inventoryPermits = new InventoryThrowPermits();
        private sealed class InventoryAcquireRequest
        {
            internal string Id;
            internal long Peer;
            internal ZDOID Object;
            internal uint Revision;
            internal byte[] Bytes;
            internal int Position;
            internal InventoryThrowPermits.Permit Permit;
        }
        private readonly Dictionary<long,InventoryAcquireRequest> inventoryAcquires=new Dictionary<long,InventoryAcquireRequest>();
        private long resultOrder;
        internal TelekinesisServer(TelekinesisNetworkManager network) { this.network = network; }
        private static float Now => Time.realtimeSinceStartup;

        private bool Identity(long peer, out ZDO character, out long player)
        {
            var remote = ZNet.instance.GetPeer(peer);
            var id = peer == ZNet.GetUID() ? ZNet.instance.LocalPlayerCharacterID : remote?.m_characterID ?? default;
            character = ZDOMan.instance.GetZDO(id); player = character?.GetLong(ZDOVars.s_playerID, 0) ?? 0;
            return character != null && character.IsValid() && character.GetOwner() == peer && player != 0
                && (remote == null || remote.m_playerID == 0 || remote.m_playerID == player);
        }
        private bool PlayerAllowed(TelekinesisLease lease, out ZDO character)
        {
            character = null;
            return Config.Enabled.Value && Identity(lease.Peer, out character, out var player) && player == lease.PlayerId
                && character.m_uid == lease.Character && character.GetFloat(ZDOVars.s_health, 0) > 0
                && SorceryAwakeningService.IsPublishedAwakened(character);
        }
        internal void Receive(long peer, TelekinesisMessage op, string id, ZPackage p)
        {
            if (op == TelekinesisMessage.Hello)
            {
                if (peer != ZNet.GetUID() && ZNet.instance.GetPeer(peer) == null) return;
                network.Send(peer, TelekinesisMessage.Welcome, "", null, true);
                foreach (var lease in sessions.Values) network.Send(peer, TelekinesisMessage.Lease, lease.Id, lease.Write, true);
                return;
            }
            if (op == TelekinesisMessage.CreatureForceRequest)
            {
                if (Identity(peer, out var caster, out var playerId) && caster.GetFloat(ZDOVars.s_health, 0) > 0
                    && SorceryAwakeningService.IsPublishedAwakened(caster)) network.CreatureForce.Request(peer, caster, playerId, id, p);
                else network.Send(peer, TelekinesisMessage.CreatureForceResult, id, q => q.Write(0), true);
                return;
            }
            if (op == TelekinesisMessage.CreatureForceReceipt)
            {
                var applied = p.ReadBool();
                var ragdoll = p.GetPos() < p.Size() && p.ReadBool();
                network.CreatureForce.Receipt(peer, id, applied, ragdoll); return;
            }
            if (op == TelekinesisMessage.LivingRagdollFrame) { network.CreatureForce.RagdollNetwork.ServerFrame(peer, id, p); return; }
            if (op == TelekinesisMessage.LivingRagdollRecover) { network.CreatureForce.RagdollNetwork.ServerFrame(peer, id, p, true); return; }
            if (op == TelekinesisMessage.LivingRagdollEnd) { network.CreatureForce.RagdollNetwork.ServerEnd(peer, id, p.GetPos() < p.Size() && p.ReadBool()); return; }
            if(op==TelekinesisMessage.InventoryRequest){InventoryRequest(peer,id,p);return;}
            if(op==TelekinesisMessage.InventoryCancel)
            {
                inventoryPermits.Cancel(peer,id);
                if(inventoryAcquires.TryGetValue(peer,out var queued)&&queued.Id==id)inventoryAcquires.Remove(peer);
                return;
            }
            if(op==TelekinesisMessage.InventoryAcquire){QueueInventoryAcquire(peer,id,p);return;}
            if (op == TelekinesisMessage.QuickAcquire) { Reject(peer,id); return; }
            if (op == TelekinesisMessage.Acquire)
            { Acquire(peer, id, p,false); return; }
            if (!sessions.TryGetValue(id, out var session)) return;
            if(op==TelekinesisMessage.SplitPrepared)
            {
                var okay=p.ReadBool();var child=p.ReadZDOID();var sourceRevision=p.ReadLong();var childRevision=p.ReadLong();
                if(!session.SplitPending || session.SplitAcknowledged || peer!=session.PreviousOwner)return;
                if(!okay || child==session.Object || child==ZDOID.None || sourceRevision<0 || sourceRevision>uint.MaxValue
                    ||childRevision<0 || childRevision>uint.MaxValue){Finish(session);return;}
                session.SplitAcknowledged=true;session.SplitChild=child;session.SplitSourceRevision=(uint)sourceRevision;
                session.SplitChildRevision=(uint)childRevision;ZDOMan.instance.RequestZDO(child);CompleteSplit(session);return;
            }
            if (op == TelekinesisMessage.Prepared)
            {
                var phase = session.State.Phase;
                if (phase != TelekinesisPhase.Requesting && phase != TelekinesisPhase.Settling || session.Prepared
                    || peer != (phase == TelekinesisPhase.Settling ? session.Peer : session.PreviousOwner)) return;
                var okay = p.ReadBool(); var bytes = p.ReadByteArray(); var revision = p.ReadLong();
                if (!okay || bytes.Length > 65536) { Finish(session); return; }
                if (revision < 0 || revision > uint.MaxValue) { Finish(session); return; }
                session.Prepared = true; session.PreparedRevision = (uint)revision; session.ItemBytes = bytes;
                CompletePrepare(session); return;
            }
            if (op == TelekinesisMessage.Receipt) { Receipt(session, peer, p); return; }
            if(op==TelekinesisMessage.LaunchCharged)
            {
                var revision=p.ReadLong();
                if(peer!=session.Peer || !session.LaunchChargeSent || revision<0 || revision>uint.MaxValue)return;
                session.LaunchChargeAck=true;session.LaunchChargeRevision=(uint)revision;
                CompleteLaunch(session);return;
            }
            if (peer != session.Peer || !PlayerAllowed(session, out _))
            { if (peer == session.Peer) { session.Releasing = true; if (!HasPending(session)) Finish(session); } return; }
            switch (op)
            {
                case TelekinesisMessage.QuickPrepare:
                    if(session.Quick&&session.Combat.Lift&&Valid(session)&&session.State.Transition(TelekinesisPhase.Preparing))
                    {
                        session.QuickPrepareStarted=Now;session.QuickPrepareOrigin=ZDOMan.instance.GetZDO(session.Object).GetPosition();
                        session.Updated=Now;Broadcast(session);
                    }
                    break;
                case TelekinesisMessage.Heartbeat:
                    var held = p.ReadSingle(); var spent = p.ReadSingle();
                    var skill = p.ReadSingle();
                    if (!TelekinesisNetworkState.ValidScalar(held, session.HeldSeconds, Now - session.Started + 2)
                        || !TelekinesisNetworkState.ValidScalar(spent, session.ConcentrationSpent, float.MaxValue)
                        || !TelekinesisNetworkState.ValidScalar(skill, 0, 100)) return;
                    if (session.State.Phase == TelekinesisPhase.Suspended) session.Skill = skill;
                    session.HeldSeconds = held; session.ConcentrationSpent = spent;
                    session.Updated = Now; Broadcast(session); break;
                case TelekinesisMessage.Suspend:
                    Suspend(session);
                    break;
                case TelekinesisMessage.Resume:
                    Resume(session, p);
                    break;
                case TelekinesisMessage.Launch:
                    var wantsImpulse=p.GetPos()<p.Size()&&p.ReadBool();
                    if(session.Quick)
                    {
                        if(!session.QuickLaunchPending&&session.State.Phase==(session.Combat.Lift?TelekinesisPhase.Preparing:TelekinesisPhase.Held))
                        {session.ImpulseRequested=wantsImpulse;session.QuickLaunchPending=true;TryQuickLaunch(session);}
                        break;
                    }
                    if (Valid(session) && session.State.Transition(TelekinesisPhase.Launching))
                    {
                        session.ImpulseRequested=wantsImpulse;
                        TelekinesisThrowImpulse.Authorize(session,ZDOMan.instance.GetZDO(session.Character));
                        var launching=ZDOMan.instance.GetZDO(session.Object);
                        session.LaunchMotionRevision=launching.DataRevision;session.LaunchMotionOrigin=launching.GetPosition();
                        session.LaunchRequestedAt = Now; session.Updated = Now; Broadcast(session);
                    }
                    break;
                case TelekinesisMessage.Launched:
                    var appliedImpulse=p.GetPos()<p.Size()&&p.ReadBool();
                    if (Valid(session) && session.State.Transition(TelekinesisPhase.Launched))
                    {
                        TelekinesisThrowImpulse.Confirm(session,appliedImpulse);
                        var zdo = ZDOMan.instance.GetZDO(session.Object);
                        session.Launched = Now; if(!session.Quick)session.Origin = zdo.GetPosition();
                        session.Mass = TelekinesisNetworkObject.Mass(zdo, Config);
                        session.LaunchConfirmed=!session.Item;
                        session.LaunchEvidenceDeadline=Now+Config.NetworkTimeout.Value;
                        if(session.Quick)
                        {session.QuickMotionAt=0;session.QuickObservedTurn=0;session.QuickMotionRevision=zdo.DataRevision;
                            session.QuickMotionPosition=zdo.GetPosition();session.QuickMotionSampleAt=Now;}
                        if(session.Quick)reservations.ReleasePlayer(session.Peer,session.Id);
                        if(QuickThrowNearMiss.Enabled(session))RecordNearPath(session);
                        Broadcast(session);
                        if(session.Item)TryChargeLaunch(session);
                    }
                    break;
                case TelekinesisMessage.Release:
                    session.Releasing = true;
                    if (!HasPending(session) && !AwaitingLaunch(session)) Finish(session);
                    break;
                case TelekinesisMessage.Impact: Authorize(session, p); break;
                case TelekinesisMessage.NearImpact:
                    var nearSequence=p.ReadInt();var nearTarget=p.ReadZDOID();
                    if(!QuickThrowNearMiss.Enabled(session)||session.NearAttempted||session.Releasing
                        ||session.State.Phase!=TelekinesisPhase.Launched||nearTarget!=session.QuickTarget
                        ||nearSequence<=0||hits[session.Id].Count!=0||HasPending(session))break;
                    session.NearAttempted=true;session.NearPending=true;session.NearSequence=nearSequence;session.NearRequestedAt=Now;
                    TryNearImpact(session);
                    break;
            }
        }
        private bool QuickAllowed(TelekinesisLease lease) => QuickThrowService.Current?.Operational==true
            &&PlayerAllowed(lease,out var character)&&character.GetBool(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false);
        private void InventoryRequest(long peer,string id,ZPackage p)
        {
            var order=p.ReadLong();var prefabId=p.ReadInt();var skill=p.ReadSingle();
            if(!Guid.TryParseExact(id,"N",out _) || !requests.Accept(peer,order))return;
            var quick=QuickThrowService.Current;
            if(quick?.Operational!=true || !quick.Config.InventoryFallbackEnabled.Value || !Config.Enabled.Value ||inventoryAcquires.ContainsKey(peer)
                || !Identity(peer,out var character,out _) || character.GetFloat(ZDOVars.s_health,0)<=0
                || !SorceryAwakeningService.IsPublishedAwakened(character)
                || !character.GetBool(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false)) {Reject(peer,id);return;}
            var power=character.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowPower,-1);
            if(!TelekinesisNetworkState.ValidScalar(skill,0,100)
                ||!TelekinesisPowerState.Valid(power,character.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowLearnedLevel,-1)))
            {Reject(peer,id);return;}
            var cost=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.QuickThrow,power,skill).Cost;
            if(!TelekinesisNetworkState.ValidScalar(character.GetFloat(SorceryZdoKeys.Concentration.Current,0),cost,float.MaxValue))
            {Reject(peer,id);return;}
            foreach(var session in sessions.Values)
                if(session.Peer==peer && session.State.Phase!=TelekinesisPhase.Launched && session.State.Phase!=TelekinesisPhase.Settling
                    && session.State.Phase!=TelekinesisPhase.Suspended){Reject(peer,id);return;}
            var prefab=ZNetScene.instance.GetPrefab(prefabId);
            var item=prefab?prefab.GetComponent<ItemDrop>():null;
            if(!item || item.m_itemData.m_shared.m_questItem
                || !InventoryQuickThrowExtraction.SupportedPrefab(prefab)) {Reject(peer,id);return;}
            var recall=RecallService.Current?.Config.InventoryQuickThrowRecallEnabled.Value==true
                && RecallService.Current.Config.Enabled.Value && character.GetInt(SorceryZdoKeys.Recall.Indicator)==2;
            if(rates.TryGetValue(peer,out var previous) && Now-previous<0.25f){Reject(peer,id);return;}
            rates[peer]=Now;
            if(!inventoryPermits.Issue(peer,id,prefabId,recall,Now,Config.NetworkTimeout.Value)){Reject(peer,id);return;}
            network.Send(peer,TelekinesisMessage.InventoryPermit,id,reply=>reply.Write(recall),true);
        }
        private void QueueInventoryAcquire(long peer,string id,ZPackage p)
        {
            var position=p.GetPos();
            var order=p.ReadLong();var obj=p.ReadZDOID();p.ReadSingle();p.ReadVector3();p.ReadZDOID();p.ReadVector3();p.ReadVector3();
            var revision=p.ReadLong();
            if(!Guid.TryParseExact(id,"N",out _) || !requests.Accept(peer,order))return;
            var permit=inventoryPermits.Consume(peer,id,Now);
            if(permit==null||revision<0||revision>uint.MaxValue||inventoryAcquires.ContainsKey(peer)){Reject(peer,id);return;}
            inventoryAcquires.Add(peer,new InventoryAcquireRequest{Id=id,Peer=peer,Object=obj,Revision=(uint)revision,
                Position=position,Bytes=p.GetArray(),Permit=permit});
            ZDOMan.instance.RequestZDO(obj);
            CompleteInventoryAcquires();
        }
        private void CompleteInventoryAcquires()
        {
            foreach(var request in new List<InventoryAcquireRequest>(inventoryAcquires.Values))
            {
                if(request.Permit.Until<=Now || !Identity(request.Peer,out _,out _))
                {inventoryAcquires.Remove(request.Peer);Reject(request.Peer,request.Id);continue;}
                var zdo=ZDOMan.instance.GetZDO(request.Object);
                if(zdo==null || zdo.DataRevision<request.Revision)continue;
                inventoryAcquires.Remove(request.Peer);
                var packet=new ZPackage(request.Bytes);packet.SetPos(request.Position);
                Acquire(request.Peer,request.Id,packet,true,true,request.Permit);
            }
        }
        private void Suspend(TelekinesisLease lease)
        {
            var service = SuspensionService.Current;
            if (!service || !service.Config.Enabled.Value || lease.Quick
                || lease.State.Phase != TelekinesisPhase.Held || !Valid(lease)
                || !PlayerAllowed(lease, out var character)
                || !character.GetBool(SorceryZdoKeys.Telekinesis.SuspensionAvailable, false)) return;
            var prefab = TelekinesisNetworkObject.Prefab(ZDOMan.instance.GetZDO(lease.Object));
            if (!TelekinesisNetworkObject.Supported(prefab)) return;
            var count = SuspensionService.PublishedLimit(character);
            var own = new List<TelekinesisLease>();
            foreach (var other in sessions.Values)
                if (other.Peer == lease.Peer && other.State.Phase == TelekinesisPhase.Suspended) own.Add(other);
            own.Sort((a, b) => a.SuspendedAt.CompareTo(b.SuspendedAt));
            while (own.Count > 0 && own.Count >= count) { Finish(own[0]); own.RemoveAt(0); }
            if (count == 0 || !lease.State.Transition(TelekinesisPhase.Suspended)) return;
            lease.SuspendedAt = Now; lease.Updated = Now;
            reservations.ReleasePlayer(lease.Peer, lease.Id); // Keep the exclusive object reservation.
            Broadcast(lease);
        }
        private void Resume(TelekinesisLease lease, ZPackage packet)
        {
            var order = packet.ReadLong(); var skill = packet.ReadSingle();
            if (!requests.Accept(lease.Peer, order)) return;
            var accepted = false;
            if (!lease.Quick && !lease.Releasing && lease.State.Phase == TelekinesisPhase.Suspended
                && TelekinesisNetworkState.ValidScalar(skill, 0, 100) && Valid(lease)
                && PlayerAllowed(lease, out var character) && TelekinesisPowerState.TryRead(character, out var power))
            {
                var source = ZDOMan.instance.GetZDO(lease.Object);
                if (source != null && Vector3.Distance(character.GetPosition(), source.GetPosition()) <= Config.Range(power) + lease.Radius + 1
                    && reservations.ResumePlayer(lease.Peer, lease.Object.ToString(), lease.Id))
                {
                    accepted = lease.State.Transition(TelekinesisPhase.Held);
                    if (accepted)
                    {
                        lease.Skill = skill; lease.Power = power; lease.OutsideSince = -1; lease.Updated = Now;
                        Broadcast(lease);
                    }
                    else reservations.ReleasePlayer(lease.Peer, lease.Id);
                }
            }
            // A denied reclaim leaves the original suspension and its object lock intact.
            network.Send(lease.Peer, TelekinesisMessage.ResumeResult, lease.Id,
                reply => { reply.Write(order); reply.Write(accepted); }, true);
        }

        private void TryQuickLaunch(TelekinesisLease lease)
        {
            if(!lease.QuickLaunchPending)return;
            if(!Valid(lease)||!QuickAllowed(lease)){Finish(lease);return;}
            var zdo=ZDOMan.instance.GetZDO(lease.Object);var character=ZDOMan.instance.GetZDO(lease.Character);
            if(lease.QuickTarget!=ZDOID.None)
            {
                if(!QuickThrowCombatTargeting.ServerTarget(lease,character,false)
                    ||Vector3.Distance(character.GetPosition(),QuickThrowCombatTargeting.NetworkCenter(ZDOMan.instance.GetZDO(lease.QuickTarget)))>lease.Combat.Range)
                {lease.QuickTarget=ZDOID.None;} // Losing assistance never selects a replacement enemy.
            }
            if(lease.Combat.Lift)
            {
                // The empty Launch request cannot supply an endpoint. Wait for
                // the owner's native ZDO to show the already authorized lift.
                var minimum=Mathf.Min(0.2f,lease.Combat.LiftHeight*0.5f)-0.02f;
                if(zdo.GetPosition().y-lease.QuickPrepareOrigin.y<minimum
                    ||Now-lease.QuickPrepareStarted<lease.Combat.LiftTime-0.02f)return;
            }
            if(!lease.State.Transition(TelekinesisPhase.Launching))return;
            TelekinesisThrowImpulse.Authorize(lease,character);
            lease.LaunchMotionRevision=zdo.DataRevision;lease.LaunchMotionOrigin=zdo.GetPosition();
            lease.QuickLaunchPending=false;lease.LaunchRequestedAt=Now;lease.Origin=zdo.GetPosition();lease.Updated=Now;
            Broadcast(lease);
        }
        private void Acquire(long peer, string id, ZPackage p,bool quick,bool inventory=false,InventoryThrowPermits.Permit permit=null)
        {
            var order = p.ReadLong(); var objectId = p.ReadZDOID(); var skill = p.ReadSingle();
            var aim=quick?p.ReadVector3():Vector3.zero;
            var opponent=quick?p.ReadZDOID():ZDOID.None;
            var viewOrigin=quick?p.ReadVector3():Vector3.zero;var viewDirection=quick?p.ReadVector3():Vector3.zero;
            if (!Guid.TryParseExact(id, "N", out _) || !inventory && !requests.Accept(peer, order)) return;
            if (sessions.ContainsKey(id)) { Reject(peer, id); return; }
            if(inventory && permit==null){Reject(peer,id);return;}
            if (!inventory && rates.TryGetValue(peer, out var previous) && Now - previous < 0.25f) return;
            rates[peer] = Now;
            if (!Identity(peer, out var character, out var player) || !Config.Enabled.Value
                || !TelekinesisNetworkState.ValidScalar(skill, 0, 100)
                || !TelekinesisPowerState.TryRead(character, out var power)) { Reject(peer, id); return; }
            var zdo = ZDOMan.instance.GetZDO(objectId);
            if(inventory && (zdo==null || zdo.GetOwner()!=peer || zdo.GetPrefab()!=permit.Prefab
                ||zdo.GetString(SorceryZdoKeys.Telekinesis.InventoryOperation,"")!=id)) {Reject(peer,id);return;}
            if (RecallLease.Returning(zdo))
            { Reject(peer, id); return; }
            var prefab = TelekinesisNetworkObject.Prefab(zdo);
            if (!(quick?QuickThrowTargeting.SupportedPrefab(prefab):TelekinesisNetworkObject.Supported(prefab))) { Reject(peer, id); return; }
            var quickConfig=QuickThrowService.Current?.Config;
            if(quick&&(QuickThrowService.Current?.Operational!=true||!character.GetBool(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false)
                ||!TelekinesisThrowMath.Finite(aim)||Vector3.Distance(aim,character.GetPosition())>2048)) {Reject(peer,id);return;}
            var radius = TelekinesisNetworkObject.Radius(prefab);
            if (Vector3.Distance(character.GetPosition(), zdo.GetPosition()) > (quick?quickConfig.SearchRadius.Value:Config.Range(power)) + radius + (quick?0:1))
            { Reject(peer, id); return; }
            if (!TelekinesisPermissions.Allowed(player, zdo.GetPosition(), zdo.GetPosition(), radius))
            { Reject(peer, id); return; }
            var lease = new TelekinesisLease { Id = id, Object = objectId, Character = character.m_uid, Peer = peer,
                PlayerId = player, PreviousOwner = zdo.GetOwner(), Skill = skill, Power = power, Radius = radius, Updated = Now, Started = Now,
                LastPositionAt = Now, LastPosition = zdo.GetPosition(), Item = prefab.GetComponent<ItemDrop>() };
            if(inventory)
            {
                var data=TelekinesisNetworkObject.Item(zdo);
                if(data==null || data.m_stack!=1 || data.m_equipped || data.m_shared.m_questItem){Reject(peer,id);return;}
                lease.InventoryQuickThrow=true;lease.InventoryRecall=permit.Recall && InventoryQuickThrowRules.Equipment(data);
            }
            if(quick)
            {
                var selectedPower = character.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowPower, -1);
                if (!TelekinesisPowerState.Valid(selectedPower, character.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowLearnedLevel, -1))) { Reject(peer, id); return; }
                var values = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, selectedPower, skill);
                lease.Quick=true;lease.QuickLevel=selectedPower;lease.QuickRadius=quickConfig.SearchRadius.Value;lease.QuickPower=values.ThrowSpeed;
                // The selected speed is also the limit: the old 80 m/s cap must not erase progression.
                lease.QuickSpeed=values.ThrowSpeed;lease.QuickCost=values.Cost;lease.QuickAim=aim;
                lease.Combat=QuickThrowCombatSettings.Capture(quickConfig);if(inventory)lease.Combat.Lift=false;lease.QuickTarget=opponent;
                lease.QuickViewOrigin=viewOrigin;lease.QuickViewDirection=viewDirection;
                if(!TelekinesisThrowMath.Finite(viewOrigin)||!TelekinesisThrowMath.Finite(viewDirection)
                    ||viewDirection.sqrMagnitude<0.9f||viewDirection.sqrMagnitude>1.1f){Reject(peer,id);return;}
                if(!QuickThrowCombatTargeting.ServerTarget(lease,character,true))
                {
                    lease.QuickTarget=ZDOID.None;
                    if(quickConfig.DebugLogging.Value)network.Log.LogDebug("Quick Throw target was not authorized; retaining ordinary crosshair aim: "+id);
                }
                QuickThrowDiagnostics.Server(lease,"Authorization proposed="+opponent+" accepted="+lease.QuickTarget+" reason="+lease.QuickTargetReason);
                var instance=TelekinesisNetworkObject.Instance(objectId);
                if(instance==null&&QuickThrowTargeting.NetworkDistance(prefab,zdo,character.GetPosition())>lease.QuickRadius)
                {Reject(peer,id);return;}
                if(instance!=null&&(!instance.AllowsQuickThrow||!instance.CanRequest(null)
                    ||!QuickThrowTargeting.Spatial(instance,character.GetPosition(),character.GetPosition()+Vector3.up*1.6f,lease.QuickRadius,player,lease.Combat)))
                {Reject(peer,id);return;}
            }
            if (!PlayerAllowed(lease, out _)) { Reject(peer, id); return; }
            if (!reservations.Reserve(peer, objectId.ToString(), id)) { Reject(peer, id); return; }
            sessions.Add(id, lease); pending.Add(id, new Dictionary<int, Impact>()); hits.Add(id, new Dictionary<ZDOID, float>());
            separated.Add(id,new HashSet<ZDOID>());
            Broadcast(lease); // Reservation reaches the old owner before its Prepare request.
            if(quick && !inventory && lease.Item)
            {
                var stack=TelekinesisNetworkObject.Item(zdo);
                if(stack!=null && stack.m_stack>1)
                {
                    if(lease.PreviousOwner==0 || !InventoryQuickThrowExtraction.SupportedPrefab(prefab)){Finish(lease);return;}
                    lease.SplitPending=true;lease.SplitCount=stack.m_stack;
                    network.Send(lease.PreviousOwner,TelekinesisMessage.SplitPrepare,id,packet=>packet.Write(lease.SplitCount),true);
                    return;
                }
            }
            if (lease.PreviousOwner == 0 || lease.PreviousOwner == ZNet.GetUID() && TelekinesisNetworkObject.Instance(objectId) == null)
            {
                TelekinesisNetworkObject.SetOwner(zdo, ZNet.GetUID());
                lease.Prepared = true; lease.PreparedRevision = zdo.DataRevision;
                lease.ItemBytes = zdo.GetByteArray(ZDOVars.s_itemData, Array.Empty<byte>());
                CompletePrepare(lease);
            }
            else network.Send(lease.PreviousOwner, TelekinesisMessage.Prepare, id, null, true);
        }
        private void CompleteSplit(TelekinesisLease lease)
        {
            if(!lease.SplitPending || !lease.SplitAcknowledged)return;
            var source=ZDOMan.instance.GetZDO(lease.Object);var child=ZDOMan.instance.GetZDO(lease.SplitChild);
            if(source==null || child==null || source.DataRevision<lease.SplitSourceRevision || child.DataRevision<lease.SplitChildRevision)return;
            var remaining=TelekinesisNetworkObject.Item(source);var unit=TelekinesisNetworkObject.Item(child);
            if(!source.IsValid() || !child.IsValid() || source.GetOwner()!=lease.PreviousOwner
                ||child.GetOwner()!=lease.PreviousOwner ||source.GetPrefab()!=child.GetPrefab()
                ||child.GetString(SorceryZdoKeys.Telekinesis.InventoryOperation,"")!=lease.Id
                ||remaining==null || remaining.m_stack!=lease.SplitCount-1 ||unit==null ||unit.m_stack!=1
                ||!reservations.Retarget(lease.Object.ToString(),lease.SplitChild.ToString(),lease.Id))
            {Finish(lease);return;}
            lease.Object=lease.SplitChild;lease.SplitPending=false;lease.Updated=Now;
            QuickThrowDiagnostics.Server(lease,"WorldSplitConfirmed remainder="+(lease.SplitCount-1)+" child="+lease.Object);
            lease.LastPosition=child.GetPosition();lease.LastPositionAt=Now;
            Broadcast(lease);
            network.Send(lease.PreviousOwner,TelekinesisMessage.Prepare,lease.Id,null,true);
        }
        private void CompletePrepare(TelekinesisLease lease)
        {
            if (!lease.Prepared || lease.DamageSent) return;
            var zdo = ZDOMan.instance.GetZDO(lease.Object);
            if (zdo == null || !TelekinesisNetworkState.TransferReady(zdo.GetOwner(), ZNet.GetUID(), zdo.DataRevision, lease.PreparedRevision)) return;
            if (lease.State.Phase == TelekinesisPhase.Requesting) { Grant(lease, lease.ItemBytes); return; }
            if (lease.State.Phase != TelekinesisPhase.Settling) return;
            // A disconnect before damage was dispatched cancels it. Once dispatched, the
            // receipt must still settle the reserved item even if the caster disconnects.
            if (!PlayerAllowed(lease, out _)) { Finish(lease); return; }
            var data = TelekinesisNetworkObject.Item(zdo);
            if (data == null || data.m_stack != lease.ItemStack || data.m_quality != lease.ItemQuality || data.m_durability != lease.ItemDurability)
            { Finish(lease); return; }
            lease.DamageSent = true;
            foreach (var impact in new List<Impact>(pending[lease.Id].Values)) SendDamage(lease, impact);
        }
        private void Grant(TelekinesisLease lease, byte[] bytes)
        {
            var zdo = ZDOMan.instance.GetZDO(lease.Object);
            if (zdo == null || !zdo.IsOwner() || !PlayerAllowed(lease, out _) ||lease.Quick&&!QuickAllowed(lease)) { Finish(lease); return; }
            // The old owner serializes its actual ItemData before yielding. Never overwrite a
            // live item with a stale server-side clone during transfer.
            if (lease.Item && bytes.Length == 0) { Finish(lease); return; }
            var data = lease.Item ? TelekinesisNetworkObject.Item(zdo) : null;
            if (lease.Item && (data == null || data.m_stack <= 0 || !TelekinesisBalance.Finite(data.m_durability)
                ||data.m_durability<0 ||zdo.GetBool(SorceryZdoKeys.Telekinesis.Spent,false))) { Finish(lease); return; }
            lease.ItemBytes = bytes;
            if (data != null) { lease.ItemStack = data.m_stack; lease.ItemQuality = data.m_quality; lease.ItemDurability = data.m_durability; }
            lease.Mass = TelekinesisNetworkObject.Mass(zdo, Config);
            lease.ThrowDamage=TelekinesisThrowDamage.Calculate(data,lease.Mass,lease.Quick,lease.QuickLevel,Config);
            if (!TelekinesisBalance.Finite(lease.Mass) || lease.Mass <= 0) { Finish(lease); return; }
            if(lease.Quick)lease.Combat.MassScale=TelekinesisBalance.MassResponse(lease.Mass,Config.MassReference.Value,Config.ThrowMassInfluence.Value);
            TelekinesisNetworkObject.SetOwner(zdo, lease.Peer);
            lease.MinimumRevision = zdo.DataRevision;
            lease.State.Transition(TelekinesisPhase.Held); lease.Updated = Now;
            lease.Prepared = false;
            Broadcast(lease);
        }
        private void Authorize(TelekinesisLease lease, ZPackage p)
        {
            if(AwaitingLaunch(lease))
            {
                if(lease.QueuedImpact==null && p.Size()<=256)
                {lease.QueuedImpact=p.GetArray();lease.QueuedImpactPosition=p.GetPos();}
                return;
            }
            var sequence = p.ReadInt(); var targetId = p.ReadZDOID(); var point = p.ReadVector3(); var normal = p.ReadVector3(); var relative = p.ReadVector3();
            if(lease.NearAuthorized&&(targetId!=lease.QuickTarget||HasPending(lease)))return;
            if (lease.Releasing || !lease.State.AcceptImpact(sequence) || !Valid(lease)) return;
            var source = ZDOMan.instance.GetZDO(lease.Object); var target = ZDOMan.instance.GetZDO(targetId);
            var prefab = TelekinesisNetworkObject.Prefab(target);
            if (!prefab || targetId == lease.Object || !TelekinesisThrowMath.Finite(point) || !TelekinesisThrowMath.Finite(normal)
                || !TelekinesisThrowMath.Finite(relative) || normal.sqrMagnitude < 0.5f || normal.sqrMagnitude > 1.5f) return;
            var age = Now - lease.Launched;
            var speedLimit = lease.SpeedLimit(Config) * 4 + Physics.gravity.magnitude * age;
            if (relative.magnitude > speedLimit || (point - source.GetPosition()).magnitude > lease.Radius + 6
                || (point - target.GetPosition()).magnitude > TelekinesisNetworkObject.Radius(prefab) + 4
                || (point - lease.Origin).magnitude > lease.Radius + (lease.SpeedLimit(Config) + Physics.gravity.magnitude * age) * age + 6) return;
            if (!TelekinesisPermissions.Allowed(lease.PlayerId, point, target.GetPosition(), 0, true)
                || !TelekinesisDamagePolicy.PermittedPrefab(prefab, Config)) return;
            if (prefab.GetComponent<Player>())
            {
                var attacker = ZDOMan.instance.GetZDO(lease.Character);
                if (targetId == lease.Character || !target.GetBool(ZDOVars.s_pvp, false) || !attacker.GetBool(ZDOVars.s_pvp, false)) return;
            }
            if(hits[lease.Id].TryGetValue(targetId,out var previousHit)
                &&(prefab.GetComponent<Character>() || Now-previousHit<Config.RepeatImpactInterval.Value
                    ||!separated[lease.Id].Contains(targetId)))return;
            var contactSpeed=Mathf.Abs(Vector3.Dot(relative,normal.normalized));
            var damage=TelekinesisThrowDamage.Contact(lease.ThrowDamage,contactSpeed,Config.MinimumImpactSpeed.Value);
            if(!TelekinesisThrowDamage.Valid(damage)
                ||damage.GetTotalDamage()<=0 || target.GetOwner()==0)return;
            hits[lease.Id][targetId] = Now;
            separated[lease.Id].Remove(targetId);
            var impact = new Impact { Sequence = sequence, Recipient = target.GetOwner(), Target = targetId,
                Point = point, Normal = normal, BaseDamage = damage,
                Started = Now };
            pending[lease.Id][sequence] = impact;
            // A real contact already in flight wins over a queued near request.
            // Its receipt, rather than a second near authorization, settles the item.
            if(lease.NearPending&&!lease.NearAuthorized){lease.NearPending=false;lease.Releasing=true;}
            QuickThrowDiagnostics.Server(lease,(lease.NearAuthorized?"NearContactAuthorized":"PhysicalContactAuthorized")+" target="+targetId+" prefab="+prefab.name+" sequence="+sequence);
            if (lease.Item)
            {
                lease.State.Transition(TelekinesisPhase.Settling);
                // Stop pickup/merging before authorizing damage; the server now owns the one
                // item state that will be committed, including if its caster disconnects.
                lease.Prepared = false;
                Broadcast(lease);
                network.Send(lease.Peer, TelekinesisMessage.Prepare, lease.Id, null, true);
            }
            else SendDamage(lease, impact);
        }
        private void SendDamage(TelekinesisLease lease, Impact impact) => network.Send(impact.Recipient, TelekinesisMessage.ApplyDamage, lease.Id, packet =>
        { packet.Write(impact.Sequence); packet.Write(impact.Target); packet.Write(impact.Point); packet.Write(impact.Normal); TelekinesisThrowDamage.Write(packet,impact.BaseDamage); }, true);
        private void Receipt(TelekinesisLease lease, long peer, ZPackage p)
        {
            var sequence = p.ReadInt(); var success = p.ReadBool();
            if (lease.Item && !lease.DamageSent) return;
            if (!pending[lease.Id].TryGetValue(sequence, out var impact) || impact.Recipient != peer) return;
            pending[lease.Id].Remove(sequence); // Exactly once, before mutation or nested local RPC.
            if(lease.NearAuthorized&&success)
            {
                var stopped=TelekinesisNetworkObject.Instance(lease.Object);
                var sourceZdo=ZDOMan.instance.GetZDO(lease.Object);
                // Item settlement already made the server the native owner.
                // Use the native root pose rather than a delayed replica pose.
                if(stopped!=null&&sourceZdo!=null&&sourceZdo.IsOwner())
                    TelekinesisImpactStop.Apply(stopped,sourceZdo.GetPosition()+stopped.Body.worldCenterOfMass-stopped.Body.position);
            }
            // Expenditure is settled once at launch, not by a damage receipt.
            if(lease.InventoryQuickThrow)
                lease.InventoryImpactSettled=!success || lease.Destroyed
                    ||ZDOMan.instance.GetZDO(lease.Object)?.GetString(SorceryZdoKeys.Telekinesis.CommittedLease,"")==lease.Id;
            if(lease.NearAuthorized)NearResult(lease,success,success?"ConfirmedNearHit":"DamageNotApplied",impact.Point);
            else if(lease.Quick)NearResult(lease,success,success?"ConfirmedHit":"DamageNotApplied",impact.Point);
            if (lease.Item || lease.NearAuthorized || lease.Releasing && !HasPending(lease)) Finish(lease);
        }
        private bool HasPending(TelekinesisLease lease) => pending.TryGetValue(lease.Id, out var list) && list.Count > 0;
        private static bool AwaitingLaunch(TelekinesisLease lease)=>lease.Item && lease.Launched>0
            &&lease.LaunchEvidenceDeadline>0 && !lease.LaunchConfirmed;
        private void TryChargeLaunch(TelekinesisLease lease)
        {
            if(!AwaitingLaunch(lease) || lease.LaunchChargeSent || !PlayerAllowed(lease,out _))return;
            var zdo=ZDOMan.instance.GetZDO(lease.Object);
            if(zdo==null || zdo.GetOwner()!=lease.Peer || zdo.DataRevision<=lease.LaunchMotionRevision)return;
            var velocity=zdo.GetVec3(ZDOVars.s_bodyVelHash,zdo.GetVec3(ZDOVars.s_velHash,Vector3.zero));
            var displacement=Vector3.Distance(zdo.GetPosition(),lease.LaunchMotionOrigin);
            var elapsed=Now-lease.LaunchRequestedAt;
            if(!TelekinesisThrowMath.Finite(velocity) || !TelekinesisBalance.Finite(displacement)
                ||velocity.magnitude>lease.SpeedLimit(Config)*4+Physics.gravity.magnitude*elapsed
                ||displacement>lease.SpeedLimit(Config)*elapsed+0.5f*Physics.gravity.magnitude*elapsed*elapsed+2
                ||displacement<0.02f && velocity.magnitude<Config.MinimumImpactSpeed.Value)return;
            var data=TelekinesisNetworkObject.Item(zdo);
            if(data==null ||data.m_stack!=lease.ItemStack ||data.m_quality!=lease.ItemQuality ||data.m_durability!=lease.ItemDurability)return;
            TelekinesisLaunchCost.Expected(data,out lease.LaunchCount,out lease.LaunchDurability,out lease.DestroyAfterFlight);
            lease.LaunchChargeSent=true;
            QuickThrowDiagnostics.Server(lease,"LaunchMotionConfirmed requesting expenditure count="+lease.LaunchCount+" durability="+lease.LaunchDurability);
            network.Send(lease.Peer,TelekinesisMessage.LaunchCharge,lease.Id,packet=>
            {packet.Write(lease.ItemStack);packet.Write(lease.ItemQuality);packet.Write(lease.ItemDurability);},true);
        }
        private void CompleteLaunch(TelekinesisLease lease)
        {
            if(!AwaitingLaunch(lease) || !lease.LaunchChargeSent)return;
            var zdo=ZDOMan.instance.GetZDO(lease.Object);
            if(zdo==null || !zdo.IsValid() || zdo.GetString(SorceryZdoKeys.Telekinesis.CommittedLease,"")!=lease.Id
                ||lease.LaunchChargeAck && zdo.DataRevision<lease.LaunchChargeRevision)return;
            var data=TelekinesisNetworkObject.Item(zdo);
            if(data==null || data.m_stack!=lease.LaunchCount || data.m_quality!=lease.ItemQuality
                ||data.m_durability!=lease.LaunchDurability)return;
            lease.LaunchConfirmed=true;lease.ItemStack=data.m_stack;lease.ItemDurability=data.m_durability;
            QuickThrowDiagnostics.Server(lease,"LaunchExpenditureConfirmed revision="+zdo.DataRevision+" spent="+lease.DestroyAfterFlight);
            // Launch expenditure is not a damage receipt. In Settling, Recall
            // must still wait for the authoritative target-owner result.
            lease.Updated=Now;
            Broadcast(lease);ItemResult(lease,zdo.DataRevision);
            var queued=lease.QueuedImpact;lease.QueuedImpact=null;
            // Queued contact precedes Release on the reliable request stream.
            if(queued!=null && PlayerAllowed(lease,out _))
            {
                var releasing=lease.Releasing;lease.Releasing=false;
                var packet=new ZPackage(queued);packet.SetPos(lease.QueuedImpactPosition);
                Authorize(lease,packet);lease.Releasing|=releasing;
            }
            if(sessions.ContainsKey(lease.Id) && lease.Releasing && !HasPending(lease))Finish(lease);
        }
        private void ItemResult(TelekinesisLease lease, uint revision)
        {
            var serial = ++resultOrder;
            network.Send(ZRoutedRpc.Everybody, TelekinesisMessage.Result, lease.Id,
                packet => { packet.Write(serial); packet.Write(lease.Object); packet.Write((long)revision); }, true);
        }
        private bool Valid(TelekinesisLease lease)
        {
            if (!PlayerAllowed(lease, out var character)) return DenyFlight(lease,"CasterInvalid");
            if (!TelekinesisPowerState.TryRead(character, out var currentPower)) return DenyFlight(lease,"PowerInvalid");
            if (lease.State.Phase != TelekinesisPhase.Launched && lease.State.Phase != TelekinesisPhase.Launching) lease.Power = currentPower;
            var zdo = ZDOMan.instance.GetZDO(lease.Object);
            if (zdo == null || !zdo.IsValid()) return DenyFlight(lease,"SourceUnavailable");
            if (lease.State.Phase == TelekinesisPhase.Requesting) return zdo.GetOwner() == lease.PreviousOwner || zdo.IsOwner();
            if (lease.State.Phase == TelekinesisPhase.Settling) return zdo.GetOwner() == lease.Peer || zdo.IsOwner();
            if (zdo.GetOwner() != lease.Peer) return DenyFlight(lease,"SourceOwnerChanged");
            var point = zdo.GetPosition();
            if (lease.State.Phase == TelekinesisPhase.Suspended)
            {
                var suspension = SuspensionService.Current;
                if (!suspension || !suspension.Config.Enabled.Value
                    || !character.GetBool(SorceryZdoKeys.Telekinesis.SuspensionAvailable, false)) return false;
                // Server uses the existing conservative prefab radius; the local
                // owner additionally measures the actual nearest collider surface.
                var outside = Vector3.Distance(character.GetPosition(), point) > Config.Range(lease.Power) + lease.Radius + 1;
                if (SuspensionRules.RangeExpired(outside, Now, suspension.Config.OutOfRangeTimeoutSeconds.Value, ref lease.OutsideSince)) return false;
            }
            if (!TelekinesisPermissions.Allowed(lease.PlayerId, lease.LastPosition, point, lease.Radius)) return DenyFlight(lease,"SourcePathProtected");
            if (lease.State.Phase == TelekinesisPhase.Held || lease.State.Phase == TelekinesisPhase.Launching||lease.State.Phase==TelekinesisPhase.Preparing)
            {
                if(lease.Quick&&!QuickAllowed(lease))return false;
                if(!(lease.Quick&&lease.State.Phase==TelekinesisPhase.Launching)
                    &&Vector3.Distance(character.GetPosition(), point) > (lease.Quick?lease.QuickRadius+(lease.Combat.Lift?lease.Combat.LiftHeight:0):Config.Range(lease.Power)) + lease.Radius + 1) return false;
                if(lease.Quick&&lease.Combat.Lift&&lease.State.Phase==TelekinesisPhase.Preparing)
                {
                    if(!QuickThrowPrediction.PreparationOffset(point-lease.QuickPrepareOrigin,lease.Combat.LiftHeight)
                        ||!QuickThrowPrediction.PreparationTime(Now-lease.QuickPrepareStarted,lease.Combat.LiftTime))return false;
                    if(!TelekinesisPermissions.Allowed(lease.PlayerId,lease.QuickPrepareOrigin,point,lease.Radius))return false;
                }
                if(lease.Quick&&lease.State.Phase==TelekinesisPhase.Launching)
                {
                    var age=Now-lease.LaunchRequestedAt;
                    if(Vector3.Distance(point,lease.Origin)>lease.EffectiveQuickSpeed*age+0.5f*Physics.gravity.magnitude*age*age+2)return false;
                }
            }
            if(lease.Quick&&(lease.Combat.Steering||lease.Combat.NearMiss)&&lease.QuickTarget!=ZDOID.None
                &&lease.State.Phase==TelekinesisPhase.Launched&&!QuickMotion(lease,zdo,character))return false;
            var elapsed = Now - lease.LastPositionAt;
            var maxSpeed = Mathf.Max(Config.ControlSpeed(lease.Power), lease.SpeedLimit(Config)) + Physics.gravity.magnitude * Config.ProjectileLifetime.Value;
            if ((point - lease.LastPosition).magnitude > maxSpeed * elapsed + 6) return DenyFlight(lease,"SourceDisplacementExceeded");
            lease.LastPosition = point; lease.LastPositionAt = Now;
            return true;
        }
        private bool DenyFlight(TelekinesisLease lease,string reason,string details="")
        {
            if(lease.FlightRejection!=reason)
                QuickThrowDiagnostics.Server(lease,"FlightRejected reason="+reason+" phase="+lease.State.Phase+" age="+(Now-lease.Launched)+" "+details);
            lease.FlightRejection=reason;return false;
        }
        private bool QuickMotion(TelekinesisLease lease,ZDO zdo,ZDO character)
        {
            if(zdo.DataRevision==lease.QuickMotionRevision)return true;
            lease.QuickMotionRevision=zdo.DataRevision;
            var velocity=zdo.GetVec3(ZDOVars.s_bodyVelHash,zdo.GetVec3(ZDOVars.s_velHash,Vector3.zero));
            if(!TelekinesisThrowMath.Finite(velocity))return DenyFlight(lease,"NativeVelocityInvalid");
            var age=Now-lease.Launched;
            if(velocity.magnitude>lease.EffectiveQuickSpeed+Physics.gravity.magnitude*age+2)return DenyFlight(lease,"NativeSpeedExceeded","velocity="+velocity);
            var sampleTime=Now-lease.QuickMotionSampleAt;
            if(sampleTime<0.08f)return true;
            var displacement=zdo.GetPosition()-lease.QuickMotionPosition;
            if(displacement.magnitude>(lease.EffectiveQuickSpeed+Physics.gravity.magnitude*age)*sampleTime+1.5f)return DenyFlight(lease,"MotionDisplacementExceeded","delta="+displacement+" sampleTime="+sampleTime);
            lease.QuickMotionPosition=zdo.GetPosition();lease.QuickMotionSampleAt=Now;
            // Direction comes from successive native positions as well as the
            // separate velocity cap. A fake zero velocity cannot hide curvature.
            var observed=displacement/sampleTime;
            velocity=Vector3.ClampMagnitude(observed,lease.EffectiveQuickSpeed+Physics.gravity.magnitude*age);
            // Only fresh native velocity samples, never client acceleration RPCs.
            if(lease.QuickMotionAt>0)
            {
                var dt=Now-lease.QuickMotionAt;
                if(lease.QuickMotionVelocity.sqrMagnitude>=4&&velocity.sqrMagnitude<4)return DenyFlight(lease,"MotionStopped","previous="+lease.QuickMotionVelocity+" observed="+velocity+" dt="+dt);
                var remaining=Mathf.Max(0,lease.Combat.SteeringTime-(lease.QuickMotionAt-lease.Launched));
                var steered=lease.QuickTarget!=ZDOID.None&&lease.Combat.Steering?Mathf.Min(dt,remaining):0;
                if(steered>0&&(!QuickThrowCombatTargeting.ServerTarget(lease,character,false)
                    ||Vector3.Distance(zdo.GetPosition(),ZDOMan.instance.GetZDO(lease.QuickTarget).GetPosition())>lease.Combat.LockRange+2))steered=0;
                if(steered>0)
                {
                    var target=ZDOMan.instance.GetZDO(lease.QuickTarget);
                    if(!TelekinesisPermissions.Allowed(lease.PlayerId,zdo.GetPosition(),target.GetPosition(),lease.Radius))steered=0;
                    var source=TelekinesisNetworkObject.Instance(lease.Object);var live=QuickThrowCombatTargeting.Find(lease.QuickTarget);
                    if(source!=null&&live&&!QuickThrowCombatTargeting.VisibleTarget(source.Body.worldCenterOfMass,
                        QuickThrowCombatTargeting.Find(lease.Character),live,source.Body,out _))steered=0;
                }
                var enemy=ZDOMan.instance.GetZDO(lease.QuickTarget);
                var close=enemy!=null?Vector3.Distance(zdo.GetPosition(),QuickThrowCombatTargeting.NetworkCenter(enemy)):float.PositiveInfinity;
                // Close boost only if native start/end positions corroborate that the
                // completed interval could reach the configured close range.
                var nearDistance=Mathf.Max(0,close-velocity.magnitude*sampleTime);
                var rate=lease.Combat.SteeringRate(nearDistance);
                var speedAllowance=lease.EffectiveQuickSpeed+Physics.gravity.magnitude*Mathf.Max(0,lease.QuickMotionAt-lease.Launched);
                if(!QuickThrowPrediction.Motion(lease.QuickMotionVelocity,velocity,Physics.gravity,dt,steered,rate,speedAllowance))return DenyFlight(lease,"MotionEnvelopeRejected",
                    "previous="+lease.QuickMotionVelocity+" observed="+velocity+" dt="+dt+" allowedSeconds="+steered+" rate="+rate);
                var ballistic=lease.QuickMotionVelocity+Physics.gravity*dt;
                var change=ballistic.sqrMagnitude>=4&&velocity.sqrMagnitude>=4?Vector3.Angle(ballistic,velocity):0;
                lease.QuickObservedTurn+=change;
                var budget=lease.QuickTarget!=ZDOID.None&&lease.Combat.Steering?Mathf.Min(lease.Combat.TotalAngle,
                    lease.Combat.TurnRate*lease.Combat.SteeringResponse*lease.Combat.CloseMultiplier*lease.Combat.SteeringTime):0;
                if(lease.QuickObservedTurn>budget+8)return DenyFlight(lease,"MotionTurnBudgetExceeded","turn="+lease.QuickObservedTurn+" budget="+budget);
            }
            else
            {
                if(velocity.sqrMagnitude<4||age<0.2f)return true; // Wait out native preparation/launch replication.
                var target=lease.QuickTarget!=ZDOID.None?ZDOMan.instance.GetZDO(lease.QuickTarget):null;
                var aim=target!=null?QuickThrowCombatTargeting.NetworkCenter(target):lease.QuickAim;
                if(Vector3.Dot(aim-lease.Origin,lease.QuickAim-lease.Origin)<=0)aim=lease.QuickAim;
                if(Vector3.Angle(velocity,aim-lease.Origin)>(lease.Combat.Prediction&&target!=null?60:20))return DenyFlight(lease,"InitialMotionAimMismatch","velocity="+velocity+" aimDirection="+(aim-lease.Origin));
            }
            lease.QuickMotionAt=Now;lease.QuickMotionVelocity=velocity;return true;
        }
        private void RecordNearPath(TelekinesisLease lease)
        {
            var source=ZDOMan.instance.GetZDO(lease.Object);var target=ZDOMan.instance.GetZDO(lease.QuickTarget);
            if(source==null||target==null)return;
            if(lease.NearSamples==null)lease.NearSamples=new QuickThrowPathSample[4];
            var sample=QuickThrowPathSample.Native(lease,Now);
            if(lease.NearCount>0&&(sample.Source-lease.NearSamples[lease.NearCount-1].Source).sqrMagnitude<0.000001f)return;
            if(lease.NearCount==lease.NearSamples.Length)
            {for(var i=1;i<lease.NearCount;i++)lease.NearSamples[i-1]=lease.NearSamples[i];lease.NearCount--;}
            lease.NearSamples[lease.NearCount++]=sample;
        }
        private void NearResult(TelekinesisLease lease,bool success,string reason,Vector3 point)
        {
            lease.NearPending=false;
            QuickThrowDiagnostics.Server(lease,reason);
            network.Send(lease.Peer,TelekinesisMessage.NearResult,lease.Id,p=>{p.Write(success);p.Write(reason);p.Write(point);},true);
        }
        private void TryNearImpact(TelekinesisLease lease)
        {
            if(!lease.NearPending)return;
            if(AwaitingLaunch(lease))return;
            if(!QuickThrowNearMiss.Enabled(lease)||!Valid(lease)||!PlayerAllowed(lease,out var caster)
                ||!QuickThrowCombatTargeting.ServerTarget(lease,caster,false)||hits[lease.Id].Count!=0||HasPending(lease))
            {NearResult(lease,false,"NearContactRejected",Vector3.zero);Finish(lease);return;}
            RecordNearPath(lease);
            var source=TelekinesisNetworkObject.Instance(lease.Object);var target=QuickThrowCombatTargeting.Find(lease.QuickTarget);
            var reason="GeometryUnavailable";
            if(source!=null&&target)
                for(var i=lease.NearCount-1;i>0;i--)
                {
                    var from=lease.NearSamples[i-1];var to=lease.NearSamples[i];var dt=to.Time-from.Time;
                    if(dt<=0||dt>0.25f||Now-to.Time>0.3f||to.Time<lease.NearRequestedAt-0.3f
                        ||to.TargetOwner!=QuickThrowCombatTargeting.View(target).GetZDO().GetOwner())continue;
                    var allowed=lease.EffectiveQuickSpeed+Physics.gravity.magnitude*(Now-lease.Launched);
                    if(!TelekinesisThrowMath.Finite(from.Velocity)||!TelekinesisThrowMath.Finite(to.Velocity)
                        ||from.Velocity.magnitude>allowed+2||to.Velocity.magnitude>allowed+2
                        ||Vector3.Distance(from.Source,to.Source)>allowed*dt+0.15f
                        ||Vector3.Distance(from.Target,to.Target)>60*dt)continue;
                    if(!QuickThrowNearMiss.Contact(source,target,from,to,lease.Combat,QuickThrowCombatTargeting.Find(lease.Character),
                        out var point,out var normal,out var relative,out _,out reason))continue;
                    if(!TelekinesisPermissions.Allowed(lease.PlayerId,from.Source,to.Source,lease.Radius)
                        ||!TelekinesisPermissions.Allowed(lease.PlayerId,point,to.Target,0,true))continue;
                    // Reuse sequence ledger, damage formula, native owner receipt and item
                    // settlement. This path never calls Character.Damage itself.
                    var packet=new ZPackage();packet.Write(lease.NearSequence);packet.Write(lease.QuickTarget);packet.Write(point);packet.Write(normal);packet.Write(relative);packet.SetPos(0);
                    lease.NearAuthorized=true;lease.NearPending=false;
                    Authorize(lease,packet);
                    if(!sessions.ContainsKey(lease.Id)||HasPending(lease))return;
                    lease.NearAuthorized=false;lease.NearPending=true;reason="NearContactRejected";
                }
            // Native ZDO often arrives after the routed request. Wait only for those
            // native samples, never accept client supplied replacement coordinates.
            if(Now-lease.NearRequestedAt>=0.45f){NearResult(lease,false,reason,Vector3.zero);Finish(lease);}
        }
        internal void Tick()
        {
            inventoryPermits.Prune(Now);
            CompleteInventoryAcquires();
            TrimSuspensions();
            foreach (var lease in new List<TelekinesisLease>(sessions.Values))
            {
                TryChargeLaunch(lease);
                CompleteLaunch(lease);
                if(!sessions.ContainsKey(lease.Id))continue;
                CompleteSplit(lease);
                if(!sessions.ContainsKey(lease.Id))continue;
                if(AwaitingLaunch(lease))
                {
                    if(QuickThrowNearMiss.Enabled(lease))RecordNearPath(lease);
                    if(Now<lease.LaunchEvidenceDeadline)continue;
                    // An absent native receipt is never replaced with a second charge.
                    QuickThrowDiagnostics.Server(lease,"LaunchConfirmationTimedOut preserving native item receipt="+lease.LaunchChargeSent);
                    lease.LaunchEvidenceDeadline=0;Finish(lease);continue;
                }
                CompletePrepare(lease);
                if (!sessions.ContainsKey(lease.Id)) continue;
                if(lease.QuickLaunchPending){TryQuickLaunch(lease);if(!sessions.ContainsKey(lease.Id))continue;}
                if(QuickThrowNearMiss.Enabled(lease)&&lease.State.Phase==TelekinesisPhase.Launched)
                {
                    RecordNearPath(lease);
                    if(lease.NearPending){TryNearImpact(lease);if(!sessions.ContainsKey(lease.Id))continue;}
                }
                var source=ZDOMan.instance.GetZDO(lease.Object);
                if(source!=null)
                    foreach(var targetId in hits[lease.Id].Keys)
                    {
                        var target=ZDOMan.instance.GetZDO(targetId);var prefab=TelekinesisNetworkObject.Prefab(target);
                        if(prefab && !prefab.GetComponent<Character>() && Vector3.Distance(source.GetPosition(),target.GetPosition())
                            >lease.Radius+TelekinesisNetworkObject.Radius(prefab)+0.25f)separated[lease.Id].Add(targetId);
                    }
                // Allow an already authorized receipt to settle after caster disconnect. A
                // missing receipt never guesses success and never consumes an intact item.
                if (HasPending(lease))
                {
                    foreach (var hit in new List<Impact>(pending[lease.Id].Values))
                        if (Now - hit.Started > Config.NetworkTimeout.Value) pending[lease.Id].Remove(hit.Sequence);
                    if (lease.State.Phase == TelekinesisPhase.Settling && !HasPending(lease)) { Finish(lease); continue; }
                }
                if (HasPending(lease) && !PlayerAllowed(lease, out _)) { lease.Releasing = true; continue; }
                if (!Valid(lease) || Now - lease.Updated > Config.NetworkTimeout.Value
                    || lease.State.Phase == TelekinesisPhase.Requesting && Now - lease.Started > Config.NetworkTimeout.Value
                    || lease.Quick&&lease.State.Phase==TelekinesisPhase.Held&&Now-lease.Started>Config.NetworkTimeout.Value
                    || lease.State.Phase == TelekinesisPhase.Launching && Now - lease.LaunchRequestedAt > Config.NetworkTimeout.Value
                    || lease.State.Phase == TelekinesisPhase.Launched && Now - lease.Launched > Config.ProjectileLifetime.Value)
                { if (HasPending(lease)) lease.Releasing = true; else Finish(lease); }
            }
        }
        private void TrimSuspensions()
        {
            var service = SuspensionService.Current;
            if (!service) return;
            var peers = new Dictionary<long, List<TelekinesisLease>>();
            foreach (var lease in sessions.Values)
            {
                if (lease.State.Phase != TelekinesisPhase.Suspended) continue;
                if (!peers.TryGetValue(lease.Peer, out var list)) peers.Add(lease.Peer, list = new List<TelekinesisLease>());
                list.Add(lease);
            }
            foreach (var list in peers.Values)
            {
                var character = ZDOMan.instance.GetZDO(list[0].Character);
                var limit = SuspensionService.PublishedLimit(character);
                list.Sort((a, b) => a.SuspendedAt.CompareTo(b.SuspendedAt));
                for (var i = 0; i < list.Count - limit; i++) Finish(list[i]);
            }
        }
        // Retain the string field for compatibility with the existing network packet format.
        private void Reject(long peer, string id) => network.Send(peer, TelekinesisMessage.Reject, id, p => p.Write(string.Empty), true);
        private void Broadcast(TelekinesisLease lease)
        {
            var changed = lease.Revision == 0 || lease.Phase != lease.State.Phase;
            lease.Phase = lease.State.Phase; lease.Revision++;
            network.Send(ZRoutedRpc.Everybody, TelekinesisMessage.Lease, lease.Id, lease.Write, true);
            if ((Config.NetworkDebugLogging.Value||lease.Quick&&QuickThrowService.Current?.Config.DebugLogging.Value==true) && changed)
                network.Log.LogDebug("Telekinesis " + lease.Id + " " + lease.Phase + " peer=" + lease.Peer);
        }
        private void Finish(TelekinesisLease lease)
        {
            if (!sessions.ContainsKey(lease.Id)) return;
            if(AwaitingLaunch(lease)){lease.Releasing=true;return;}
            QuickThrowDiagnostics.Server(lease,"LeaseFinish phase="+lease.State.Phase+" flightAge="+(Now-lease.Launched)
                +" releasing="+lease.Releasing+" pending="+HasPending(lease)+" rejection="+(lease.FlightRejection??"none"));
            if(lease.Quick&&lease.FlightRejection!=null)NearResult(lease,false,lease.FlightRejection,Vector3.zero);
            if(lease.NearPending)NearResult(lease,false,"LeaseEnded",Vector3.zero);
            var zdo = ZDOMan.instance.GetZDO(lease.Object);
            if(lease.LaunchConfirmed && lease.DestroyAfterFlight && zdo!=null && zdo.IsValid()
                &&zdo.GetString(SorceryZdoKeys.Telekinesis.CommittedLease,"")==lease.Id)
            {
                TelekinesisNetworkObject.SetOwner(zdo,ZNet.GetUID());
                ZDOMan.instance.DestroyZDO(zdo);lease.Destroyed=true;
            }
            var inventoryResolved=InventoryQuickThrowRules.Resolved(lease.State.Phase==TelekinesisPhase.Settling,
                lease.InventoryImpactSettled,HasPending(lease));
            lease.State.Transition(TelekinesisPhase.Released);
            Broadcast(lease);
            sessions.Remove(lease.Id); pending.Remove(lease.Id); hits.Remove(lease.Id);separated.Remove(lease.Id);
            reservations.Release(lease.Peer, lease.Object.ToString(), lease.Id);
            if (!lease.Destroyed && zdo != null && zdo.IsValid() && zdo.IsOwner())
            {
                var connected = lease.Peer == ZNet.GetUID() || ZNet.instance.GetPeer(lease.Peer) != null;
                TelekinesisNetworkObject.SetOwner(zdo, connected ? lease.Peer : 0);
            }
            if(lease.InventoryQuickThrow)
            {
                var survived=inventoryResolved && lease.LaunchConfirmed && !lease.Destroyed && lease.FlightRejection==null
                    && zdo!=null && zdo.IsValid() && zdo.GetOwner()==lease.Peer && PlayerAllowed(lease,out _);
                var revision=zdo?.DataRevision ?? 0;
                network.Send(lease.Peer,TelekinesisMessage.InventoryResolved,lease.Id,
                    reply=>{reply.Write(lease.Object);reply.Write((long)revision);reply.Write(survived);reply.Write(lease.InventoryRecall);reply.Write(lease.Launched>0);},true);
            }
        }
        internal void Shutdown() { foreach (var lease in new List<TelekinesisLease>(sessions.Values)) Finish(lease); }
    }
}
