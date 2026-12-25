using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Active defense searches a volume rather than demanding one exact landing.
    // Ordinary Shift retains its existing policy; passive escape uses a full path sweep.
    internal sealed class DefensiveShiftTargetResolver
    {
        internal string LastFailure { get; private set; }
        internal bool CanFlashInPlace { get; private set; }

        internal bool TryResolve(Player player, Vector3 direction, float distance, float slope, out Vector3 destination)
            => TryResolveVolume(player, direction, distance, slope, false, out destination);

        private bool TryResolveVolume(Player player, Vector3 direction, float distance, float slope, bool passive, out Vector3 destination)
        {
            destination = default;
            CanFlashInPlace = false;
            LastFailure = "invalid direction, range or collider";
            direction.y = 0;
            var capsule = player.GetCollider();
            if (!capsule || !capsule.enabled || !DefensiveShiftRules.ValidActiveRange(distance)
                || float.IsNaN(slope) || float.IsInfinity(slope)
                || float.IsNaN(direction.sqrMagnitude) || float.IsInfinity(direction.sqrMagnitude)) return false;
            // Both defensive variants can phase in place after a valid search
            // fails. Invalid range, slope or collider still rejects activation.
            CanFlashInPlace = true;
            if (direction.sqrMagnitude < 0.0001f) return false;
            direction.Normalize();
            var validator = new ShiftDestinationValidator(player, slope);
            var minimumDistance = DefensiveShiftRules.MinimumEscapeDistance;
            LastFailure = "range below minimum escape distance";
            if (distance < minimumDistance) return false;
            const float searchStep = DefensiveShiftRules.SearchStep;
            var samples = Mathf.CeilToInt((distance - minimumDistance) / searchStep);
            int noSurface = 0, badSupport = 0, noClearance = 0, outOfRange = 0, area = 0, blocked = 0;
            string supportDetails = "none", obstacle = "none";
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
                            DefensiveShiftRules.ActiveHeightTolerance * 2 + validator.Skin * 4, out var support))
                    { noSurface++; continue; }
                    supportDetails = support.collider.name + "/" + LayerMask.LayerToName(support.collider.gameObject.layer);
                    // Full native capsule clearance is mandatory at the destination,
                    // even though the body does not physically traverse the path.
                    var target = validator.Surface(support, distance, minimumDistance);
                    if (!target.Success)
                    {
                        switch (target.FailureReason)
                        {
                            case ShiftFailure.InvalidSupport: badSupport++; break;
                            case ShiftFailure.NoClearance: noClearance++; break;
                            case ShiftFailure.AreaNotReady: area++; break;
                            default: outOfRange++; break;
                        }
                        continue;
                    }
                    var travel = target.Destination - validator.Origin;
                    if (!DefensiveShiftRules.ActiveDestinationAllowed(travel.sqrMagnitude, travel.y, minimumDistance, distance)
                        || !DefensiveShiftRules.HorizontalEscapeAllowed(travel.x * travel.x + travel.z * travel.z))
                    { outOfRange++; continue; }
                    if (!(passive ? ClearPassivePath(validator, capsule, target.Destination, slope, out obstacle)
                            : ClearActivePath(validator, capsule, target.Destination, slope, out obstacle)))
                    { blocked++; continue; }
                    destination = target.Destination;
                    LastFailure = null;
                    return true;
                }
            }
            LastFailure = $"no surface={noSurface}, invalid support={badSupport}, clearance={noClearance}, range/height={outOfRange}, area={area}, blocked path={blocked}, last support={supportDetails}, last obstacle={obstacle}";
            return false;
        }

        private static bool ClearActivePath(ShiftDestinationValidator validator, CapsuleCollider capsule, Vector3 destination, float slope, out string obstacle)
        {
            obstacle = "none";
            var center = validator.Origin + validator.CenterOffset;
            var feet = center.y - validator.HalfSegment - validator.Radius;
            var top = center + Vector3.up * validator.HalfSegment;
            var bottom = top;
            bottom.y = Mathf.Min(top.y, feet + DefensiveShiftRules.ActiveHeightTolerance + validator.Radius);
            var travel = destination - validator.Origin;
            // Sweep only above the one-metre terrain allowance. A whole-player
            // sweep turns a teleport into a dash and rejects every small rock or
            // mound. Walls/doors reaching this upper volume still block passage.
            var minimumNormalY = Mathf.Cos(slope * Mathf.Deg2Rad);
            foreach (var hit in Physics.CapsuleCastAll(top, bottom, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (BlocksSweep(validator, capsule, hit, travel, minimumNormalY))
                { obstacle = Describe(hit); return false; }
            // A low constructed wall/fence is still a barrier. Only natural lower
            // terrain/rocks receive the tolerance; walkable faces of building floors
            // are not treated as walls merely because the source touches the floor.
            foreach (var hit in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                         center - Vector3.up * validator.HalfSegment, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (BlocksSweep(validator, capsule, hit, travel, minimumNormalY)
                    && (hit.collider.GetComponentInParent<Piece>() || hit.collider.GetComponentInParent<Door>()))
                { obstacle = Describe(hit); return false; }
            return true;
        }

        private static bool ClearPassivePath(ShiftDestinationValidator validator, CapsuleCollider capsule, Vector3 destination, float slope, out string obstacle)
        {
            obstacle = "none";
            var center = validator.Origin + validator.CenterOffset;
            var travel = destination - validator.Origin;
            var minimumNormalY = Mathf.Cos(slope * Mathf.Deg2Rad);
            foreach (var hit in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                         center - Vector3.up * validator.HalfSegment, Mathf.Max(0.01f, validator.Radius - validator.Skin),
                         travel.normalized, travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                if (BlocksSweep(validator, capsule, hit, travel, minimumNormalY))
                { obstacle = Describe(hit); return false; }
            return true;
        }

        private static string Describe(RaycastHit hit) =>
            hit.collider.name + "/" + LayerMask.LayerToName(hit.collider.gameObject.layer) + $" at {hit.distance:F3}m";

        private static bool BlocksSweep(ShiftDestinationValidator validator, CapsuleCollider capsule,
            RaycastHit hit, Vector3 travel, float minimumNormalY)
        {
            if (validator.IsSelf(hit.collider) || Physics.GetIgnoreCollision(capsule, hit.collider)) return false;
            if (hit.distance > 0.001f)
                return hit.normal.y < minimumNormalY && Vector3.Dot(hit.normal, travel.normalized) < -0.001f;
            // Initial contacts can be reported with a fabricated normal opposite
            // the cast. Use actual penetration and reject movement deeper into
            // a wall; allow shallow floor/wall contact when moving clear of it.
            if (Physics.ComputePenetration(capsule, capsule.transform.position, capsule.transform.rotation,
                    hit.collider, hit.collider.transform.position, hit.collider.transform.rotation,
                    out var separation, out var depth))
            {
                if (depth > 0.08f || Vector3.Dot(separation, travel.normalized) < -0.001f) return true;
                // The first cast may report only the touching face of a compound
                // room mesh. Recast from the separated pose, so another face
                // farther along the same collider cannot be skipped.
                var center = validator.Origin + validator.CenterOffset + separation * (depth + validator.Skin);
                foreach (var next in Physics.CapsuleCastAll(center + Vector3.up * validator.HalfSegment,
                             center - Vector3.up * validator.HalfSegment,
                             Mathf.Max(0.01f, validator.Radius - validator.Skin), travel.normalized,
                             travel.magnitude, validator.BlockingMask, QueryTriggerInteraction.Ignore))
                    if (!validator.IsSelf(next.collider) && !Physics.GetIgnoreCollision(capsule, next.collider)
                        && next.collider == hit.collider && (next.distance <= 0.001f
                            || next.normal.y < minimumNormalY && Vector3.Dot(next.normal, travel.normalized) < -0.001f))
                        return true;
                return false;
            }
            // No reliable separation for a zero-distance hit: keep the
            // conservative result instead of ignoring an entire room collider.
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
