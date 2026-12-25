namespace ReddeqsUtilitySorcery.Equipment
{
    // Numeric values are part of the replicated cosmetic state; keep them stable.
    internal enum PassiveEffectState { Disabled = 0, Ready = 1, Cooldown = 2, Unavailable = 3 }

    internal static class PassiveShiftIndicatorState
    {
        // The owner publishes only activation/reservation. Cooldown uses the actual
        // gameplay deadline, so config changes and restored saves need no VFX clock.
        internal static PassiveEffectState Resolve(int availability, double readyAt, double now)
        {
            if (availability == (int)PassiveEffectState.Unavailable) return PassiveEffectState.Unavailable;
            if (availability != (int)PassiveEffectState.Ready) return PassiveEffectState.Disabled;
            return now < readyAt ? PassiveEffectState.Cooldown : PassiveEffectState.Ready;
        }
    }
}
