using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class OffensiveShiftGeometry
    {
        internal static Collider[] Collect(Component target)
        {
            var result = new List<Collider>();
            var root = target is Character character ? character.GetCollider() : target.GetComponent<Collider>();
            if (root) result.Add(root);
            foreach (var collider in target.GetComponentsInChildren<Collider>())
            {
                if (collider == root || !Usable(collider)) continue;
                Component owner = collider.GetComponentInParent<Character>();
                if (!owner) owner = collider.GetComponentInParent<Trader>();
                if (owner == target) result.Add(collider);
            }
            return result.ToArray();
        }

        private static bool Usable(Collider collider) => collider && collider.enabled
            && collider.gameObject.activeInHierarchy
            && (!collider.isTrigger || collider.GetComponentInParent<WeakSpot>());

        // Start outside the projected compound bounds, then find the actual
        // physical surface along this sector. The AABB is only a ray origin;
        // it must not determine the final standoff on long diagonal bodies.
        internal static bool TrySurfaceAlong(Collider[] colliders, Vector3 start, Vector3 inward,
            float distance, out Vector3 surface)
        {
            surface = default;
            var best = float.PositiveInfinity;
            var ray = new Ray(start, inward);
            foreach (var collider in colliders)
            {
                if (!Usable(collider) || collider.isTrigger) continue;
                if (collider.Raycast(ray, out var hit, distance) && hit.distance < best)
                { best = hit.distance; surface = hit.point; }
            }
            return best < float.PositiveInfinity;
        }

        // Closest real attackable surface at the weapon's strike height,
        // including authored WeakSpot colliders, not the character pivot.
        internal static bool TryAttackPoint(Collider[] colliders, Vector3 origin, out Vector3 point)
        {
            point = default;
            var best = float.PositiveInfinity;
            foreach (var collider in colliders)
            {
                if (!Usable(collider)) continue;
                Vector3 candidate;
                if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                    || collider is MeshCollider mesh && mesh.convex)
                    candidate = collider.ClosestPoint(origin);
                else
                {
                    var delta = collider.bounds.center - origin;
                    if (delta.sqrMagnitude < 0.0001f || !collider.Raycast(
                        new Ray(origin, delta.normalized), out var hit, delta.magnitude + 0.05f)) continue;
                    candidate = hit.point;
                }
                var offset = candidate - origin;
                if (offset.x * offset.x + offset.z * offset.z < 0.0001f) continue;
                if (offset.sqrMagnitude < best) { best = offset.sqrMagnitude; point = candidate; }
            }
            return best < float.PositiveInfinity;
        }
    }
}
