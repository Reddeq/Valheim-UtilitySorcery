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
        internal static AbilityResult Launch(Player player, SkillService skills, TelekinesisConfig config,
            TelekinesisTargetAdapter target, Guid sessionId,out bool impulseApplied,TelekinesisLease quick=null)
        {
            impulseApplied=false;
            if (!config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || !target.CanControl(player)
                || TelekinesisImpactHandler.Find(target.Body)) return Fail();
            var level = AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis);
            var ordinaryLease = TelekinesisNetworkManager.Current?.Get(sessionId.ToString("N"));
            if (quick == null && (ordinaryLease == null || ordinaryLease.Power != level)) return Fail();
            if (target.DistanceTo(player.transform.position) > (quick!=null?quick.QuickRadius+(quick.Combat.Lift?quick.Combat.LiftHeight:0):config.Range(level)) + (quick!=null?0:0.5f)) return Fail();
            if(quick!=null&&(!quick.Quick||quick.Phase!=TelekinesisPhase.Launching||!target.AllowsQuickThrow||target.Body.isKinematic))return Fail();
            var values = AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, quick != null ? ModifierIds.QuickThrow : null);
            var actualCost = values.Cost;
            var resource = Concentration.ConcentrationService.Current;
            if (resource?.CanSpend(player, actualCost) != true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            var authorization=quick??ordinaryLease;
            if(authorization==null || authorization.Phase!=TelekinesisPhase.Launching)return Fail();
            // If the pool changed during authorization, retain the base throw.
            var enhanced=authorization.ImpulseCost>0f
                &&ImpulseService.Current?.ThrowAvailable(player)==true
                &&resource.CanSpend(player,actualCost+authorization.ImpulseCost);
            if(enhanced)actualCost+=authorization.ImpulseCost;
            else authorization.ClearImpulse();
            var mass = target.EffectiveMass(config.CargoMassMultiplier.Value, config.PassengerMassMultiplier.Value);
            if (!TelekinesisBalance.Finite(mass) || mass <= 0) return Fail();
            var power = (quick!=null?quick.QuickPower:values.ThrowPower)
                * (quick!=null?quick.Combat.MassScale:TelekinesisBalance.MassResponse(mass, config.MassReference.Value, config.ThrowMassInfluence.Value))
                * authorization.ImpulseSpeed;
            var launchLimit=authorization.SpeedLimit(config);
            var aim=quick!=null?QuickThrowCombatTargeting.Aim(player,target,quick,power):target.Body.worldCenterOfMass+player.GetLookDir();
            var impulse = TelekinesisThrowMath.ImpulseVelocity(target.Body.linearVelocity,
                aim-target.Body.worldCenterOfMass,power,launchLimit);
            if (impulse.sqrMagnitude <= 0 || !TelekinesisThrowMath.Finite(impulse)) return Fail();
            quick?.Diagnostics?.Launch(aim,aim,0,target.Body.linearVelocity+impulse,quick.QuickTarget==ZDOID.None?"NoTarget":"PredictionDisabledOrUnavailable");

            // Capture the actual launch pose before physics advances; cosmetics never recompute the throw.
            var launchPosition = target.Body.worldCenterOfMass;
            var launchVelocity = target.Body.linearVelocity + impulse;
            TelekinesisImpactHandler flight = null;
            var paid = false; var applying=false;
            try
            {
                // Single combined debit. If setup fails before applying force,
                // the existing rollback refunds both components.
                if (!resource.TrySpend(player, actualCost)) return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
                paid = true;
                flight = target.Body.gameObject.AddComponent<TelekinesisImpactHandler>();
                flight.Initialize(player, target, config, mass, sessionId, impulse,quick!=null,quick,launchLimit);
                target.ApplyImpulse(impulse);
                applying=true;
                impulseApplied=enhanced;
                var lease = TelekinesisNetworkManager.Current?.Get(sessionId.ToString("N"));
                if (lease != null) lease.ConcentrationSpent += actualCost;
            }
            catch
            {
                try { if (flight) flight.Stop(); }
                finally
                {
                    if(paid&&!applying&&PlayerAuthority.IsLocalOwner(player)) resource.Refund(player, actualCost);
                }
                throw; // The common ability controller logs this unexpected failure and ends holding.
            }
            // Physical launch and payment have already committed. A skill callback
            // (including another mod's patch) must not prevent the caller's Launched RPC.
            try
            {
                var skillGain = quick != null ? QuickThrowService.Current.Config.SkillGain.Value : config.XPPerThrow.Value;
                if (skillGain > 0) skills.AddExperience(player, AbilityIds.Telekinesis, skillGain);
            }
            catch (Exception error)
            {
                TelekinesisNetworkManager.Current?.Log.LogWarning("Telekinesis throw XP failed after committed launch: " + error);
            }
            ShockwaveLaunch.Publish(target.View, sessionId, launchPosition, launchVelocity,
                quick != null ? ShockwaveAction.QuickThrow : ShockwaveAction.TelekinesisThrow);
            return AbilityResult.Succeeded();
        }

        private static AbilityResult Fail() => AbilityResult.Failed(AbilityFailure.Rejected);
    }
}
