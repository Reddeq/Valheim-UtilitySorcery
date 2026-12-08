using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class InventoryQuickThrowOperation
    {
        internal readonly string Id=Guid.NewGuid().ToString("N");
        internal readonly InventoryThrowState State=new InventoryThrowState();
        internal Player Owner;
        internal Vector2i Slot;
        internal ItemDrop Drop;
        internal bool Permitted, Recall, Rejected, Resolved, Survived;
        internal bool PreparationCancelled,AcquireSent,ServerLaunched;
        internal uint Revision;
        internal void Permit(bool recall) { if(Permitted||Rejected)return; Permitted=true;Recall=recall; }
        internal void Resolve(ZDOID item,uint revision,bool survived,bool recallAuthorized,bool launched)
        {
            if(Resolved||!Drop||Drop.GetComponent<ZNetView>().GetZDO()?.m_uid!=item)return;
            Resolved=true;Revision=revision;Survived=survived;Recall &= recallAuthorized;ServerLaunched=launched;
        }
        internal void Cancel(InventoryThrowPhase reason=InventoryThrowPhase.Cancelled)
        {
            State.MoveTo(reason);
            TelekinesisNetworkManager.Current?.ForgetInventory(this);
        }
    }

    internal sealed class InventoryQuickThrowSession : IAbilitySession
    {
        private readonly AbilityContext context;
        private readonly TelekinesisConfig config;
        private readonly QuickThrowCombatSettings combat;
        private readonly ItemDrop.ItemData source;
        private readonly InventoryQuickThrowOperation operation;
        private float started,nextShoulderRefresh,nextShoulderSample;
        private Vector3? publishedAim;
        private bool released;
        private Ray releaseRay;
        private Vector3 releaseAim;
        private QuickThrowShoulderPreview preview;
        internal bool Aiming=>!ended&&!released;
        private QuickThrowSession session;
        private bool ended;
        public string AbilityId=>AbilityIds.Telekinesis;
        public bool CapturesScroll=>false;
        internal InventoryQuickThrowSession(AbilityContext context,TelekinesisConfig config,QuickThrowCombatSettings combat,ItemDrop.ItemData source,Vector2i slot)
        {
            this.context=context;this.config=config;this.combat=combat;this.source=source;
            operation=new InventoryQuickThrowOperation{Owner=context.Player,Slot=slot};
            preview=QuickThrowShoulderPreview.Create(context.Player,source.m_dropPrefab);
            RefreshShoulder();
        }
        private void RefreshShoulder()
        {
            var now=Time.realtimeSinceStartup;
            if(now<nextShoulderSample)return;
            nextShoulderSample=now+QuickThrowShoulderState.AimUpdateSeconds;
            var aim=preview?preview.AimPoint:QuickThrowSpawnGeometry.SampleAim(context.Player,source.m_dropPrefab);
            if(now<nextShoulderRefresh&&!QuickThrowShoulderState.AimChanged(publishedAim,aim))return;
            nextShoulderRefresh=now+QuickThrowShoulderState.RefreshSeconds;
            publishedAim=aim;
            QuickThrowShoulderState.Publish(context.Player,operation.Id,source.m_dropPrefab.name.GetStableHashCode(),aim);
        }
        private bool SourceValid()=>QuickThrowService.Current?.Available(context.Player)==true
            && InventoryQuickThrowExtraction.PreviewSourceAvailable(context.Player,context.Player.GetInventory(),source,operation.Slot);
        internal bool Release()
        {
            if(!Aiming || !SourceValid()){QuickThrowDiagnostics.Rejected("ReleaseSourceOrAbilityChanged");return false;}
            if(!Utils.GetMainCamera()){QuickThrowDiagnostics.Rejected("CameraUnavailable");return false;}
            if(!TelekinesisNetworkManager.Current || !TelekinesisNetworkManager.Current.Ready
                || TelekinesisNetworkManager.Current.InventoryPending)
            {QuickThrowDiagnostics.Rejected("NetworkUnavailableOrPending");return false;}
            if(Concentration.ConcentrationService.Current?.CanSpend(context.Player,
                    AbilityBalanceRuntime.Get(context.Player,AbilityIds.Telekinesis,ModifierIds.QuickThrow).Cost)!=true)
            {QuickThrowDiagnostics.Rejected("InsufficientConcentration");return false;}
            if(!InventoryQuickThrowExtraction.SourceAvailable(context.Player,context.Player.GetInventory(),source,operation.Slot))return false;
            var camera=Utils.GetMainCamera();
            if(!camera)return false;
            releaseRay=camera.ViewportPointToRay(new Vector3(0.5f,0.5f));
            if(!QuickThrowTargeting.Aim(context.Player,null,out releaseAim,releaseRay).Success)return false;
            if(!InventoryQuickThrowExtraction.Position(context.Player,source.m_dropPrefab,out _,shoulder:true,aim:releaseAim))return false;
            released=true;started=Time.realtimeSinceStartup;
            QuickThrowShoulderState.Clear(context.Player,operation.Id);
            if(preview)preview.Close();preview=null;
            TelekinesisNetworkManager.Current.RequestInventory(operation,source.m_dropPrefab.name.GetStableHashCode(),context.SkillLevel);
            return true;
        }
        public AbilityResult FixedTick(float deltaTime)
        {
            if(ended)return AbilityResult.Failed(AbilityFailure.Rejected);
            if(!released)
            {
                if(SourceValid() && Utils.GetMainCamera()){RefreshShoulder();return AbilityResult.Succeeded();}
                QuickThrowShoulderState.Clear(context.Player,operation.Id);
                QuickThrowDiagnostics.Rejected("AimSourceOrAbilityChanged");
                return AbilityResult.Failed(AbilityFailure.Rejected);
            }
            if(session!=null)
            {
                var result=session.FixedTick(deltaTime);
                if(session.Launched)operation.State.MoveTo(InventoryThrowPhase.QuickThrowFlight);
                return result;
            }
            if(operation.Rejected || !config.Enabled.Value || QuickThrowService.Current?.Available(context.Player)!=true
                || Time.realtimeSinceStartup-started>config.NetworkTimeout.Value || !Utils.GetMainCamera())
            {
                QuickThrowDiagnostics.Rejected(operation.Rejected?"InventoryPermitRejected":"InventoryPermitTimeoutOrUnavailable");
                return AbilityResult.Failed(AbilityFailure.Rejected);
            }
            if(!operation.Permitted)return AbilityResult.Succeeded();
            var cost=AbilityBalanceRuntime.Get(context.Player,AbilityIds.Telekinesis,ModifierIds.QuickThrow).Cost;
            if(Concentration.ConcentrationService.Current?.CanSpend(context.Player,cost)!=true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            // A permit has one extraction attempt; failure never loops and consumes
            // another unit on the next tick.
            operation.Drop=InventoryQuickThrowExtraction.Extract(context.Player,source,operation.Slot,operation.Id,operation.State,combat,releaseAim);
            if(!operation.Drop){QuickThrowDiagnostics.Rejected("ExtractionFailed");return AbilityResult.Failed(AbilityFailure.Rejected);}
            operation.Recall=operation.Recall && InventoryQuickThrowRules.Equipment(source);
            operation.Drop.gameObject.AddComponent<InventoryQuickThrowFlight>().Initialize(operation,config);
            var target=TelekinesisTargets.Resolve(operation.Drop.GetComponent<Rigidbody>());
            if(target==null)return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            session=new QuickThrowSession(context,config,target,releaseAim,combat,operation.Id,releaseRay);
            operation.AcquireSent=true;
            return AbilityResult.Succeeded();
        }
        public void Scroll(float direction) { }
        public void End()
        {
            if(ended)return;ended=true;
            QuickThrowShoulderState.Clear(context.Player,operation.Id);
            if(preview)preview.Close();preview=null;
            if(!released)return;
            try { session?.End(); }
            finally
            {
                if(session?.Launched!=true)
                {
                    TelekinesisNetworkManager.Current?.Release(operation.Id);
                    if(operation.Drop)operation.PreparationCancelled=true;
                    else operation.Cancel();
                }
            }
        }
    }

    // This observer never creates or replaces an item. It waits for the server's
    // final receipt AND its native data revision after durability settlement.
    internal sealed class InventoryQuickThrowFlight : MonoBehaviour
    {
        private InventoryQuickThrowOperation operation;
        private ZNetView view;
        private float deadline;
        private bool handedOff;
        internal bool Protects => operation!=null && operation.State.Phase>=InventoryThrowPhase.WorldPrepared
            &&operation.State.Phase<InventoryThrowPhase.ImpactResolved;
        internal void Initialize(InventoryQuickThrowOperation operation,TelekinesisConfig config)
        {
            this.operation=operation;view=GetComponent<ZNetView>();
            deadline=Time.realtimeSinceStartup+config.ProjectileLifetime.Value+config.NetworkTimeout.Value*4;
        }
        private void FixedUpdate()
        {
            try { Tick(); }
            catch(Exception error)
            {
                TelekinesisNetworkManager.Current?.Log.LogError("Inventory Quick Throw observer stopped; preserving world item: "+error);
                operation?.Cancel();Destroy(this);
            }
        }
        private void Tick()
        {
            if(operation==null)return;
            if(!view||!view.IsValid()||!operation.Drop){operation.Cancel(InventoryThrowPhase.Destroyed);Destroy(this);return;}
            if(operation.State.Phase>=InventoryThrowPhase.Recovered){Destroy(this);return;}
            var network=TelekinesisNetworkManager.Current;
            if(!network||!network.Ready||!PlayerAuthority.IsWorldReady||!PlayerAuthority.IsLocalOwner(operation.Owner)
                ||operation.Owner.IsDead()||operation.Owner.IsTeleporting()||Time.realtimeSinceStartup>deadline)
            {operation.Cancel();Destroy(this);return;}
            var zdo=view.GetZDO();
            // Server escrow during acquire/impact settlement is expected. Any other
            // owner permanently disqualifies this exact operation from Recall.
            if(zdo.GetOwner()!=ZNet.GetUID() && zdo.GetOwner()!=network.ServerPeer)
            {operation.Cancel(InventoryThrowPhase.OwnershipLost);Destroy(this);return;}
            if(operation.PreparationCancelled && (!operation.AcquireSent ||operation.Rejected ||operation.Resolved&&!operation.ServerLaunched))
            {
                if(!view.IsOwner() ||zdo.DataRevision<operation.Revision ||TelekinesisNetworkManager.Locked(zdo.m_uid)!=null
                    ||TelekinesisNetworkManager.PendingItem(zdo.m_uid))return;
                ItemDrop.LoadFromZDO(operation.Drop.m_itemData,zdo);
                // Only the confirmed surviving native object can be recovered.
                // Never reconstruct it from a remembered prefab or inventory clone.
                if(TelekinesisPermissions.Allowed(operation.Owner.GetPlayerID(),operation.Drop.transform.position,
                        operation.Owner.transform.position,0.5f))
                    RecallTransfer.TryTransfer(operation.Owner,operation.Drop,operation.Slot,network.Log,true);
                operation.Cancel();Destroy(this);return;
            }
            if(operation.Rejected){operation.Cancel();Destroy(this);return;}
            if(!operation.Resolved)return;
            if(!operation.Survived){operation.Cancel();Destroy(this);return;}
            if(operation.State.Phase!=InventoryThrowPhase.QuickThrowFlight || !view.IsOwner()
                || zdo.DataRevision<operation.Revision || TelekinesisNetworkManager.Locked(zdo.m_uid)!=null
                ||TelekinesisNetworkManager.PendingItem(zdo.m_uid)||TelekinesisImpactHandler.Find(GetComponent<Rigidbody>()))return;
            ItemDrop.LoadFromZDO(operation.Drop.m_itemData,zdo);
            if(operation.Drop.m_itemData.m_stack!=1){operation.Cancel(InventoryThrowPhase.Destroyed);Destroy(this);return;}
            if(!operation.State.MoveTo(InventoryThrowPhase.ImpactResolved))return;
            if(operation.Recall && RecallService.Current?.BeginInventoryReturn(operation)==true)handedOff=true;
            else operation.Cancel();
            network.ForgetInventory(operation);
            Destroy(this);
        }
        private void OnDestroy() { if(!handedOff)operation?.Cancel(); }
        private void OnDisable() { if(!handedOff)operation?.Cancel(); }
    }
}
