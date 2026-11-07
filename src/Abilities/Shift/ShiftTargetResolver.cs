using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class ShiftTargetResolver
    {
        private const int MaxSearchIntervals = 128;
        private readonly ModConfig config;
        public ShiftTargetResolver(ModConfig config) => this.config = config;

        internal ShiftTargetResult ResolveVertical(Player player, float height)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || float.IsNaN(height) || float.IsInfinity(height) || height <= 0
                || float.IsNaN(config.ShiftMaxSlope.Value))
                return ShiftTargetResult.Failed(ShiftFailure.InvalidPlayer);
            var capsule = player.GetCollider();
            if (!capsule || !capsule.enabled || capsule.direction != 1
                || Vector3.Dot(capsule.transform.up, Vector3.up) < 0.999f)
                return ShiftTargetResult.Failed(ShiftFailure.InvalidPlayer);
            var validator = new ShiftDestinationValidator(player, config.ShiftMaxSlope.Value);
            var safeHeight = VerticalShiftRules.SafeHeight(height, validator.UpwardObstruction(height), validator.Skin, validator.Radius);
            if (safeHeight <= 0) return ShiftTargetResult.Failed(ShiftFailure.BlockedPath);
            var destination = validator.Origin + Vector3.up * safeHeight;
            // The loaded Dreams interiors are high above the world; allow the
            // float rounding of their pivot coordinates in the range check.
            return validator.Validate(destination, height + validator.Skin, ShiftDestinationType.Air);
        }

        public ShiftTargetResult Resolve(Player player, float range, bool allowAir)
        {
            // Reject remote/null calls before touching camera, colliders or physics.
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady)
                return ShiftTargetResult.Failed(ShiftFailure.InvalidPlayer);
            if (float.IsNaN(range) || float.IsInfinity(range) || range <= 0f
                || float.IsNaN(config.ShiftProbeDepth.Value) || float.IsNaN(config.ShiftMaxSlope.Value))
                return ShiftTargetResult.Failed(ShiftFailure.InvalidPlayer);
            var camera = Utils.GetMainCamera();
            var capsule = player.GetCollider();
            if (!camera || !GameCamera.instance) return ShiftTargetResult.Failed(ShiftFailure.NoCamera);
            if (!capsule || !capsule.enabled || capsule.direction != 1
                || Vector3.Dot(capsule.transform.up, Vector3.up) < 0.999f)
                return ShiftTargetResult.Failed(ShiftFailure.InvalidPlayer);
            var validator = new ShiftDestinationValidator(player, config.ShiftMaxSlope.Value);
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var eye = player.GetEyePoint();
            // Third-person camera distance is not part of Shift range. Start searching
            // at the eye's depth on the crosshair ray, with an eye-to-ray visibility guard.
            var near = Mathf.Max(0f, Vector3.Dot(eye - ray.origin, ray.direction));
            var anchor = ray.GetPoint(near);
            if (!validator.ClearLine(eye, anchor) || !validator.ClearLine(ray.origin, anchor))
                return ShiftTargetResult.Failed(ShiftFailure.BlockedPath);

            // Search a bounded envelope above the range sphere. Each final pivot is
            // independently checked against the exact sphere, including downhill landings.
            var envelope = range + config.ShiftProbeDepth.Value;
            var offset = ray.origin - validator.Origin;
            var b = Vector3.Dot(offset, ray.direction);
            var discriminant = b * b - (offset.sqrMagnitude - envelope * envelope);
            if (discriminant < 0f) return ShiftTargetResult.Failed(ShiftFailure.OutOfRange);
            var far = -b + Mathf.Sqrt(discriminant);
            var failure = ShiftFailure.NoSurface;
            if (validator.CastRay(anchor, ray.direction, Mathf.Max(0f, far - near), out var obstruction))
            {
                far = near + obstruction.distance - validator.Skin;
                failure = ShiftFailure.BlockedPath;
            }
            if (far <= near) return ShiftTargetResult.Failed(failure);
            var step = Mathf.Max(validator.Radius * 0.5f, (far - near) / MaxSearchIntervals);
            var count = Mathf.CeilToInt((far - near) / step);

            var originFeetHeight = validator.Origin.y + validator.CenterOffset.y
                - validator.HalfSegment - validator.Radius;
            // Complete the surface pass before air, but an upward Air Shift only
            // considers elevated supports. Same-level ground is not an ascent target.
            for (var i = 0; i <= count; ++i)
            {
                var candidate = ray.GetPoint(Mathf.Max(near, far - i * step));
                if (!validator.CastRay(candidate, Vector3.down, config.ShiftProbeDepth.Value, out var support))
                    continue;
                // Only the FIRST downward obstruction is considered; never probe through
                // an upper floor, creature, steep roof or other blocked support.
                if (!ShiftSurfacePolicy.IsSuitable(allowAir, ray.direction.y, originFeetHeight,
                        support.point.y, validator.Skin))
                    continue;
                var result = validator.Surface(support, range);
                if (result.Success) return result;
                failure = result.FailureReason;
            }
            if (!allowAir) return ShiftTargetResult.Failed(failure);
            for (var i = 0; i <= count; ++i)
            {
                var candidate = ray.GetPoint(Mathf.Max(near, far - i * step));
                // Place the real body center on the aim ray for an air destination.
                var result = validator.Validate(candidate - validator.CenterOffset, range, ShiftDestinationType.Air);
                if (result.Success) return result;
                failure = result.FailureReason;
            }
            return ShiftTargetResult.Failed(failure);
        }
    }
}
