using System;
using UnityEngine;
namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal static class CreatureShiftDestination
    {
        private static readonly int GroundMask = LayerMask.GetMask("terrain", "static_solid", "piece");
        private static readonly Collider[] Overlaps = new Collider[32];
        internal static bool FindAway(Character creature, Vector3 origin, Vector3 threat, float range, out Vector3 destination,
            float fallbackRadius = 0.6f, float fallbackHeight = 1.8f)
        {
            var away = origin - threat; away.y = 0;
            if (away.sqrMagnitude < 0.01f) away = creature ? creature.transform.forward : Vector3.forward;
            return FindDirectional(creature, origin, away, range, out destination, fallbackRadius, fallbackHeight);
        }

        // The dormant creature retains its old search behavior. Live creature modifiers
        // may impose additional direction and passage checks without cloning prefabs.
        internal static bool FindDirectional(Character creature, Vector3 origin, Vector3 direction, float range,
            out Vector3 destination, float fallbackRadius = 0.6f, float fallbackHeight = 1.8f,
            Func<Vector3, bool> accept = null, bool clearPath = false, bool exactDirection = false)
        {
            destination = default;
            direction.y = 0;
            if (direction.sqrMagnitude < 0.01f || float.IsNaN(direction.sqrMagnitude) || float.IsInfinity(direction.sqrMagnitude)
                || range <= 0 || float.IsNaN(range) || float.IsInfinity(range)) return false;
            direction.Normalize();
            var capsule = creature ? creature.GetCollider() : null;
            var scale = capsule ? capsule.transform.lossyScale : Vector3.one;
            var radiusScale = capsule && capsule.direction == 0 ? Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))
                : capsule && capsule.direction == 2 ? Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)) : Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var axisScale = capsule && capsule.direction == 0 ? Mathf.Abs(scale.x) : capsule && capsule.direction == 2 ? Mathf.Abs(scale.z) : Mathf.Abs(scale.y);
            var radius = capsule ? capsule.radius * radiusScale : fallbackRadius;
            var height = capsule ? capsule.height * axisScale : fallbackHeight;
            var axis = capsule ? capsule.transform.TransformDirection(capsule.direction == 0 ? Vector3.right : capsule.direction == 2 ? Vector3.forward : Vector3.up) : Vector3.up;
            var segment = Mathf.Max(0, height * 0.5f - radius);
            var offset = capsule ? capsule.transform.TransformPoint(capsule.center) - creature.transform.position : Vector3.up * (height * 0.5f);
            var skin = capsule ? Mathf.Max(capsule.contactOffset, Physics.defaultContactOffset) : 0.03f;
            var blockingMask = 0;
            if (capsule)
            {
                for (var layer = 0; layer < 32; layer++)
                    if (!Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, layer)) blockingMask |= 1 << layer;
            }
            else blockingMask = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "character", "character_net", "vehicle");
            if (clearPath) blockingMask |= LayerMask.GetMask("character", "character_net", "character_ghost");
            for (var ring = 0; ring < 3; ring++)
            for (var i = 0; i < (exactDirection ? 1 : 12); i++)
            {
                var angle = i == 0 ? 0 : ((i + 1) / 2) * 30 * (i % 2 == 0 ? -1 : 1);
                var candidate = origin + Quaternion.Euler(0, angle, 0) * direction * (range * (1f - ring * 0.25f));
                if (!Physics.Raycast(candidate + Vector3.up * 3, Vector3.down, out var hit, 7, GroundMask, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < 0.77f || hit.collider.GetComponentInParent<Character>() || hit.collider.GetComponentInParent<ItemDrop>()
                    || hit.rigidbody) continue;
                var center = hit.point + Vector3.up * (Mathf.Abs(Vector3.Dot(axis, Vector3.up)) * segment + (radius + skin) / hit.normal.y);
                candidate = center - offset;
                if (Vector3.Distance(origin, candidate) > range || Mathf.Abs(candidate.y - origin.y) > 3
                    || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(candidate)
                    || hit.point.y < Floating.GetLiquidLevel(hit.point, 1) + 0.3f) continue;
                if (accept != null && !accept(candidate)) continue;
                if (clearPath)
                {
                    var travel = candidate - origin;
                    var start = origin + offset;
                    // A point-sized ray misses narrow doorways and oversized mobs.
                    // Shrink by the contact skin so the creature's current floor
                    // contact does not block every otherwise valid shift.
                    var castRadius = Mathf.Max(0.01f, radius - skin);
                    if (Physics.CapsuleCast(start + axis * segment, start - axis * segment, castRadius,
                        travel.normalized, travel.magnitude, GroundMask | LayerMask.GetMask("Default", "vehicle"),
                        QueryTriggerInteraction.Ignore)) continue;
                }
                var count = Physics.OverlapCapsuleNonAlloc(center + axis * segment, center - axis * segment,
                    radius, Overlaps, blockingMask, QueryTriggerInteraction.Ignore);
                if (count >= Overlaps.Length) continue;
                var blocked = false;
                for (var j = 0; j < count; j++)
                    if (Overlaps[j] && (!creature || !Overlaps[j].transform.IsChildOf(creature.transform))
                        && (!capsule || !Physics.GetIgnoreCollision(capsule, Overlaps[j]))) { blocked = true; break; }
                if (blocked) continue;
                destination = candidate; return true;
            }
            return false;
        }
    }
}
