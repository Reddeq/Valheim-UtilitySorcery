using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal static class OffensiveShiftRules
    {
        // Conservative support of the combined world-space bounds along the target's
        // horizontal facing. This also handles compound/irregular character colliders.
        internal static float RearExtent(Vector3 extents, Vector3 forward) =>
            Mathf.Abs(forward.x) * extents.x + Mathf.Abs(forward.z) * extents.z;
        internal static Vector3 BehindPoint(Vector3 center, Vector3 extents, Vector3 forward, float gap, float feetHeight)
        {
            var result = center - forward * (RearExtent(extents, forward) + gap);
            result.y = feetHeight;
            return result;
        }
        internal static bool BehindBoundary(Vector3 point, Vector3 center, Vector3 extents, Vector3 forward, float gap) =>
            Vector3.Dot(point - center, forward) <= -RearExtent(extents, forward) - gap + 0.001f;
        internal static bool InRange(Vector3 origin, Vector3 target, Vector3 destination, float range) =>
            (target - origin).sqrMagnitude <= range * range && (destination - origin).sqrMagnitude <= range * range;
    }
}
