using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisThrowController
    {
        internal static AbilityResult Launch(Player player, SkillService skills, TelekinesisConfig config,
            TelekinesisTargetAdapter target, Guid sessionId)
        {
            if (!config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || !target.CanControl(player)
                || TelekinesisImpactHandler.Find(target.Body)) return Fail();
            var level = skills.GetLevel(player);
            if (target.DistanceTo(player.transform.position) > config.Range(level) + 0.5f) return Fail();
            var cost = TelekinesisBalance.AtSkill(level, config.ThrowEitrAtSkill0.Value, config.ThrowEitrAtSkill100.Value);
            var actualCost = cost * Game.m_eitrRate;
            if (!TelekinesisBalance.Finite(actualCost) || actualCost < 0 || player.GetEitr() < actualCost)
                return AbilityResult.Failed(AbilityFailure.InsufficientEitr, TelekinesisIds.ThrowEitr);
            var mass = target.EffectiveMass(config.CargoMassMultiplier.Value, config.PassengerMassMultiplier.Value);
            if (!TelekinesisBalance.Finite(mass) || mass <= 0) return Fail();
            var power = TelekinesisBalance.AtSkill(level, config.ThrowPowerAtSkill0.Value, config.ThrowPowerAtSkill100.Value)
                * TelekinesisBalance.MassResponse(mass, config.MassReference.Value, config.ThrowMassInfluence.Value);
            var impulse = TelekinesisThrowMath.ImpulseVelocity(target.Body.linearVelocity, player.GetLookDir(), power, config.ThrowVelocityLimit.Value);
            if (impulse.sqrMagnitude <= 0 || !TelekinesisThrowMath.Finite(impulse)) return Fail();

            TelekinesisImpactHandler flight = null;
            try
            {
                flight = target.Body.gameObject.AddComponent<TelekinesisImpactHandler>();
                flight.Initialize(player, target, config, mass, sessionId, impulse);
                target.ApplyImpulse(impulse);
                if (actualCost > 0) player.UseEitr(cost);
                var lease = TelekinesisNetworkManager.Current.Get(sessionId.ToString("N"));
                if (lease != null) lease.EitrSpent += actualCost;
            }
            catch
            {
                if (flight) flight.Stop();
                throw; // The common ability controller logs this unexpected failure and ends holding.
            }
            if (config.XPPerThrow.Value > 0) skills.AddExperience(player, config.XPPerThrow.Value);
            return AbilityResult.Succeeded();
        }

        private static AbilityResult Fail() => AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.ThrowFailed);
    }
}
