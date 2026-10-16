using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisTargeting
    {
        // Water has a non-trigger surface collider. Like vanilla interaction targeting,
        // ignore its layer so submerged bodies remain selectable from above the surface.
        private static readonly int TargetMask = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Water");

        internal static AbilityResult Resolve(Player player, float range, out TelekinesisTargetAdapter target)
        {
            target = null;
            var camera = Utils.GetMainCamera();
            if (!camera) return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            // A single cast retains the first solid obstacle: never select a body through a wall.
            // Extra reach is diagnostic only; actual range is measured from the player's closest collider point.
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            var hits = Physics.RaycastAll(ray.origin, ray.direction,
                range + Vector3.Distance(camera.transform.position, player.GetEyePoint()) + 20f,
                TargetMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider.GetComponentInParent<Player>() == player) continue;
                if (!hit.rigidbody || hit.collider.GetComponentInParent<Character>()) break;
                target = TelekinesisTargets.Resolve(hit.rigidbody);
                if (target == null) return AbilityResult.Failed(AbilityFailure.InvalidTarget, TelekinesisIds.Unsupported);
                if (TelekinesisImpactHandler.Find(target.Body) || target.View && target.View.IsValid()
                    && TelekinesisNetworkManager.Locked(target.View.GetZDO().m_uid) != null)
                    return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.ProjectileBusy);
                if (target.DistanceTo(player.transform.position) > range)
                    return AbilityResult.Failed(AbilityFailure.InvalidTarget, TelekinesisIds.TooFar);
                if (!target.CanRequest(player))
                    return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.NoControl);
                if (!TelekinesisPermissions.Allowed(player.GetPlayerID(), target.Body.position, target.Body.position,
                    TelekinesisNetworkObject.Radius(target.Body.gameObject)))
                    return AbilityResult.Failed(AbilityFailure.Rejected, TelekinesisIds.WardDenied);
                return AbilityResult.Succeeded();
            }
            return AbilityResult.Failed(AbilityFailure.InvalidTarget, TelekinesisIds.NoTarget);
        }
    }
}
