using System;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class DefensiveShiftRules
    {
        internal const float ActiveHeightTolerance = 1f;
        internal static bool ActiveDestinationAllowed(float distanceSquared, float height, float minimumDistance, float range) =>
            !float.IsNaN(distanceSquared) && !float.IsInfinity(distanceSquared)
            && !float.IsNaN(height) && !float.IsInfinity(height)
            && Math.Abs(height) <= ActiveHeightTolerance
            && distanceSquared >= minimumDistance * minimumDistance && distanceSquared <= range * range;
        internal static float AvailableMaximum(float total, float reserve, bool selected) =>
            selected && total >= reserve ? Math.Max(0, total - reserve) : total;
    }
}
