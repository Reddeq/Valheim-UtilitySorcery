using System;

namespace ReddeqsUtilitySorcery.Concentration
{
    // One independent resource context. No Player, world or vanilla resource state.
    internal sealed class ConcentrationPool
    {
        internal float Current { get; private set; }
        internal float Maximum { get; private set; }
        internal float Reserved { get; private set; }
        internal float AvailableMaximum => Maximum - Reserved;
        internal float BaseRegen { get; private set; }
        private int continuousUsers;

        internal ConcentrationPool(float current = 0)
        {
            if (!Valid(current)) throw new ArgumentOutOfRangeException(nameof(current));
            Current = current;
        }
        internal static bool Valid(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0;
        internal void Configure(float maximum, float regen, float reserved)
        {
            if (!Valid(maximum) || !Valid(regen) || !Valid(reserved)) throw new ArgumentOutOfRangeException(nameof(maximum));
            Maximum = maximum; BaseRegen = regen; Reserved = Math.Min(maximum, reserved);
            Current = Math.Min(Current, AvailableMaximum);
        }
        internal bool CanSpend(float amount) => Valid(amount) && Current >= amount;
        internal bool TrySpend(float amount)
        {
            if (!CanSpend(amount)) return false;
            Current -= amount;
            return true;
        }
        internal void Refund(float amount)
        {
            if (!Valid(amount)) throw new ArgumentOutOfRangeException(nameof(amount));
            Current = (float)Math.Min(AvailableMaximum, (double)Current + amount);
        }
        internal static int RestMultiplier(bool rested, bool resting) => resting ? 3 : rested ? 2 : 1;
        internal void Tick(float seconds, bool rested, bool resting)
        {
            if (!Valid(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (continuousUsers > 0) return;
            Current = (float)Math.Min(AvailableMaximum, Current + (double)BaseRegen * RestMultiplier(rested, resting) * seconds);
        }
        internal IDisposable BeginContinuous() => new ContinuousUse(this);
        private sealed class ContinuousUse : IDisposable
        {
            private ConcentrationPool pool;
            internal ContinuousUse(ConcentrationPool pool) { this.pool = pool; pool.continuousUsers++; }
            public void Dispose()
            {
                if (pool == null) return;
                pool.continuousUsers--; pool = null;
            }
        }
    }
}
