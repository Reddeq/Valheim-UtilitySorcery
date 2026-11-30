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
        private bool suspendRequested, transferred;
        private readonly bool resuming;
        private bool resumeComplete;
        private readonly float heldBaseline, concentrationBaseline;
        private float suspendRequestedAt;
        private Vector3 previousPosition;
        private TelekinesisItemImpact itemSnapshot;
        private double heldSeconds;
        private IDisposable continuousUse;
        internal double ConcentrationSpent { get; private set; }
        public string AbilityId => AbilityIds.Telekinesis;
        public bool CapturesScroll => !ended && physics != null && !launchRequested;

        internal TelekinesisSession(AbilityContext context, TelekinesisConfig config, TelekinesisTargetAdapter target, string resumeLease = null)
        {
            player = context.Player;
            skills = context.Skills;
            this.config = config;
            this.target = target;
            ObjectId = target.View.GetZDO().m_uid;
            var network = TelekinesisNetworkManager.Current;
            resuming = resumeLease != null;
            networkId = resumeLease ?? network.Acquire(player, target, skills.GetLevel(player, AbilityId));
            SessionId = Guid.ParseExact(networkId, "N");
            previousPosition = target.Body.position;
            if (resuming)
            {
                var lease = network.Get(networkId);
                heldBaseline = lease?.HeldSeconds ?? 0; concentrationBaseline = lease?.ConcentrationSpent ?? 0;
                network.Resume(networkId, skills.GetLevel(player, AbilityId));
            }
        }

        public AbilityResult FixedTick(float deltaTime)
        {
            var network = TelekinesisNetworkManager.Current;
            var lease = network ? network.Get(networkId) : null;
            if (ended || !config.Enabled.Value || !PlayerAuthority.IsLocalOwner(player) || lease == null
                || lease.Phase == TelekinesisPhase.Released
                || Time.realtimeSinceStartup - lease.Updated > config.NetworkTimeout.Value)
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (lease.Phase == TelekinesisPhase.Requesting) return AbilityResult.Succeeded();
            if (resuming && !resumeComplete)
            {
                if (lease.ResumeRejected) return AbilityResult.Failed(AbilityFailure.Rejected);
                if (lease.Phase == TelekinesisPhase.Suspended)
                    return Time.realtimeSinceStartup - StartedAt <= config.NetworkTimeout.Value
                        ? AbilityResult.Succeeded() : AbilityResult.Failed(AbilityFailure.Rejected);
                if (lease.Phase != TelekinesisPhase.Held) return AbilityResult.Failed(AbilityFailure.Rejected);
                resumeComplete = true;
                if (SuspensionService.Current) SuspensionService.Current.CompleteReclaim(player, networkId);
            }
            if (physics == null)
            {
                // A grant is not proof of ownership; wait for the actual owner revision.
                if (Time.realtimeSinceStartup - StartedAt > config.NetworkTimeout.Value)
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (!target.View || !target.View.IsValid()) return AbilityResult.Failed(AbilityFailure.Rejected);
                if (!target.View.IsOwner() || target.View.GetZDO().DataRevision < lease.MinimumRevision) return AbilityResult.Succeeded();
                if (!target.CanControl(player)) return AbilityResult.Failed(AbilityFailure.Rejected);
                var item = target.Body.GetComponent<ItemDrop>();
                if (item && !resuming) ItemDrop.LoadFromZDO(item.m_itemData, target.View.GetZDO());
                Owner = target.View.GetZDO().GetOwner();
                physics = new TelekinesisPhysicsController(player, target, config, config.Range(AbilityBalanceRuntime.Power(player, AbilityId)));
                itemSnapshot = new TelekinesisItemImpact(target);
                continuousUse = Concentration.ConcentrationService.Current?.BeginContinuous(player);
                AbilityEffectEvents.Emit(AbilityEffectKind.Activated, player, AbilityId);
                AbilityEffectEvents.Emit(AbilityEffectKind.Grabbed, player, AbilityId, target.Body, SessionId);
            }
            if (!target.CanControl(player) || !itemSnapshot.Unchanged || target.View.GetZDO().m_uid != ObjectId || target.View.GetZDO().GetOwner() != Owner)
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (suspendRequested)
            {
                if (lease.Phase == TelekinesisPhase.Suspended)
                {
                    transferred = SuspensionService.Current
                        && SuspensionService.Current.Adopt(player, networkId, target, physics, Owner);
                    return AbilityResult.Failed(transferred ? AbilityFailure.Pending : AbilityFailure.Rejected);
                }
                if (Time.realtimeSinceStartup - suspendRequestedAt > config.NetworkTimeout.Value)
                    return AbilityResult.Failed(AbilityFailure.Rejected);
            }
            if (!TelekinesisPermissions.Allowed(player.GetPlayerID(), previousPosition, target.Body.position, lease.Radius))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            previousPosition = target.Body.position;
            if (!TelekinesisPermissions.Allowed(player.GetPlayerID(), previousPosition,
                player.GetEyePoint() + player.GetLookDir().normalized * physics.HoldDistance, lease.Radius))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (launchRequested && lease.Phase == TelekinesisPhase.Launching)
            {
                var launch = TelekinesisThrowController.Launch(player, skills, config, target, SessionId);
                if (!launch.Success) return launch;
                launched = true;
                AbilityEffectEvents.Emit(AbilityEffectKind.Thrown, player, AbilityId, target.Body, SessionId);
                network.Launched(networkId);
                return AbilityResult.Failed(AbilityFailure.Pending); // Ends holding without releasing the launched lease.
            }
            var level = AbilityBalanceRuntime.Power(player, AbilityId);
            // Bounded geometric tolerance, never an unbounded network grace period.
            if (target.DistanceTo(player.transform.position) > config.Range(level) + 0.5f)
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            var actualCost = AbilityBalanceRuntime.Get(player, AbilityId).Drain * deltaTime;
            var resource = Concentration.ConcentrationService.Current;
            if (resource?.CanSpend(player, actualCost) != true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            if (!physics.TryApply(player, level, deltaTime))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (!resource.TrySpend(player, actualCost)) return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            ConcentrationSpent += actualCost;
            heldSeconds += deltaTime;
            lease.HeldSeconds = heldBaseline + (float)heldSeconds;
            lease.ConcentrationSpent = concentrationBaseline + (float)ConcentrationSpent;
            return AbilityResult.Succeeded();
        }

        public void Scroll(float direction)
        {
            if (!ended && player && physics != null && !launchRequested) physics.Scroll(direction, config.Range(AbilityBalanceRuntime.Power(player, AbilityId)));
        }

        public AbilityResult Interact()
        {
            if (ended || physics == null || launchRequested || suspendRequested || !target.CanControl(player) || target.View.GetZDO().m_uid != ObjectId
                || target.View.GetZDO().GetOwner() != Owner)
                return AbilityResult.Failed(AbilityFailure.Rejected);
            var cost = AbilityBalanceRuntime.Get(player, AbilityId).Cost;
            if (Concentration.ConcentrationService.Current?.CanSpend(player, cost) != true) return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            launchRequested = true;
            TelekinesisNetworkManager.Current.Launch(networkId);
            return AbilityResult.Failed(AbilityFailure.Pending); // Keep session while the server authorizes launch.
        }

        private bool ValidSuspendTarget()
        {
            var service = SuspensionService.Current;
            var network = TelekinesisNetworkManager.Current;
            return !(ended || physics == null || launchRequested || suspendRequested
                || !service || !network || !network.Ready || network.Get(networkId)?.Phase != TelekinesisPhase.Held
                || !target.CanControl(player) || target.View.GetZDO().m_uid != ObjectId || target.View.GetZDO().GetOwner() != Owner
                || !SuspensionTargeting.Score(player, target, service.Config.AimToleranceDegrees.Value, out _, out _) );
        }

        internal bool CanPreviewSuspend() => ValidSuspendTarget() && SuspensionService.Current.HasPreviewCapacity(player);

        internal AbilityResult Suspend()
        {
            var service = SuspensionService.Current;
            var network = TelekinesisNetworkManager.Current;
            if (!ValidSuspendTarget()) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            if (!service.Prepare(player)) return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            suspendRequested = true; suspendRequestedAt = Time.realtimeSinceStartup;
            network.Suspend(networkId);
            return AbilityResult.Succeeded();
        }

        public void End() => End(true);

        public void End(bool interrupted)
        {
            if (ended) return;
            ended = true;
            continuousUse?.Dispose();
            if (physics != null && !launched) AbilityEffectEvents.Emit(interrupted && !transferred ? AbilityEffectKind.Interrupted : AbilityEffectKind.Released, player, AbilityId, target.Body);
            var network = TelekinesisNetworkManager.Current;
            var deniedResume = resuming && !resumeComplete && network && network.Get(networkId)?.ResumeRejected == true
                && network.Get(networkId)?.Phase == TelekinesisPhase.Suspended;
            if (!launched && !transferred && !deniedResume && network) network.Release(networkId);
            // No persistent lock and no body settings to restore. Natural momentum is preserved.
            var xp = TelekinesisBalance.HoldExperience(heldSeconds, config.XPPerSecond.Value, config.MaximumHoldXPPerSession.Value);
            if (xp > 0 && PlayerAuthority.IsLocalOwner(player) && !player.IsDead()) skills.AddExperience(player, AbilityId, xp);
        }
    }
}
