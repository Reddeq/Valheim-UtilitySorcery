using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicDeerDestination
    {
        private static readonly int GroundMask = LayerMask.GetMask("terrain", "static_solid", "piece");
        private static readonly Collider[] Overlaps = new Collider[32];
        internal static bool Find(Character deer, Vector3 origin, Vector3 threat, float range, out Vector3 destination,
            float fallbackRadius = 0.6f, float fallbackHeight = 1.8f)
        {
            destination = default;
            var away = origin - threat; away.y = 0;
            if (away.sqrMagnitude < 0.01f) away = deer ? deer.transform.forward : Vector3.forward;
            away.Normalize();
            var capsule = deer ? deer.GetCollider() : null;
            var scale = capsule ? capsule.transform.lossyScale : Vector3.one;
            var radiusScale = capsule && capsule.direction == 0 ? Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))
                : capsule && capsule.direction == 2 ? Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)) : Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var axisScale = capsule && capsule.direction == 0 ? Mathf.Abs(scale.x) : capsule && capsule.direction == 2 ? Mathf.Abs(scale.z) : Mathf.Abs(scale.y);
            var radius = capsule ? capsule.radius * radiusScale : fallbackRadius;
            var height = capsule ? capsule.height * axisScale : fallbackHeight;
            var axis = capsule ? capsule.transform.TransformDirection(capsule.direction == 0 ? Vector3.right : capsule.direction == 2 ? Vector3.forward : Vector3.up) : Vector3.up;
            var segment = Mathf.Max(0, height * 0.5f - radius);
            var offset = capsule ? capsule.transform.TransformPoint(capsule.center) - deer.transform.position : Vector3.up * (height * 0.5f);
            var skin = capsule ? Mathf.Max(capsule.contactOffset, Physics.defaultContactOffset) : 0.03f;
            var blockingMask = 0;
            if (capsule)
            {
                for (var layer = 0; layer < 32; layer++)
                    if (!Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, layer)) blockingMask |= 1 << layer;
            }
            else blockingMask = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "character", "character_net", "vehicle");
            for (var ring = 0; ring < 3; ring++)
            for (var i = 0; i < 12; i++)
            {
                var angle = i == 0 ? 0 : ((i + 1) / 2) * 30 * (i % 2 == 0 ? -1 : 1);
                var candidate = origin + Quaternion.Euler(0, angle, 0) * away * (range * (1f - ring * 0.25f));
                if (!Physics.Raycast(candidate + Vector3.up * 3, Vector3.down, out var hit, 7, GroundMask, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < 0.77f || hit.collider.GetComponentInParent<Character>() || hit.collider.GetComponentInParent<ItemDrop>()
                    || hit.rigidbody) continue;
                var center = hit.point + Vector3.up * (Mathf.Abs(Vector3.Dot(axis, Vector3.up)) * segment + (radius + skin) / hit.normal.y);
                candidate = center - offset;
                if (Vector3.Distance(origin, candidate) > range || Mathf.Abs(candidate.y - origin.y) > 3
                    || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(candidate)
                    || hit.point.y < Floating.GetLiquidLevel(hit.point, 1) + 0.3f) continue;
                var count = Physics.OverlapCapsuleNonAlloc(center + axis * segment, center - axis * segment,
                    radius, Overlaps, blockingMask, QueryTriggerInteraction.Ignore);
                if (count >= Overlaps.Length) continue;
                var blocked = false;
                for (var j = 0; j < count; j++)
                    if (Overlaps[j] && (!deer || !Overlaps[j].transform.IsChildOf(deer.transform))
                        && (!capsule || !Physics.GetIgnoreCollision(capsule, Overlaps[j]))) { blocked = true; break; }
                if (blocked) continue;
                destination = candidate; return true;
            }
            return false;
        }
    }
}
