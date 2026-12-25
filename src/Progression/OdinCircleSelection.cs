using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class OdinCircleSelection
    {
        internal const string LocationName = "StoneCircle";
        internal const float MaximumDistance = 1800f, ArrivalDistance = 12f;
        internal const int MaximumExcluded = 4;
        internal const float AtmosphereDistance = 36f;
        // Smooth, horizontal approach envelope; full strength before Odin appears.
        internal static float ApproachStrength(float distance)
        {
            float t = Mathf.Clamp01((AtmosphereDistance - distance) / (AtmosphereDistance - ArrivalDistance));
            return t * t * (3f - 2f * t);
        }
        internal static float Distance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }
        internal static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x)
            && !float.IsNaN(p.y) && !float.IsInfinity(p.y)
            && !float.IsNaN(p.z) && !float.IsInfinity(p.z);
        internal static bool Select(Vector3 origin, IEnumerable<Vector3> circles, IReadOnlyList<Vector3> excluded,
            Func<Vector3, bool> route, out Vector3 selected)
        {
            selected = default;
            if (!Finite(origin)) return false;
            foreach (var circle in circles.Where(Finite)
                .Where(p => Distance(origin, p) <= MaximumDistance && !excluded.Any(e => Distance(e, p) < 8f))
                .OrderBy(p => Distance(origin, p)))
            {
                if (!route(circle)) continue;
                selected = circle; return true;
            }
            return false;
        }
        // Coarse terrain screen, not a pathfinder. Reject extended water crossings.
        internal static bool DryRoute(Vector3 origin, Vector3 target, float water, Func<Vector3, float> height)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Distance(origin, target) / 8f));
            for (int i = 0; i <= steps; i++)
            {
                var h = height(Vector3.Lerp(origin, target, i / (float)steps));
                if (float.IsNaN(h) || float.IsInfinity(h) || h < water + 0.1f) return false;
            }
            return true;
        }
        internal static bool Advances(Vector3 origin, Vector3 next, Vector3 target) =>
            Distance(next, target) + 1f < Distance(origin, target);
        internal static bool Arrived(Vector3 player, Vector3 target) => Distance(player, target) <= ArrivalDistance;
    }
}
