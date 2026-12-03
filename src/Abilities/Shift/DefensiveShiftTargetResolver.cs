using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Active defense searches a volume rather than demanding one exact landing.
    // Ordinary Shift retains its existing policy; passive escape uses a full path sweep.
    internal sealed class DefensiveShiftTargetResolver
    {
        internal bool TryResolve(Player player, Vector3 direction, float distance, float slope, out Vector3 destination)
            => TryResolveVolume(player, direction, distance, slope, false, out destination);

        private bool TryResolveVolume(Player player, Vector3 direction, float distance, float slope, bool passive, out Vector3 destination)
        {
            destination = default;
            direction.y = 0;
            var capsule = player.GetCollider();
            if (direction.sqrMagnitude < 0.0001f || !capsule || !capsule.enabled) return false;
            direction.Normalize();
            var validator = new ShiftDestinationValidator(player, slope);
            var minimumDistance = Mathf.Max(0.35f, validator.Radius);
            if (distance < minimumDistance) return false;
            const float searchStep = DefensiveShiftRules.SearchStep;
            var samples = Mathf.CeilToInt((distance - minimumDistance) / searchStep);
            // Longest safe escape first; angular alternatives help in confined rooms.
            for (var step = 0; step <= samples; step++)
            {
                var length = Mathf.Max(minimumDistance, distance - step * searchStep);
                for (var side = 0; side < (passive ? 8 : 9); side++)
                {
                    var angle = DefensiveShiftRules.SearchAngle(side, passive);
                    if (!passive && Mathf.Abs(Mathf.Sin(angle * Mathf.Deg2Rad) * length) > 1f) continue;
                    var candidate = validator.Origin + Quaternion.AngleAxis(angle, Vector3.up) * direction * length;
                    // Probe the full +/-1 m height envelope, measured at the player's
                    // feet rather than assuming a particular collider/pivot offset.
                    var feetOffset = validator.CenterOffset.y - validator.HalfSegment - validator.Radius;
                    var probe = candidate + Vector3.up * (feetOffset + DefensiveShiftRules.ActiveHeightTolerance + validator.Skin * 2);
                    if (!validator.CastRay(probe, Vector3.down,
                            DefensiveShiftRules.ActiveHeightTolerance * 2 + validator.Skin * 4, out var support)) continue;
                    // Full native capsule clearance is mandatory at the destination,
                    // even though the body does not physically traverse the path.
                    var target = validator.Surface(support, distance);
                    if (!target.Success) continue;
                    var travel = target.Destination - validator.Origin;
                    if (!DefensiveShiftRules.ActiveDestinationAllowed(travel.sqrMagnitude, travel.y, minimumDistance, distance)
                        || !(passive ? ClearPassivePath(validator, capsule, target.Destination, slope)
                            : ClearActivePath(validator, capsule, target.Destination, slope))) continue;
                    destination = target.Destination;
                    return true;
                }
            }
            return false;
        }

        private static bool ClearActivePath(ShiftDestinationValidator validator, CapsuleCollider capsule, Vector3 destination, float slope)
        {
            var center = validator.Origin + validator.CenterOffset;
            var feet = center.y - validator.HalfSegment - validator.Radius;
            var top = center + Vector3.up * validator.HalfSegment;
            var bottom = top;
            bottom.y = Mathf.Min(top.y, feet + DefensiveShiftRules.ActiveHeightTolerance + validator.Radius);
            var travel = destination - validator.Origin;
            // Sweep only above the one-metre terrain allowance. A whole-player
            // sweep turns a teleport into a dash and rejects every small rock or
            // mound. Walls/doors reaching this upper volume still block passage.
            foreach (var hit in Physics.CapsuleCastAll(top, bottom, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!validator.IsSelf(hit.collider) && !Physics.GetIgnoreCollision(capsule, hit.collider)) return false;
            // A low constructed wall/fence is still a barrier. Only natural lower
            // terrain/rocks receive the tolerance; walkable faces of building floors
            // are not treated as walls merely because the source touches the floor.
            var minimumNormalY = Mathf.Cos(slope * Mathf.Deg2Rad);
            foreach (var hit in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                         center - Vector3.up * validator.HalfSegment, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!validator.IsSelf(hit.collider) && !Physics.GetIgnoreCollision(capsule, hit.collider)
                    && hit.collider.GetComponentInParent<Piece>() && hit.normal.y < minimumNormalY) return false;
            return true;
        }

        private static bool ClearPassivePath(ShiftDestinationValidator validator, CapsuleCollider capsule, Vector3 destination, float slope)
        {
            var center = validator.Origin + validator.CenterOffset;
            var travel = destination - validator.Origin;
            var minimumNormalY = Mathf.Cos(slope * Mathf.Deg2Rad);
            foreach (var hit in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                         center - Vector3.up * validator.HalfSegment, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!validator.IsSelf(hit.collider) && !Physics.GetIgnoreCollision(capsule, hit.collider)
                    && hit.normal.y < minimumNormalY) return false;
            return true;
        }

        internal bool TryEscape(Player player, HitData hit, DefensiveShiftConfig config, float slope, out Vector3 destination)
        {
            var attacker = hit.GetAttacker();
            var away = attacker ? player.transform.position - attacker.transform.position : hit.m_dir;
            away.y = 0;
            if (away.sqrMagnitude < 0.0001f) away = -player.transform.forward;
            away.Normalize();
            var min = config.PassiveDefensiveShiftMinDistance.Value;
            var max = Mathf.Max(min, config.PassiveDefensiveShiftMaxDistance.Value);
            // The configured minimum is preferred, but confinement can require
            // a shorter safe escape. The maximum remains a hard limit.
            return TryResolveVolume(player, away, max, slope, true, out destination);
        }
    }
}
