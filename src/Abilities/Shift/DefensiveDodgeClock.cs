using System;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Gameplay time only: independent of animation controllers, clips and events.
    internal sealed class DefensiveDodgeClock
    {
        internal const float Duration = 0.35f;
        private float remaining;
        internal bool Running => remaining > 0;
        internal bool Invincible => Running;
        internal float RemainingImmunity => remaining;
        internal void Begin(float additionalImmunity = 0) => remaining = Duration + Math.Max(0, additionalImmunity);
        internal void Tick(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0) { Cancel(); return; }
            remaining = Math.Max(0, remaining - dt);
        }
        // The defensive phase owns the whole native dodge queue until it ends.
        // Do not preserve a delayed second cast from input during the window.
        internal float ConsumeQueuedDodge(float dt)
        {
            Tick(dt);
            return 0f;
        }
        internal void Cancel() => remaining = 0;
    }
}
