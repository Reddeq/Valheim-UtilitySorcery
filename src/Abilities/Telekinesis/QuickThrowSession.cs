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
        private readonly TelekinesisTargetAdapter target;
        private readonly string id;
        private readonly float started=Time.realtimeSinceStartup;
        private bool requested,launched,ended;
        public string AbilityId=>AbilityIds.Telekinesis;
        public bool CapturesScroll=>false;
        internal QuickThrowSession(AbilityContext context,TelekinesisConfig config,TelekinesisTargetAdapter target,Vector3 aim)
        {
            this.context=context;this.config=config;this.target=target;
            id=TelekinesisNetworkManager.Current.Acquire(context.Player,target,context.SkillLevel,true,aim);
        }
        public AbilityResult FixedTick(float deltaTime)
        {
            var network=TelekinesisNetworkManager.Current;var lease=network?network.Get(id):null;
            if(ended||!config.Enabled.Value||QuickThrowService.Current?.Available(context.Player)!=true||lease==null
                ||lease.Phase==TelekinesisPhase.Released||Time.realtimeSinceStartup-started>config.NetworkTimeout.Value
                ||!target.View||!target.View.IsValid())return Fail();
            if(lease.Phase==TelekinesisPhase.Requesting)return AbilityResult.Succeeded();
            if(!target.View.IsOwner()||target.View.GetZDO().DataRevision<lease.MinimumRevision)return AbilityResult.Succeeded();
            if(!target.CanControl(context.Player)||!QuickThrowTargeting.Spatial(target,context.Player.transform.position,
                context.Player.GetEyePoint(),lease.QuickRadius,context.Player.GetPlayerID()))return Fail();
            if(!requested)
            {
                requested=true;
                var item=target.Body.GetComponent<ItemDrop>();if(item)ItemDrop.LoadFromZDO(item.m_itemData,target.View.GetZDO());
                network.Launch(id);
            }
            if(lease.Phase!=TelekinesisPhase.Launching)return AbilityResult.Succeeded();
            var result=TelekinesisThrowController.Launch(context.Player,context.Skills,config,target,Guid.ParseExact(id,"N"),lease);
            if(!result.Success)return result;
            launched=true;network.Launched(id);
            AbilityEffectEvents.Emit(AbilityEffectKind.QuickThrown,context.Player,AbilityId,target.Body);
            return AbilityResult.Failed(AbilityFailure.Pending);
        }
        public void Scroll(float direction) { }
        public void End()
        {
            if(ended)return;ended=true;
            if(!launched&&TelekinesisNetworkManager.Current)TelekinesisNetworkManager.Current.Release(id);
        }
        private static AbilityResult Fail()=>AbilityResult.Failed(AbilityFailure.Rejected);
    }
}
