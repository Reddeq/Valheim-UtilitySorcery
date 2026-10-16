using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    // Active defense searches a volume rather than demanding one exact landing.
    // Ordinary Shift and the working passive escape retain their existing policies.
    internal sealed class DefensiveShiftTargetResolver
    {
        internal bool TryResolve(Player player, Vector3 direction, float distance, float slope, out Vector3 destination)
        {
            destination = default;
            direction.y = 0;
            var capsule = player.GetCollider();
            if (direction.sqrMagnitude < 0.0001f || !capsule || !capsule.enabled) return false;
            direction.Normalize();
            var validator = new BlinkDestinationValidator(player, slope);
            var right = Vector3.Cross(Vector3.up, direction);
            var minimumDistance = Mathf.Max(0.35f, validator.Radius + validator.Skin);
            var samples = Mathf.CeilToInt(Mathf.Max(0, distance - minimumDistance) / 0.25f);
            // Search forward first, then up to one metre either side. A rejected
            // stone/slope/occupied landing does not abort the remaining candidates.
            for (var step = 0; step <= samples; step++)
            {
                var forward = Mathf.Max(minimumDistance, distance - step * 0.25f);
                for (var side = 0; side < 5; side++)
                {
                    var offset = side == 0 ? 0 : ((side + 1) / 2) * 0.5f * (side % 2 == 1 ? 1 : -1);
                    var candidate = validator.Origin + direction * forward + right * offset;
                    if ((candidate - validator.Origin).sqrMagnitude > distance * distance) continue;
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
                        || !ClearActivePath(validator, capsule, target.Destination, slope)) continue;
                    destination = target.Destination;
                    return true;
                }
            }
            return false;
        }

        private static bool ClearActivePath(BlinkDestinationValidator validator, CapsuleCollider capsule, Vector3 destination, float slope)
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

        private bool TryResolveExact(Player player, Vector3 direction, float distance, float slope, out Vector3 destination)
        {
            destination = default;
            direction.y = 0;
            if (direction.sqrMagnitude < 0.0001f || !player.GetCollider()) return false;
            direction.Normalize();
            var validator = new BlinkDestinationValidator(player, slope);
            var horizontal = distance;
            var target = default(BlinkTargetResult);
            // A short ground probe tolerates slopes/steps but never chooses a distant
            // floor beneath a cliff. Support and full destination clearance reuse Shift.
            for (var attempt = 0; attempt < 6; attempt++)
            {
                var candidate = validator.Origin + direction * horizontal;
                if (!validator.CastRay(candidate + Vector3.up, Vector3.down, 2f, out var support)) return false;
                target = validator.Surface(support, Mathf.Sqrt(distance * distance + 1f));
                if (!target.Success) return false;
                var height = target.Destination.y - validator.Origin.y;
                if (Mathf.Abs(height) > 1f || Mathf.Abs(height) >= distance) return false;
                var length = (target.Destination - validator.Origin).magnitude;
                if (length <= distance && length >= distance - 0.002f) break;
                // Ground slope consumes real travel distance; horizontal aim distance
                // alone must never permit an over-range defensive escape.
                horizontal = Mathf.Sqrt(distance * distance - height * height) - 0.0005f;
            }
            var finalDistance = (target.Destination - validator.Origin).magnitude;
            if (finalDistance > distance || finalDistance < distance - 0.002f) return false;
            var travel = target.Destination - validator.Origin;
            var center = validator.Origin + validator.CenterOffset;
            // Reduce by the real skin margin to avoid rejecting a capsule already
            // touching the floor. Keep the destination check at its full native radius.
            foreach (var hit in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                         center - Vector3.up * validator.HalfSegment, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!validator.IsSelf(hit.collider) && !Physics.GetIgnoreCollision(player.GetCollider(), hit.collider)) return false;
            destination = target.Destination;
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
            // Deterministic, bounded physics work only on an eligible incoming hit.
            for (var distanceIndex = 0; distanceIndex < 3; distanceIndex++)
            {
                var distance = Mathf.Lerp(max, min, distanceIndex * 0.5f);
                for (var i = 0; i < 8; i++)
                {
                    var angle = i == 0 ? 0 : ((i + 1) / 2) * 45 * (i % 2 == 1 ? 1 : -1);
                    if (TryResolveExact(player, Quaternion.AngleAxis(angle, Vector3.up) * away, distance, slope, out destination)) return true;
                }
            }
            destination = default;
            return false;
        }
    }
}
