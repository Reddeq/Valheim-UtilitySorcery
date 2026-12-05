using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class SuspensionTargeting
    {
        private static readonly int Mask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Water");

        internal static bool Score(Player player, TelekinesisTargetAdapter target, float tolerance, out float angle, out float distance)
        {
            angle = distance = float.PositiveInfinity;
            var camera = Utils.GetMainCamera();
            if (!camera || !target.Body) return false;
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            foreach (var collider in target.ShapeColliders)
            {
                if (!collider || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy
                    || System.Array.IndexOf(target.Bodies, collider.attachedRigidbody) < 0
                    || !TelekinesisGeometry.SupportsClosest(collider)) continue;
                var projection = Vector3.Dot(collider.bounds.center - ray.origin, ray.direction);
                if (projection <= 0) continue;
                var point = collider.ClosestPoint(ray.GetPoint(projection));
                var offset = point - ray.origin;
                var score = Vector3.Angle(ray.direction, offset);
                if (score > tolerance || score > angle || score == angle && offset.magnitude >= distance) continue;
                if (!Visible(player, target, ray.origin, point)) continue;
                angle = score; distance = offset.magnitude;
            }
            return !float.IsPositiveInfinity(angle);
        }

        // The active lease identifies the target unambiguously, even when amplified
        // lift moves it away from the crosshair. Keep the obstruction check.
        internal static bool VisibleHeld(Player player, TelekinesisTargetAdapter target)
        {
            if (!target.Body) return false;
            var origin = player.GetEyePoint();
            foreach (var collider in target.ShapeColliders)
            {
                if (!collider || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy
                    || System.Array.IndexOf(target.Bodies, collider.attachedRigidbody) < 0
                    || !TelekinesisGeometry.SupportsClosest(collider)) continue;
                if (Visible(player, target, origin, collider.ClosestPoint(origin))) return true;
            }
            return false;
        }

        private static bool Visible(Player player, TelekinesisTargetAdapter target, Vector3 origin, Vector3 point)
        {
            var offset = point - origin;
            foreach (var hit in Physics.RaycastAll(origin, offset.normalized, Mathf.Max(0, offset.magnitude - 0.03f), Mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Player>() == player
                    || System.Array.IndexOf(target.Bodies, hit.rigidbody) >= 0) continue;
                return false;
            }
            return true;
        }
    }
}
