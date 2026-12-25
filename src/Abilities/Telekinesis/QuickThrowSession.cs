using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowSession : IAbilitySession
    {
        private readonly AbilityContext context;
        private readonly TelekinesisConfig config;
        private TelekinesisTargetAdapter target;
        private ZDOID objectId;
        private readonly string id;
        private readonly Guid effectId;
        private readonly float started=Time.realtimeSinceStartup;
        private bool requested,launched,ended;
        private bool prepareRequested,loaded;
        private QuickThrowLift lift;
        private TelekinesisItemImpact itemSnapshot;
        private readonly QuickThrowDiagnostics diagnostics;
        private readonly QuickThrowTargetMotion motion=new QuickThrowTargetMotion();
        public string AbilityId=>AbilityIds.Telekinesis;
        public bool CapturesScroll=>false;
        internal bool Launched=>launched;
        internal QuickThrowSession(AbilityContext context,TelekinesisConfig config,TelekinesisTargetAdapter target,Vector3 aim,QuickThrowCombatSettings settings,string inventoryOperation=null,Ray? releaseRay=null)
        {
            this.context=context;this.config=config;this.target=target;
            objectId=target.View.GetZDO().m_uid;
            var camera=Utils.GetMainCamera();
            if(!camera)throw new InvalidOperationException("Quick Throw camera became unavailable.");
            var ray=releaseRay??camera.ViewportPointToRay(new Vector3(0.5f,0.5f));
            var opponent=QuickThrowCombatTargeting.SelectDetailed(context.Player,ray,settings,out var reason,out var distance,out var angle);
            id=TelekinesisNetworkManager.Current.Acquire(context.Player,target,context.SkillLevel,true,aim,opponent,ray.origin,ray.direction,inventoryOperation);
            effectId=Guid.ParseExact(id,"N");
            diagnostics=new QuickThrowDiagnostics(id);diagnostics.Selection(target,opponent,reason,distance,angle);
            var lease=TelekinesisNetworkManager.Current.Get(id);
            if(lease!=null){lease.Diagnostics=diagnostics;lease.Motion=motion;diagnostics.Confirm(lease);}
        }
        public AbilityResult FixedTick(float deltaTime)
        {
            var network=TelekinesisNetworkManager.Current;var lease=network?network.Get(id):null;
            if(ended||!config.Enabled.Value||QuickThrowService.Current?.Available(context.Player)!=true||lease==null
                ||lease.Phase==TelekinesisPhase.Released||Time.realtimeSinceStartup-started>config.NetworkTimeout.Value)return Fail();
            if(lease.Phase==TelekinesisPhase.Requesting)return AbilityResult.Succeeded();
            if(objectId!=lease.Object)
            {
                var unit=TelekinesisNetworkObject.Instance(lease.Object);
                if(unit==null)return AbilityResult.Succeeded(); // Native creation may follow the routed grant.
                target=unit;objectId=lease.Object;loaded=false;
            }
            if(!target.View||!target.View.IsValid())return Fail();
            lease.Diagnostics=diagnostics;lease.Motion=motion;
            var enemy=QuickThrowCombatTargeting.Find(lease.QuickTarget);
            if(enemy)motion.Sample(QuickThrowCombatTargeting.Center(enemy),enemy.GetVelocity(),Time.fixedTime);
            if(!target.View.IsOwner()||target.View.GetZDO().DataRevision<lease.MinimumRevision)
                return loaded?Fail():AbilityResult.Succeeded();
            if(!loaded)
            {
                if(!target.CanControl(context.Player))return Fail();
                var item=target.Body.GetComponent<ItemDrop>();if(item)ItemDrop.LoadFromZDO(item.m_itemData,target.View.GetZDO());
                itemSnapshot=new TelekinesisItemImpact(target);loaded=true;
            }
            if(!itemSnapshot.Unchanged)return Fail();
            var cost = AbilityBalanceRuntime.Get(context.Player, AbilityIds.Telekinesis, ModifierIds.QuickThrow).Cost;
            if(Concentration.ConcentrationService.Current?.CanSpend(context.Player, cost) != true)return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            if(lease.Combat.Lift&&!requested)
            {
                if(!prepareRequested){prepareRequested=true;network.QuickPrepare(id);return AbilityResult.Succeeded();}
                if(lease.Phase==TelekinesisPhase.Held)return AbilityResult.Succeeded();
                if(lease.Phase!=TelekinesisPhase.Preparing)return Fail();
                if(lift==null)
                {
                    if(!target.CanControl(context.Player)||!QuickThrowLift.Plan(target,lease.Combat.LiftHeight,out var height))return Fail();
                    lift=new QuickThrowLift(target,height,lease.Combat.LiftTime);
                    AbilityEffectEvents.Emit(AbilityEffectKind.QuickPreparing,context.Player,AbilityId,target.Body,effectId,lease.Combat.LiftTime);
                }
                if(!TelekinesisPermissions.Allowed(context.Player.GetPlayerID(),lease.QuickPrepareOrigin,target.Body.position,lease.Radius))return Fail();
                var step=lift.Tick(target,deltaTime);
                if(step<0)return Fail();
                if(step==0)return AbilityResult.Succeeded();
                lift.Dispose();lift=null;
                target.Body.GetComponent<ZSyncTransform>()?.SyncNow();
            }
            if(!target.CanControl(context.Player)||!QuickThrowTargeting.Spatial(target,context.Player.transform.position,
                context.Player.GetEyePoint(),lease.QuickRadius+(lease.Combat.Lift?lease.Combat.LiftHeight:0),context.Player.GetPlayerID(),lease.Combat,true))return Fail();
            if(!requested)
            {
                requested=true;
                network.Launch(id);
            }
            if(lease.Phase!=TelekinesisPhase.Launching)return AbilityResult.Succeeded();
            var result=TelekinesisThrowController.Launch(context.Player,context.Skills,config,target,Guid.ParseExact(id,"N"),out var impulseApplied,lease);
            if(!result.Success)return result;
            launched=true;network.Launched(id,impulseApplied);
            AbilityEffectEvents.Emit(AbilityEffectKind.QuickThrown,context.Player,AbilityId,target.Body,effectId);
            return AbilityResult.Failed(AbilityFailure.Pending);
        }
        public void Scroll(float direction) { }
        public void End()
        {
            if(ended)return;ended=true;
            if(!launched)diagnostics.Finish("CancelledBeforeLaunch");
            try { lift?.Dispose(); }
            finally
            {
                lift=null;
                try { if(!launched)AbilityEffectEvents.Emit(AbilityEffectKind.Interrupted,context.Player,AbilityId,target.Body); }
                finally { if(!launched&&TelekinesisNetworkManager.Current)TelekinesisNetworkManager.Current.Release(id); }
            }
        }
        private static AbilityResult Fail()=>AbilityResult.Failed(AbilityFailure.Rejected);
    }
}
