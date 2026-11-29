using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Pure geometry/input rules for the offensive-shift attack follow, kept separate
    // from the MonoBehaviour so the managed checks can exercise them without a player.
    internal static class OffensiveShiftFollowRules
    {
        // Keep the target comfortably inside reach rather than pinned to the exact
        // rear point: a moving target is pulled only once it drifts past this fraction.
        internal const float ComfortFactor = 0.7f;
        internal const float MinComfort = 0.6f;
        internal const float MaxSpeed = 6f;
        internal const float Gain = 10f;
        // Character.ApplyRootMotion scales the accumulated m_rootMotion by 55 before
        // applying it as a velocity, so a desired velocity is fed back divided by 55.
        internal const float RootMotionScale = 55f;

        // Horizontal velocity that pulls the player toward the target while it is out
        // of reach. Zero once the target is inside the comfort distance (or on top of us).
        internal static Vector3 PullVelocity(Vector3 playerPosition, Vector3 targetPosition, float attackRange)
        {
            var delta = targetPosition - playerPosition;
            delta.y = 0f;
            float distance = delta.magnitude;
            float comfort = Mathf.Max(attackRange * ComfortFactor, MinComfort);
            if (distance <= comfort || distance < 0.0001f) return Vector3.zero;
            float speed = Mathf.Min(MaxSpeed, (distance - comfort) * Gain);
            return delta * (speed / distance);
        }

        // Feed Character.AddRootMotion so the native fixed motion step applies the pull
        // horizontally while preserving the current vertical velocity (fall/jump), which
        // ApplyRootMotion would otherwise overwrite when root motion dominates.
        internal static Vector3 RootMotionDelta(Vector3 pullVelocity, float verticalVelocity)
            => new Vector3(pullVelocity.x / RootMotionScale, verticalVelocity / RootMotionScale, pullVelocity.z / RootMotionScale);

        // The player reclaiming control cancels the follow. Camera look is deliberately
        // not an interrupt: only movement/jump/dodge/block/stagger break the magnet.
        internal static bool InputInterrupted(Vector3 moveDir, bool jump, bool dodge, bool block, bool stagger)
            => moveDir.sqrMagnitude > 0.01f || jump || dodge || block || stagger;
    }
}
