using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    // Geometry is captured for one cast; never keep a collider across player lifetimes.
    internal sealed class BlinkDestinationValidator
    {
        private readonly Player player;
        private readonly CapsuleCollider capsule;
        public Vector3 Origin { get; }
        public Vector3 CenterOffset { get; }
        public float Radius { get; }
        public float HalfSegment { get; }
        public float Skin { get; }
        public int BlockingMask { get; }
        private readonly int supportMask;
        private readonly float minimumNormalY;

        public BlinkDestinationValidator(Player player, float maxSlope)
        {
            this.player = player;
            capsule = player.GetCollider();
            Origin = player.transform.position;
            var scale = capsule.transform.lossyScale;
            Radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            HalfSegment = Mathf.Max(0f, capsule.height * Mathf.Abs(scale.y) * 0.5f - Radius);
            CenterOffset = capsule.transform.TransformPoint(capsule.center) - Origin;
            // Unity's actual contact margin keeps the full capsule above the support plane.
            Skin = Mathf.Max(capsule.contactOffset, Physics.defaultContactOffset);
            minimumNormalY = Mathf.Cos(maxSlope * Mathf.Deg2Rad);
            supportMask = LayerMask.GetMask("terrain", "static_solid", "piece");
            // Follow the actual player's collision matrix, including other characters.
            for (var layer = 0; layer < 32; ++layer)
                if (!Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, layer))
                    BlockingMask |= 1 << layer;
        }

        public bool IsSelf(Collider other) => other == capsule || other.transform.IsChildOf(player.transform);

        public bool CastRay(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
        {
            closest = default;
            var found = false;
            foreach (var hit in Physics.RaycastAll(origin, direction, distance, BlockingMask, QueryTriggerInteraction.Ignore))
            {
                if (IsSelf(hit.collider)) continue;
                if (!found || hit.distance < closest.distance) { closest = hit; found = true; }
            }
            return found;
        }

        public bool ClearLine(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            return delta.sqrMagnitude == 0f || !CastRay(from, delta.normalized, delta.magnitude, out _);
        }

        public BlinkTargetResult Surface(RaycastHit hit, float range)
        {
            var support = hit.collider;
            if ((supportMask & (1 << support.gameObject.layer)) == 0
                || support.GetComponentInParent<Character>()
                || support.GetComponentInParent<ItemDrop>()
                || support.GetComponentInParent<Projectile>()
                || support.attachedRigidbody
                || hit.normal.y + 0.00001f < minimumNormalY) // Normal rounding at the exact slope limit.
                return BlinkTargetResult.Failed(BlinkFailure.InvalidSupport);

            // A sphere touching a sloped plane needs r / normal.y vertical separation.
            // Subtract the real capsule center/pivot offset; do not bury the feet in the floor.
            var destination = hit.point - CenterOffset;
            destination.y += HalfSegment + (Radius + Skin) / hit.normal.y;
            return Validate(destination, range, BlinkDestinationType.Surface);
        }

        public BlinkTargetResult Validate(Vector3 destination, float range, BlinkDestinationType type)
        {
            if ((destination - Origin).sqrMagnitude > range * range)
                return BlinkTargetResult.Failed(BlinkFailure.OutOfRange);
            // Reject effectively stationary casts, including the floor under the caster.
            if ((destination - Origin).sqrMagnitude < Radius * Radius)
                return BlinkTargetResult.Failed(BlinkFailure.NoClearance);
            if (!ZNetScene.instance || !ZNetScene.instance.IsAreaReady(destination))
                return BlinkTargetResult.Failed(BlinkFailure.AreaNotReady);
            var center = destination + CenterOffset;
            foreach (var other in Physics.OverlapCapsule(center + Vector3.up * HalfSegment,
                         center - Vector3.up * HalfSegment, Radius, BlockingMask, QueryTriggerInteraction.Ignore))
            {
                // Never ignore the supporting collider: its other faces may be a wall.
                if (!IsSelf(other) && !Physics.GetIgnoreCollision(capsule, other))
                    return BlinkTargetResult.Failed(BlinkFailure.NoClearance);
            }
            return BlinkTargetResult.Found(destination, type);
        }
    }
}
