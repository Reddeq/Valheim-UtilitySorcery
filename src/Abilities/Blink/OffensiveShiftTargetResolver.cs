using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class OffensiveShiftTargetResolver
    {
        private readonly OffensiveShiftConfig config;
        private readonly ModConfig balance;
        internal OffensiveShiftTargetResolver(OffensiveShiftConfig config, ModConfig balance)
        { this.config = config; this.balance = balance; }

        internal BlinkTargetResult Resolve(Player player, float range, bool allowAir, out Quaternion facing)
        {
            facing = default;
            if (!config.Enabled.Value || !config.TargetingEnabled.Value || !PlayerAuthority.IsLocalOwner(player)
                || !PlayerAuthority.IsWorldReady || !player.GetCollider()) return Failed();
            var camera = Utils.GetMainCamera();
            if (!camera || !GameCamera.instance) return Failed();
            var geometry = new BlinkDestinationValidator(player, balance.BlinkMaxSlope.Value);
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0));
            if (!FirstHit(geometry, ray.origin, ray.direction,
                    range + Vector3.Distance(ray.origin, player.transform.position), out var aimed)) return Failed();
            var target = TargetOf(aimed.collider);
            if (!Valid(target, player) || Vector3.Distance(player.transform.position, target.transform.position) > range) return Failed();
            var eyeRay = aimed.point - player.GetEyePoint();
            if (FirstHit(geometry, player.GetEyePoint(), eyeRay.normalized, eyeRay.magnitude + 0.01f, out var eyeHit)
                && TargetOf(eyeHit.collider) != target) return Failed();
            var targetCollider = target is Character character ? character.GetCollider() : target.GetComponent<Collider>();
            if (!targetCollider || !targetCollider.enabled) return Failed();
            var bounds = targetCollider.bounds;
            foreach (var collider in target.GetComponentsInChildren<Collider>())
                if (collider.enabled && (!collider.isTrigger || collider.GetComponentInParent<WeakSpot>()) && collider.gameObject.activeInHierarchy
                    && TargetOf(collider) == target) bounds.Encapsulate(collider.bounds);
            var forward = target.transform.forward;
            forward.y = 0;
            if (forward.sqrMagnitude < 0.0001f) return Failed();
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            var anchor = OffensiveShiftRules.BehindPoint(bounds.center, bounds.extents, forward,
                config.BehindDistance.Value, target.transform.position.y);
            // Exhaust the grounded pass before considering Air Shift. Every neighbour
            // stays behind the same rear boundary, never orbiting around the target.
            for (var pass = 0; pass < (allowAir ? 2 : 1); pass++)
            for (var row = 0; row < 2; row++)
            for (var side = 0; side < 5; side++)
            {
                var lateral = side == 0 ? 0 : ((side + 1) / 2) * 0.375f * (side % 2 == 1 ? 1 : -1);
                var candidate = anchor - forward * (row * 0.375f) + right * lateral;
                BlinkTargetResult result;
                if (pass == 0)
                {
                    if (!geometry.CastRay(candidate + Vector3.up, Vector3.down, 2, out var support)) continue;
                    result = geometry.Surface(support, range);
                    if (!result.Success || Mathf.Abs(result.Destination.y - target.transform.position.y) > 1) continue;
                }
                else result = geometry.Validate(candidate, range, BlinkDestinationType.Air);
                if (!result.Success || !OffensiveShiftRules.InRange(geometry.Origin, target.transform.position, result.Destination, range)
                    || !OffensiveShiftRules.BehindBoundary(result.Destination, bounds.center, bounds.extents, forward, config.BehindDistance.Value)
                    || !ClearPath(geometry, player, target, bounds.center, result.Destination)) continue;
                var look = target.transform.position - result.Destination;
                look.y = 0;
                if (look.sqrMagnitude < 0.0001f || !Valid(target, player)) continue;
                facing = Quaternion.LookRotation(look);
                return result;
            }
            return Failed();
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
        private static bool FirstHit(BlinkDestinationValidator geometry, Vector3 start, Vector3 direction, float range, out RaycastHit closest)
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
        private static bool ClearPath(BlinkDestinationValidator geometry, Player player, Component target, Vector3 targetCenter, Vector3 destination)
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
        private static BlinkTargetResult Failed() => BlinkTargetResult.Failed(BlinkFailure.NoSurface);
    }
}
