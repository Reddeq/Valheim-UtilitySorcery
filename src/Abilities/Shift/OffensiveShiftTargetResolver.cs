using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class OffensiveShiftTargetResolver
    {
        private readonly OffensiveShiftConfig config;
        private readonly ModConfig balance;
        internal OffensiveShiftTargetResolver(OffensiveShiftConfig config, ModConfig balance)
        { this.config = config; this.balance = balance; }

        // A resolved rear teleport, including the target so the commit can auto-attack.
        internal struct Solution
        {
            internal bool Success;
            internal Vector3 Destination;
            internal Quaternion Facing;
            internal Component Target;
        }

        internal Solution ResolveAim(Player player, float range, bool allowAir)
        {
            var none = default(Solution);
            if (!config.Enabled.Value || !config.TargetingEnabled.Value || !PlayerAuthority.IsLocalOwner(player)
                || !PlayerAuthority.IsWorldReady || !player.GetCollider()) return none;
            var camera = Utils.GetMainCamera();
            if (!camera || !GameCamera.instance) return none;
            var geometry = new ShiftDestinationValidator(player, balance.ShiftMaxSlope.Value);
            if (!SelectTarget(geometry, player, camera, range, out var target)) return none;
            var targetCollider = target is Character character ? character.GetCollider() : target.GetComponent<Collider>();
            if (!targetCollider || !targetCollider.enabled) return none;
            var colliders = OffensiveShiftGeometry.Collect(target);
            var bounds = targetCollider.bounds;
            foreach (var collider in colliders)
                if (collider && collider.enabled && collider.gameObject.activeInHierarchy)
                    bounds.Encapsulate(collider.bounds);
            var forward = target.transform.forward;
            forward.y = 0;
            if (forward.sqrMagnitude < 0.0001f) return none;
            forward.Normalize();
            // Grounded rear points first, then diagonals, flanks and front.
            // Compact fallback gaps still require full native capsule clearance.
            var preferredGap = config.BehindDistance.Value;
            var compactGap = Mathf.Min(preferredGap, geometry.Radius + geometry.Skin);
            for (var pass = 0; pass < (allowAir ? 2 : 1); pass++)
            for (var sector = 0; sector < 8; sector++)
            for (var gapIndex = 0; gapIndex < (compactGap < preferredGap - 0.001f ? 2 : 1); gapIndex++)
            for (var row = 0; row < 2; row++)
            for (var side = 0; side < (sector == 0 ? 5 : 1); side++)
            {
                var gap = gapIndex == 0 ? preferredGap : compactGap;
                var facing = Quaternion.AngleAxis(OffensiveShiftRules.LandingAngle(sector), Vector3.up) * forward;
                var right = Vector3.Cross(Vector3.up, facing);
                var anchor = OffensiveShiftRules.BehindPoint(bounds.center, bounds.extents, facing,
                    gap, target.transform.position.y);
                var lateral = side == 0 ? 0 : ((side + 1) / 2) * 0.375f * (side % 2 == 1 ? 1 : -1);
                var candidate = anchor - facing * (row * 0.375f) + right * lateral;
                var surfaceRay = anchor + right * lateral + Vector3.up * geometry.CenterOffset.y;
                var rayDistance = 2 * OffensiveShiftRules.RearExtent(bounds.extents, facing) + gap * 2;
                var onSurface = OffensiveShiftGeometry.TrySurfaceAlong(colliders, surfaceRay, facing, rayDistance, out var surface);
                if (onSurface)
                {
                    // Radius/skin still bound physical separation. Full capsule
                    // validation below remains authoritative for irregular bodies.
                    gap = Mathf.Max(gap, geometry.Radius + geometry.Skin);
                    candidate = surface - facing * (gap + row * 0.375f);
                    candidate.y = target.transform.position.y;
                }
                ShiftTargetResult result;
                if (pass == 0)
                {
                    if (!geometry.CastRay(candidate + Vector3.up, Vector3.down, 2, out var support)) continue;
                    result = geometry.Surface(support, range);
                    if (!result.Success || Mathf.Abs(result.Destination.y - target.transform.position.y) > 1) continue;
                }
                else result = geometry.Validate(candidate, range, ShiftDestinationType.Air);
                if (!result.Success || !OffensiveShiftRules.InRange(geometry.Origin, target.transform.position, result.Destination, range)
                    || !(onSurface ? OffensiveShiftRules.SurfaceBoundary(result.Destination, surface, facing, gap)
                        : OffensiveShiftRules.BehindBoundary(result.Destination, bounds.center, bounds.extents, facing, gap))
                    || !ClearPath(geometry, player, target, bounds.center, result.Destination)) continue;
                var strikeOrigin = result.Destination + Vector3.up * geometry.CenterOffset.y;
                var look = OffensiveShiftGeometry.TryAttackPoint(colliders, strikeOrigin, out var point)
                    ? point - strikeOrigin : target.transform.position - result.Destination;
                look.y = 0;
                if (look.sqrMagnitude < 0.0001f || !Valid(target, player)) continue;
                return new Solution { Success = true, Destination = result.Destination, Facing = Quaternion.LookRotation(look), Target = target };
            }
            return none;
        }

        // Centre ray keeps priority. Only when it misses a valid target does the cone
        // fan search for the most-centred visible candidate, so assist never overrides
        // a deliberate crosshair placement and never reaches a clearly off-axis enemy.
        private bool SelectTarget(ShiftDestinationValidator geometry, Player player, Camera camera, float range, out Component target)
        {
            target = null;
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            var reach = range + Vector3.Distance(ray.origin, player.transform.position);
            if (FirstHit(geometry, ray.origin, ray.direction, reach, out var centre)
                && TryTarget(geometry, player, centre, range, out target)) return true;
            target = null;
            var assist = config.AimAssistAngle.Value;
            if (assist <= 0f) return false;
            var dir = ray.direction.normalized;
            var perp = Vector3.Cross(dir, Vector3.up);
            if (perp.sqrMagnitude < 0.001f) perp = Vector3.Cross(dir, Vector3.right);
            perp.Normalize();
            var perp2 = Vector3.Cross(dir, perp).normalized;
            Component best = null;
            var bestAngle = float.MaxValue;
            for (var i = 0; i < 8; i++)
            {
                var theta = i * (Mathf.PI * 2f / 8f);
                var axis = (perp * Mathf.Cos(theta) + perp2 * Mathf.Sin(theta)).normalized;
                var coneDir = Quaternion.AngleAxis(assist, axis) * dir;
                if (!FirstHit(geometry, ray.origin, coneDir, reach, out var hit)
                    || !TryTarget(geometry, player, hit, range, out var candidate)) continue;
                var deviation = Vector3.Angle(dir, (candidate.transform.position - ray.origin).normalized);
                if (deviation < bestAngle) { bestAngle = deviation; best = candidate; }
            }
            if (!best) return false;
            target = best;
            return true;
        }

        private bool TryTarget(ShiftDestinationValidator geometry, Player player, RaycastHit hit, float range, out Component target)
        {
            target = TargetOf(hit.collider);
            if (!Valid(target, player) || Vector3.Distance(player.transform.position, target.transform.position) > range) return false;
            var eyeRay = hit.point - player.GetEyePoint();
            if (FirstHit(geometry, player.GetEyePoint(), eyeRay.normalized, eyeRay.magnitude + 0.01f, out var eyeHit)
                && TargetOf(eyeHit.collider) != target) return false;
            return true;
        }

        private static Component TargetOf(Collider collider)
        {
            var character = collider.GetComponentInParent<Character>();
            // Native merchants (verified Haldor prefab) have Trader + ZNetView but
            // no Character. Recognise that specific native NPC type, never arbitrary
            // interactables/buildings with a collider.
            return character ? character : (Component)collider.GetComponentInParent<Trader>();
        }
        private static bool Valid(Component target, Player player)
        {
            if (!target || target == player || !(target is Behaviour behaviour) || !behaviour.isActiveAndEnabled
                || !target.gameObject.activeInHierarchy) return false;
            if (target is Character character && (character.IsDead() || character.GetHealth() <= 0 || character.IsTeleporting())) return false;
            var view = target.GetComponent<ZNetView>();
            // A target need not be locally owned and PvP is deliberately irrelevant.
            return view && view.IsValid();
        }
        private static bool FirstHit(ShiftDestinationValidator geometry, Vector3 start, Vector3 direction, float range, out RaycastHit closest)
        {
            closest = default; var found = false;
            foreach (var hit in Physics.RaycastAll(start, direction, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                if (geometry.IsSelf(hit.collider)) continue;
                // Limb hitboxes may be triggers, unlike the physical root capsule.
                // Admit actual WeakSpot hitboxes (and a merchant's root collider),
                // not arbitrary awareness/attack-range volumes around a creature.
                if (hit.collider.isTrigger && !hit.collider.GetComponentInParent<WeakSpot>())
                {
                    var owner = TargetOf(hit.collider);
                    if (!(owner is Character body && hit.collider == body.GetCollider())
                        && !(owner is Trader trader && hit.collider == trader.GetComponent<Collider>())) continue;
                }
                if (!found || hit.distance < closest.distance) { found = true; closest = hit; }
            }
            return found;
        }
        private static bool ClearPath(ShiftDestinationValidator geometry, Player player, Component target, Vector3 targetCenter, Vector3 destination)
        {
            // A teleport can cross the target's own body. It cannot cross a wall
            // hidden behind that body. RaycastAll must inspect hits beyond the target.
            var from = player.GetEyePoint();
            var to = destination + Vector3.up * (from.y - geometry.Origin.y);
            var delta = to - from;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, geometry.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!geometry.IsSelf(hit.collider) && TargetOf(hit.collider) != target) return false;
            var exit = destination + Vector3.up * geometry.CenterOffset.y;
            var towardTarget = targetCenter - exit;
            foreach (var hit in Physics.RaycastAll(exit, towardTarget.normalized, towardTarget.magnitude,
                         geometry.BlockingMask, QueryTriggerInteraction.Ignore))
                if (!geometry.IsSelf(hit.collider) && TargetOf(hit.collider) != target) return false;
            return true;
        }
    }
}
