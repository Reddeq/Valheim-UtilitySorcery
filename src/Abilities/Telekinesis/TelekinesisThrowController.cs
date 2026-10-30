using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisThrowController
    {
        private static readonly AccessTools.FieldRef<Player,float> Regen=AccessTools.FieldRefAccess<Player,float>("m_eitrRegenTimer");
        internal static AbilityResult Launch(Player player, SkillService skills, TelekinesisConfig config,
            TelekinesisTargetAdapter target, Guid sessionId,TelekinesisLease quick=null)
        {
            if (!config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || !target.CanControl(player)
                || TelekinesisImpactHandler.Find(target.Body)) return Fail();
            var level = skills.GetLevel(player, AbilityIds.Telekinesis);
            if (target.DistanceTo(player.transform.position) > (quick!=null?quick.QuickRadius+(quick.Combat.Lift?quick.Combat.LiftHeight:0):config.Range(level)) + (quick!=null?0:0.5f)) return Fail();
            if(quick!=null&&(!quick.Quick||quick.Phase!=TelekinesisPhase.Launching||!target.AllowsQuickThrow||target.Body.isKinematic))return Fail();
            var cost = quick!=null?quick.QuickCost:TelekinesisBalance.AtSkill(level, config.ThrowEitrAtSkill0.Value, config.ThrowEitrAtSkill100.Value);
            var actualCost = quick!=null?QuickThrowSelection.ActualCost(cost,Game.m_eitrRate):cost * Game.m_eitrRate;
            if (!TelekinesisBalance.Finite(actualCost) || actualCost < 0 || player.GetEitr() < actualCost)
                return AbilityResult.Failed(AbilityFailure.InsufficientEitr);
            var mass = target.EffectiveMass(config.CargoMassMultiplier.Value, config.PassengerMassMultiplier.Value);
            if (!TelekinesisBalance.Finite(mass) || mass <= 0) return Fail();
            var power = (quick!=null?quick.QuickPower:TelekinesisBalance.AtSkill(level, config.ThrowPowerAtSkill0.Value, config.ThrowPowerAtSkill100.Value))
                * (quick!=null?quick.Combat.MassScale:TelekinesisBalance.MassResponse(mass, config.MassReference.Value, config.ThrowMassInfluence.Value));
            var aim=quick!=null?QuickThrowCombatTargeting.Aim(player,target,quick,power):target.Body.worldCenterOfMass+player.GetLookDir();
            var impulse = TelekinesisThrowMath.ImpulseVelocity(target.Body.linearVelocity,
                aim-target.Body.worldCenterOfMass,power,quick!=null?quick.QuickSpeed:config.ThrowVelocityLimit.Value);
            if (impulse.sqrMagnitude <= 0 || !TelekinesisThrowMath.Finite(impulse)) return Fail();
            quick?.Diagnostics?.Launch(aim,aim,0,target.Body.linearVelocity+impulse,quick.QuickTarget==ZDOID.None?"NoTarget":"PredictionDisabledOrUnavailable");

            // Capture the actual launch pose before physics advances; cosmetics never recompute the throw.
            var launchPosition = target.Body.worldCenterOfMass;
            var launchVelocity = target.Body.linearVelocity + impulse;
            TelekinesisImpactHandler flight = null;
            var before=player.GetEitr();var regen=Regen(player);var applying=false;
            try
            {
                flight = target.Body.gameObject.AddComponent<TelekinesisImpactHandler>();
                flight.Initialize(player, target, config, mass, sessionId, impulse,quick!=null,quick);
                if(quick!=null&&actualCost>0)player.UseEitr(cost);
                applying=true;
                target.ApplyImpulse(impulse);
                if (quick==null&&actualCost > 0) player.UseEitr(cost);
                var lease = TelekinesisNetworkManager.Current.Get(sessionId.ToString("N"));
                if (lease != null) lease.EitrSpent += actualCost;
            }
            catch
            {
                try { if (flight) flight.Stop(); }
                finally
                {
                    if(quick!=null&&!applying&&PlayerAuthority.IsLocalOwner(player))
                    {var spent=Mathf.Max(0,before-player.GetEitr());if(spent>0)player.AddEitr(spent);Regen(player)=regen;}
                }
                throw; // The common ability controller logs this unexpected failure and ends holding.
            }
            var skillGain = quick != null ? QuickThrowService.Current.Config.SkillGain.Value : config.XPPerThrow.Value;
            if (skillGain > 0) skills.AddExperience(player, AbilityIds.Telekinesis, skillGain);
            ShockwaveLaunch.Publish(target.View, sessionId, launchPosition, launchVelocity,
                quick != null ? ShockwaveAction.QuickThrow : ShockwaveAction.TelekinesisThrow);
            return AbilityResult.Succeeded();
        }

        private static AbilityResult Fail() => AbilityResult.Failed(AbilityFailure.Rejected);
    }
}
