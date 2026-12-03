using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Pure geometry rules for the offensive-shift attack follow, kept separate
    // from the MonoBehaviour so the managed checks can exercise them without a player.
    internal static class OffensiveShiftFollowRules
    {
        // Keep the target comfortably inside reach rather than pinned to the exact
        // rear point: a moving target is pulled only once it drifts past this fraction.
        internal const float ComfortFactor = 0.7f;
        internal const float SurfaceComfortFactor = 0.35f;
        internal const float MinComfort = 0.6f;
        internal const float MaxSpeed = 6f;
        internal const float Gain = 10f;
        internal const float MaxAcceleration = 25f;
        internal const float MaxExtraReach = 3f;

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

        // The native attack movement can zero rigidbody velocity each tick.
        // Keep the correction ramp independently of that native reset.
        internal static Vector3 RampSurfacePull(Vector3 previous, Vector3 center, Vector3 surface, float reach, float radius, float dt)
        {
            var delta = surface - center;
            delta.y = 0f;
            var distance = delta.magnitude;
            var comfort = Mathf.Max(radius + 0.12f, reach * SurfaceComfortFactor);
            var desired = distance > comfort && distance > 0.0001f
                ? delta * (Mathf.Min(MaxSpeed, (distance - comfort) * Gain) / distance) : Vector3.zero;
            if (desired.sqrMagnitude < 0.0001f) return Vector3.zero;
            // Never retain an old correction toward a target that has moved away.
            if (Vector3.Dot(previous, desired) < 0f) previous = Vector3.zero;
            return Vector3.MoveTowards(previous, desired, MaxAcceleration * Mathf.Max(0f, dt));
        }

        // Compose a ramped assist with native movement without adding the assist
        // repeatedly or writing any vertical velocity.
        internal static Vector3 ApplyRampedAssist(Vector3 current, Vector3 assist)
            => AssistedVelocity(current, assist, MaxSpeed / MaxAcceleration);

        // One bounded horizontal boost per physics step. Never modify vertical
        // motion, accumulate root motion, slow native movement or oppose knockback.
        internal static Vector3 AssistedVelocity(Vector3 current, Vector3 desired, float dt)
        {
            desired.y = 0f;
            float speed = Mathf.Min(MaxSpeed, desired.magnitude);
            if (speed < 0.0001f || dt <= 0f) return current;
            var direction = desired.normalized;
            var horizontal = new Vector3(current.x, 0f, current.z);
            float along = Vector3.Dot(horizontal, direction);
            if (along < -0.5f || along >= speed || horizontal.sqrMagnitude >= MaxSpeed * MaxSpeed) return current;
            float boost = Mathf.Min(speed - along, MaxAcceleration * dt);
            float perpendicularSquared = Mathf.Max(0f, horizontal.sqrMagnitude - along * along);
            float maxAlong = Mathf.Sqrt(Mathf.Max(0f, MaxSpeed * MaxSpeed - perpendicularSquared));
            boost = Mathf.Max(0f, Mathf.Min(boost, maxAlong - along));
            return current + direction * boost;
        }

        internal static bool WithinFollowReach(Vector3 player, Vector3 surface, float reach)
        {
            var delta = surface - player;
            delta.y = 0f;
            return delta.sqrMagnitude <= (reach + MaxExtraReach) * (reach + MaxExtraReach);
        }
    }

    internal struct OffensiveShiftFollowInput
    {
        private const float StickDeadZoneSquared = 0.01f;
        private const float StickChangeSquared = 0.04f;
        private int heldButtons;
        private Vector2 heldStick;

        internal OffensiveShiftFollowInput(int buttons, Vector2 stick)
        {
            heldButtons = buttons;
            heldStick = stick.sqrMagnitude > StickDeadZoneSquared ? stick : Vector2.zero;
        }

        internal bool Interrupted(int buttons, Vector2 stick)
        {
            bool pressed = (buttons & ~heldButtons) != 0;
            heldButtons = buttons;
            if (pressed) return true;

            if (stick.sqrMagnitude <= StickDeadZoneSquared)
            {
                heldStick = Vector2.zero;
                return false;
            }
            float heldMagnitude = heldStick.sqrMagnitude;
            if (heldMagnitude == 0f) return true;

            // Let a pre-held stick travel back toward neutral without counting the
            // release; pulling farther out or steering away starts fresh movement.
            float fraction = Mathf.Clamp01(Vector2.Dot(stick, heldStick) / heldMagnitude);
            return (stick - heldStick * fraction).sqrMagnitude > StickChangeSquared;
        }
    }
}
