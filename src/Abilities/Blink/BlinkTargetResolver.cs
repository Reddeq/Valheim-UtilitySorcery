using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class BlinkTargetResolver
    {
        private const int MaxSearchIntervals = 128;
        private readonly ModConfig config;
        public BlinkTargetResolver(ModConfig config) => this.config = config;

        public BlinkTargetResult Resolve(Player player, float range, bool allowAir)
        {
            // Reject remote/null calls before touching camera, colliders or physics.
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady)
                return BlinkTargetResult.Failed(BlinkFailure.InvalidPlayer);
            if (float.IsNaN(range) || float.IsInfinity(range) || range <= 0f
                || float.IsNaN(config.BlinkProbeDepth.Value) || float.IsNaN(config.BlinkMaxSlope.Value))
                return BlinkTargetResult.Failed(BlinkFailure.InvalidPlayer);
            var camera = Utils.GetMainCamera();
            var capsule = player.GetCollider();
            if (!camera || !GameCamera.instance) return BlinkTargetResult.Failed(BlinkFailure.NoCamera);
            if (!capsule || !capsule.enabled || capsule.direction != 1
                || Vector3.Dot(capsule.transform.up, Vector3.up) < 0.999f)
                return BlinkTargetResult.Failed(BlinkFailure.InvalidPlayer);
            var validator = new BlinkDestinationValidator(player, config.BlinkMaxSlope.Value);
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var eye = player.GetEyePoint();
            // Third-person camera distance is not part of Blink range. Start searching
            // at the eye's depth on the crosshair ray, with an eye-to-ray visibility guard.
            var near = Mathf.Max(0f, Vector3.Dot(eye - ray.origin, ray.direction));
            var anchor = ray.GetPoint(near);
            if (!validator.ClearLine(eye, anchor) || !validator.ClearLine(ray.origin, anchor))
                return BlinkTargetResult.Failed(BlinkFailure.BlockedPath);

            // Search a bounded envelope above the range sphere. Each final pivot is
            // independently checked against the exact sphere, including downhill landings.
            var envelope = range + config.BlinkProbeDepth.Value;
            var offset = ray.origin - validator.Origin;
            var b = Vector3.Dot(offset, ray.direction);
            var discriminant = b * b - (offset.sqrMagnitude - envelope * envelope);
            if (discriminant < 0f) return BlinkTargetResult.Failed(BlinkFailure.OutOfRange);
            var far = -b + Mathf.Sqrt(discriminant);
            var failure = BlinkFailure.NoSurface;
            if (validator.CastRay(anchor, ray.direction, Mathf.Max(0f, far - near), out var obstruction))
            {
                far = near + obstruction.distance - validator.Skin;
                failure = BlinkFailure.BlockedPath;
            }
            if (far <= near) return BlinkTargetResult.Failed(failure);
            var step = Mathf.Max(validator.Radius * 0.5f, (far - near) / MaxSearchIntervals);
            var count = Mathf.CeilToInt((far - near) / step);

            var originFeetHeight = validator.Origin.y + validator.CenterOffset.y
                - validator.HalfSegment - validator.Radius;
            // Complete the surface pass before air, but an upward Air Blink only
            // considers elevated supports. Same-level ground is not an ascent target.
            for (var i = 0; i <= count; ++i)
            {
                var candidate = ray.GetPoint(Mathf.Max(near, far - i * step));
                if (!validator.CastRay(candidate, Vector3.down, config.BlinkProbeDepth.Value, out var support))
                    continue;
                // Only the FIRST downward obstruction is considered; never probe through
                // an upper floor, creature, steep roof or other blocked support.
                if (!BlinkSurfacePolicy.IsSuitable(allowAir, ray.direction.y, originFeetHeight,
                        support.point.y, validator.Skin))
                    continue;
                var result = validator.Surface(support, range);
                if (result.Success) return result;
                failure = result.FailureReason;
            }
            if (!allowAir) return BlinkTargetResult.Failed(failure);
            for (var i = 0; i <= count; ++i)
            {
                var candidate = ray.GetPoint(Mathf.Max(near, far - i * step));
                // Place the real body center on the aim ray for an air destination.
                var result = validator.Validate(candidate - validator.CenterOffset, range, BlinkDestinationType.Air);
                if (result.Success) return result;
                failure = result.FailureReason;
            }
            return BlinkTargetResult.Failed(failure);
        }
    }
}
