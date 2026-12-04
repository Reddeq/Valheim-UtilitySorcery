using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Pure presentation simulation. No world physics, Unity objects or frame allocations.
    internal sealed class TelekinesisTetherMotion
    {
        internal const int PointCount = 40;
        internal const float MaximumDistance = 80f;
        private readonly Vector3[] points = new Vector3[PointCount];
        private readonly Vector3[] velocity = new Vector3[PointCount];
        private bool initialized;

        internal bool Initialized => initialized;
        internal Vector3 Point(int i) => points[i];
        internal static bool Valid(Vector3 a, Vector3 b) =>
            Finite(a.x) && Finite(a.y) && Finite(a.z) && Finite(b.x) && Finite(b.y) && Finite(b.z)
            && (b - a).sqrMagnitude <= MaximumDistance * MaximumDistance;
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal void Reset() => initialized = false;
        internal void Step(Vector3 origin, Vector3 destination, float deltaTime)
        {
            if (!Valid(origin, destination)) { Reset(); return; }
            if (!initialized || (origin - points[0]).sqrMagnitude > 144f
                || (destination - points[PointCount - 1]).sqrMagnitude > 144f)
            {
                for (var i = 0; i < PointCount; i++)
                {
                    points[i] = Vector3.Lerp(origin, destination, i / (float)(PointCount - 1));
                    velocity[i] = Vector3.zero;
                }
                initialized = true;
                return;
            }
            // Bound hitch cost, substep springs at <= 1/120 s. Endpoint lag is
            // deliberately strongest in the middle; neighboring nodes smooth the curve.
            var dt = Finite(deltaTime) ? Math.Max(0f, Math.Min(0.1f, deltaTime)) : 0f;
            var steps = Math.Max(1, (int)Math.Ceiling(dt * 120f));
            var h = dt / steps;
            var oldOrigin = points[0]; var oldDestination = points[PointCount - 1];
            for (var step = 0; step < steps; step++)
            {
                var a = Vector3.Lerp(oldOrigin, origin, (step + 1f) / steps);
                var b = Vector3.Lerp(oldDestination, destination, (step + 1f) / steps);
                points[0] = a; points[PointCount - 1] = b;
                var maxLag = Math.Min(5f, 0.35f + (b - a).magnitude * 0.32f);
                for (var i = 1; i < PointCount - 1; i++)
                {
                    var t = i / (float)(PointCount - 1);
                    var center = Vector3.Lerp(a, b, t);
                    var envelope = (float)Math.Sin(Math.PI * t);
                    var stiffness = 22f + 150f * (1f - envelope);
                    var smooth = (points[i - 1] + points[i + 1]) * 0.5f - points[i];
                    velocity[i] += ((center - points[i]) * stiffness + smooth * 65f) * h;
                    velocity[i] *= (float)Math.Exp(-5.4f * h);
                }
                for (var i = 1; i < PointCount - 1; i++)
                {
                    var t = i / (float)(PointCount - 1);
                    var center = Vector3.Lerp(a, b, t);
                    points[i] += velocity[i] * h;
                    var offset = points[i] - center;
                    var limit = maxLag * (float)Math.Sin(Math.PI * t);
                    if (offset.sqrMagnitude > limit * limit)
                    {
                        points[i] = center + offset.normalized * limit;
                        // Discard outward velocity at the cosmetic safety bound.
                        var normal = offset.normalized;
                        velocity[i] -= normal * Math.Max(0f, Vector3.Dot(velocity[i], normal));
                    }
                }
            }
            points[0] = origin; points[PointCount - 1] = destination;
        }
    }
}
