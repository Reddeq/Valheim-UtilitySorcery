using System;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisSession : IAbilitySession, IAbilityInteractionSession, IAbilitySessionEndReason
    {
        internal Guid SessionId { get; private set; }
        private readonly string networkId;
        internal ZDOID ObjectId { get; }
        internal long Owner { get; private set; }
        internal float StartedAt { get; } = Time.realtimeSinceStartup;
        private readonly Player player;
        private readonly SkillService skills;
        private readonly TelekinesisConfig config;
        private readonly TelekinesisTargetAdapter target;
        private TelekinesisPhysicsController physics;
        private bool ended, launched, launchRequested;
        private Vector3 previousPosition;
        private TelekinesisItemImpact itemSnapshot;
        private double heldSeconds;
        internal double EitrSpent { get; private set; }
        public string AbilityId => TelekinesisIds.Ability;
        public bool CapturesScroll => !ended && physics != null && !launchRequested;

        internal TelekinesisSession(AbilityContext context, TelekinesisConfig config, TelekinesisTargetAdapter target)
        {
            player = context.Player;
            skills = context.Skills;
            this.config = config;
            this.target = target;
            ObjectId = target.View.GetZDO().m_uid;
            networkId = TelekinesisNetworkManager.Current.Acquire(player, target, skills.GetLevel(player));
            SessionId = Guid.ParseExact(networkId, "N");
            previousPosition = target.Body.position;
        }

        public AbilityResult FixedTick(float deltaTime)
        {
            var network = TelekinesisNetworkManager.Current;
            var lease = network ? network.Get(networkId) : null;
            if (ended || !config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || lease == null
                || lease.Phase == TelekinesisPhase.Released
                || Time.realtimeSinceStartup - lease.Updated > config.NetworkTimeout.Value)
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NetworkLost);
            if (lease.Phase == TelekinesisPhase.Requesting) return AbilityResult.Succeeded();
            if (physics == null)
            {
                // A grant is not proof of ownership; wait for the actual owner revision.
                if (Time.realtimeSinceStartup - StartedAt > config.NetworkTimeout.Value)
                    return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NetworkLost);
                if (!target.View || !target.View.IsValid()) return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NoControl);
                if (!target.View.IsOwner() || target.View.GetZDO().DataRevision < lease.MinimumRevision) return AbilityResult.Succeeded();
                if (!target.CanControl(player)) return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NoControl);
                var item = target.Body.GetComponent<ItemDrop>();
                if (item) ItemDrop.LoadFromZDO(item.m_itemData, target.View.GetZDO());
                Owner = target.View.GetZDO().GetOwner();
                physics = new TelekinesisPhysicsController(player, target, config, config.Range(skills.GetLevel(player)));
                itemSnapshot = new TelekinesisItemImpact(target);
                AbilityEffectEvents.Emit(AbilityEffectKind.Activated, player, AbilityId);
                AbilityEffectEvents.Emit(AbilityEffectKind.Grabbed, player, AbilityId, target.Body);
            }
            if (!target.CanControl(player) || !itemSnapshot.Unchanged || target.View.GetZDO().m_uid != ObjectId || target.View.GetZDO().GetOwner() != Owner)
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NoControl);
            if (!TelekinesisPermissions.Allowed(player.GetPlayerID(), previousPosition, target.Body.position, lease.Radius))
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.WardDenied);
            previousPosition = target.Body.position;
            if (!TelekinesisPermissions.Allowed(player.GetPlayerID(), previousPosition,
                player.GetEyePoint() + player.GetLookDir().normalized * physics.HoldDistance, lease.Radius))
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.WardDenied);
            if (launchRequested && lease.Phase == TelekinesisPhase.Launching)
            {
                var launch = TelekinesisThrowController.Launch(player, skills, config, target, SessionId);
                if (!launch.Success) return launch;
                launched = true;
                AbilityEffectEvents.Emit(AbilityEffectKind.Thrown, player, AbilityId, target.Body);
                network.Launched(networkId);
                return AbilityResult.Failed(AbilityFailure.Pending); // Ends holding without releasing the launched lease.
            }
            var level = skills.GetLevel(player);
            // Bounded geometric tolerance, never an unbounded network grace period.
            if (target.DistanceTo(player.transform.position) > config.Range(level) + 0.5f)
                return AbilityResult.Failed(AbilityFailure.InvalidTarget, TelekinesisIds.TooFar);
            var cost = config.Cost(level) * deltaTime;
            var actualCost = cost * Game.m_eitrRate;
            if (!TelekinesisBalance.Finite(actualCost) || actualCost < 0 || player.GetEitr() < actualCost)
                return AbilityResult.Failed(AbilityFailure.InsufficientEitr, TelekinesisIds.Eitr);
            if (!physics.TryApply(player, level, deltaTime))
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NoControl);
            if (actualCost > 0)
            {
                var before = player.GetEitr();
                player.UseEitr(cost);
                EitrSpent += Math.Max(0, before - player.GetEitr());
            }
            heldSeconds += deltaTime;
            lease.HeldSeconds = (float)heldSeconds;
            lease.EitrSpent = (float)EitrSpent;
            return AbilityResult.Succeeded();
        }

        public void Scroll(float direction)
        {
            if (!ended && player && physics != null && !launchRequested) physics.Scroll(direction, config.Range(skills.GetLevel(player)));
        }

        public AbilityResult Interact()
        {
            if (ended || physics == null || launchRequested || !target.CanControl(player) || target.View.GetZDO().m_uid != ObjectId
                || target.View.GetZDO().GetOwner() != Owner)
                return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.ThrowFailed);
            var cost = TelekinesisBalance.AtSkill(skills.GetLevel(player), config.ThrowEitrAtSkill0.Value, config.ThrowEitrAtSkill100.Value) * Game.m_eitrRate;
            if (player.GetEitr() < cost) return AbilityResult.Failed(AbilityFailure.InsufficientEitr, TelekinesisIds.ThrowEitr);
            launchRequested = true;
            TelekinesisNetworkManager.Current.Launch(networkId);
            return AbilityResult.Failed(AbilityFailure.Pending); // Keep session while the server authorizes launch.
        }

        public void End() => End(true);

        public void End(bool interrupted)
        {
            if (ended) return;
            ended = true;
            if (physics != null && !launched) AbilityEffectEvents.Emit(interrupted ? AbilityEffectKind.Interrupted : AbilityEffectKind.Released, player, AbilityId, target.Body);
            if (!launched && TelekinesisNetworkManager.Current) TelekinesisNetworkManager.Current.Release(networkId);
            // No persistent lock and no body settings to restore. Natural momentum is preserved.
            var xp = TelekinesisBalance.HoldExperience(heldSeconds, config.XPPerSecond.Value, config.MaximumHoldXPPerSession.Value);
            if (xp > 0 && PlayerAuthority.IsLocalOwner(player) && !player.IsDead()) skills.AddExperience(player, xp);
        }
    }
}
