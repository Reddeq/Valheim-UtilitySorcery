using System;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Stable flags belong to the individual creature's ZDO, not its prefab.
    [Flags]
    internal enum CreatureModifier { None = 0, Shifted = 1 }
    internal enum CreatureShiftDirection { None, Approach, Retreat }

    internal static class CreatureModifierRules
    {
        internal const float ShiftRange = 8f;
        internal const float Cooldown = 10f;
        internal const float RetryInterval = 1f;
        internal const CreatureModifier Known = CreatureModifier.Shifted;
        internal static bool Has(int flags, CreatureModifier modifier) => (flags & (int)modifier) != 0;
        internal static bool ValidSingle(CreatureModifier modifier) => modifier != CreatureModifier.None
            && (modifier & Known) == modifier && ((int)modifier & ((int)modifier - 1)) == 0;
        internal static int Set(int flags, CreatureModifier modifier, bool enabled) => !ValidSingle(modifier) ? flags
            : enabled ? flags | (int)modifier : flags & ~(int)modifier;
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal static CreatureShiftDirection Choose(bool fleeingAnimal, float gap, float vertical)
        {
            if (!Finite(gap) || !Finite(vertical) || Math.Abs(vertical) > 3f) return CreatureShiftDirection.None;
            if (fleeingAnimal) return gap <= 10f ? CreatureShiftDirection.Retreat : CreatureShiftDirection.None;
            if (gap <= 2.5f) return CreatureShiftDirection.Retreat;
            return gap >= 10f && gap <= 24f ? CreatureShiftDirection.Approach : CreatureShiftDirection.None;
        }
        internal static bool Improves(CreatureShiftDirection direction, float before, float after) => Finite(before) && Finite(after)
            && (direction == CreatureShiftDirection.Approach && after >= 2.5f && after <= before - 1f
                || direction == CreatureShiftDirection.Retreat && after >= before + 1f);
        internal static bool Ready(long previous, long now) => now > 0 && (previous <= 0
            || previous <= now && now - previous >= Cooldown * TimeSpan.TicksPerSecond);
        internal static bool Fresh(long previous, long now) => previous > 0 && previous <= now
            && now - previous <= 2 * TimeSpan.TicksPerSecond;
    }
}
