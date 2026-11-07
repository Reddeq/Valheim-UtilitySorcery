using System;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class VerticalShiftRules
    {
        internal static bool Enabled(bool airShiftEnabled, bool sneakHeld) => airShiftEnabled && sneakHeld;

        // A shortened ascent must still move at least a metre and clear the
        // existing destination validator's minimum displacement (capsule radius).
        internal static float SafeHeight(float requested, float? obstruction, float skin, float radius)
        {
            if (!Finite(requested) || requested <= 0 || !Finite(skin) || skin < 0
                || !Finite(radius) || radius <= 0
                || obstruction.HasValue && (!Finite(obstruction.Value) || obstruction.Value < 0)) return 0;
            var height = obstruction.HasValue ? Math.Min(requested, Math.Max(0, obstruction.Value - skin)) : requested;
            return height >= Math.Max(1f, radius) ? height : 0;
        }

        internal static float FallAltitude(float previous, float destination) => Math.Max(previous, destination);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
