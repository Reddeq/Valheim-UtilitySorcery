using System;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Stable flags belong to the individual creature's ZDO, not its prefab.
    [Flags]
    internal enum CreatureModifier { None = 0, Shifted = 1, Slowing = 2 }

    internal static class CreatureModifierRules
    {
        internal const float ShiftRange = 8f;
        internal const float Cooldown = 10f;
        internal const float RetryInterval = 1f;
        internal const CreatureModifier Known = CreatureModifier.Shifted | CreatureModifier.Slowing;
        internal static CreatureModifier Choose(int roll) => roll == 0 ? CreatureModifier.Shifted : CreatureModifier.Slowing;
        internal static bool IsModified(int flags) => (flags & (int)Known) != 0;
        // The registered ability palette is the single source of HUD colors.
        // If several modifiers are present, this explicit order is stable.
        internal static string PrimaryAbility(int flags) => Has(flags, CreatureModifier.Shifted) ? AbilityIds.Shift
            : Has(flags, CreatureModifier.Slowing) ? AbilityIds.Telekinesis : null;
        internal static bool Has(int flags, CreatureModifier modifier) => (flags & (int)modifier) != 0;
        internal static bool ValidSingle(CreatureModifier modifier) => modifier != CreatureModifier.None
            && (modifier & Known) == modifier && ((int)modifier & ((int)modifier - 1)) == 0;
        internal static int Set(int flags, CreatureModifier modifier, bool enabled) => !ValidSingle(modifier) ? flags
            : enabled ? flags | (int)modifier : flags & ~(int)modifier;
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal const float MinimumShiftTravel = 2f;
        internal static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        internal static float PlanarDistance(Vector3 a, Vector3 b)
        { var delta = a - b; delta.y = 0; return delta.magnitude; }
        internal static bool MatchesPathGoal(Vector3 cached, Vector3 requested) => Finite(cached) && Finite(requested)
            && (cached - requested).sqrMagnitude <= 1.5f * 1.5f;
        // Follow only the first remaining path segment. A nearby corner is
        // walked normally; never jump across it onto another segment or past
        // the stopping distance selected by the native AI.
        internal static bool RouteStep(Vector3 origin, Vector3 corner, Vector3 goal, bool finalCorner,
            float stopDistance, bool run, out Vector3 direction, out float travel)
        {
            direction = default; travel = 0;
            if (!Finite(origin) || !Finite(corner) || !Finite(goal) || !Finite(stopDistance)) return false;
            var delta = corner - origin; delta.y = 0;
            var distance = delta.magnitude;
            if (!Finite(distance) || distance < MinimumShiftTravel) return false;
            travel = Mathf.Min(ShiftRange, distance);
            if (finalCorner)
            {
                var goalDistance = PlanarDistance(origin, goal);
                if (!Finite(goalDistance)) return false;
                travel = Mathf.Min(travel, Mathf.Max(0, goalDistance - Mathf.Max(stopDistance, run ? 1f : .5f)));
            }
            if (!Finite(travel) || travel < MinimumShiftTravel) return false;
            direction = delta / distance; return true;
        }
        internal static bool OnRouteSegment(Vector3 origin, Vector3 corner, Vector3 candidate, float range)
        {
            if (!Finite(origin) || !Finite(corner) || !Finite(candidate)) return false;
            var distance = PlanarDistance(origin, corner); var travel = PlanarDistance(origin, candidate);
            if (!Finite(distance) || !Finite(travel) || !Finite(range) || distance < .001f || travel < MinimumShiftTravel
                || travel > range + .05f || travel > distance + .05f) return false;
            var expected = Vector3.Lerp(origin, corner, travel / distance);
            // Ground projection may adjust vertical position; don't jump onto a
            // different floor or drift sideways from the selected path segment.
            return PlanarDistance(expected, candidate) <= .1f && Mathf.Abs(expected.y - candidate.y) <= 1f;
        }
        internal static bool Ready(long previous, long now) => now > 0 && (previous <= 0
            || previous <= now && now - previous >= Cooldown * TimeSpan.TicksPerSecond);
        internal static bool Fresh(long previous, long now) => previous > 0 && previous <= now
            && now - previous <= 2 * TimeSpan.TicksPerSecond;
    }
}
