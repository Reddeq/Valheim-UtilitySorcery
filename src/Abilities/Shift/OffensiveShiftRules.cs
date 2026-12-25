using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class OffensiveShiftRules
    {
        internal static bool Melee(Attack.AttackType attack, global::Skills.SkillType skill)
        {
            if (attack != Attack.AttackType.Horizontal && attack != Attack.AttackType.Vertical && attack != Attack.AttackType.Area) return false;
            switch (skill)
            {
                case global::Skills.SkillType.Swords: case global::Skills.SkillType.Knives:
                case global::Skills.SkillType.Clubs: case global::Skills.SkillType.Polearms:
                case global::Skills.SkillType.Spears: case global::Skills.SkillType.Axes:
                case global::Skills.SkillType.Pickaxes: case global::Skills.SkillType.Unarmed: return true;
                default: return false;
            }
        }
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
        internal static bool SurfaceBoundary(Vector3 point, Vector3 surface, Vector3 inward, float gap) =>
            Vector3.Dot(point - surface, inward) <= -gap + 0.001f;

        internal static Vector3 HorizontalAim(Vector3 origin, Vector3 point)
        {
            var delta = point - origin;
            delta.y = 0f;
            return delta.sqrMagnitude < 0.0001f ? Vector3.zero : delta.normalized;
        }

        // Rear, rear diagonals, flanks, front diagonals, front.
        internal static float LandingAngle(int sector) =>
            sector == 0 ? 0 : ((sector + 1) / 2) * 45 * (sector % 2 == 1 ? 1 : -1);
        internal static bool InRange(Vector3 origin, Vector3 target, Vector3 destination, float range) =>
            (target - origin).sqrMagnitude <= range * range && (destination - origin).sqrMagnitude <= range * range;
    }
}
