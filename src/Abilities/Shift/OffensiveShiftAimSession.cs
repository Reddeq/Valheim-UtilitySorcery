using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Hold-to-aim lifetime: re-resolves the rear teleport at low frequency and poses a
    // local phantom at the safe point. The input layer decides release: it commits via
    // the normal cast transaction when HasValidTarget, otherwise cancels with no cost.
    internal sealed class OffensiveShiftAimSession : IAbilitySession, IAbilitySessionEndReason
    {
        private const float ResolveInterval = 0.1f;
        private readonly Player player;
        private readonly OffensiveShiftTargetResolver resolver;
        private readonly SorceryPersistence progression;
        private readonly ShiftEffectsSystem effects;
        private OffensiveShiftPhantom phantom;
        private float nextResolve;
        internal bool HasValidTarget { get; private set; }
        public string AbilityId => AbilityIds.Shift;
        public bool CapturesScroll => false;

        internal OffensiveShiftAimSession(Player player, OffensiveShiftTargetResolver resolver, SorceryPersistence progression, ShiftEffectsSystem effects)
        {
            this.player = player;
            this.resolver = resolver;
            this.progression = progression;
            this.effects = effects;
        }

        public AbilityResult FixedTick(float deltaTime)
        {
            if (!player || player.IsDead() || !PlayerAuthority.IsLocalOwner(player))
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            effects?.UpdateOffensiveAimSound();
            // RaycastAll plus the candidate sweep is hot-path work the single-cast path
            // never paid; throttle it while held instead of resolving every frame.
            if (Time.time < nextResolve) return AbilityResult.Succeeded();
            nextResolve = Time.time + ResolveInterval;
            var range = AbilityBalanceRuntime.Get(player, AbilityIds.Shift).Range;
            var solution = resolver.ResolveAim(player, range, progression.AllowsAirShift(player));
            HasValidTarget = solution.Success;
            if (solution.Success)
            {
                if (!phantom) phantom = OffensiveShiftPhantom.Ensure(player);
                if (phantom) phantom.Show(solution.Destination, solution.Facing);
            }
            else if (phantom) phantom.Hide();
            return AbilityResult.Succeeded();
        }

        public void Scroll(float direction) { }
        public void End() => End(true);
        public void End(bool interrupted)
        {
            effects?.StopOffensiveAimSound();
            if (phantom) phantom.Release();
            phantom = null;
            HasValidTarget = false;
        }
    }
}
