using System;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class DefensiveShiftRules
    {
        internal const float ActiveHeightTolerance = 1f;
        internal const float MinimumEscapeDistance = 0.2f;
        internal static bool HorizontalEscapeAllowed(float distanceSquared) =>
            distanceSquared >= MinimumEscapeDistance * MinimumEscapeDistance;
        internal static bool ValidActiveRange(float range) =>
            !float.IsNaN(range) && !float.IsInfinity(range) && range >= MinimumEscapeDistance;
        internal const float SearchStep = 0.125f;
        internal static float SearchAngle(int index, bool passive) =>
            index == 0 ? 0 : ((index + 1) / 2) * (passive ? 45 : 15) * (index % 2 == 1 ? 1 : -1);
        internal static bool ActiveDestinationAllowed(float distanceSquared, float height, float minimumDistance, float range) =>
            !float.IsNaN(distanceSquared) && !float.IsInfinity(distanceSquared)
            && !float.IsNaN(height) && !float.IsInfinity(height)
            && Math.Abs(height) <= ActiveHeightTolerance
            && distanceSquared >= minimumDistance * minimumDistance && distanceSquared <= range * range;
        internal static float AvailableMaximum(float total, float reserve, bool selected) =>
            selected && total >= reserve ? Math.Max(0, total - reserve) : total;
    }
}
