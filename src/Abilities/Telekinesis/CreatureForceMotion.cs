using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Short-lived owner-only horizontal motion. Never changes the target's mass,
    // base AI, movement settings or health, and never teleports through obstacles.
    internal sealed class CreatureForceMotion : MonoBehaviour
    {
        private Character target;
        private Player caster;
        private Rigidbody body;
        private Vector3 direction;
        private float remaining, deadline;
        private bool pull;
        internal void Begin(Character target, Player caster, Rigidbody body, bool pull, float travel, Vector3 direction)
        {
            this.target = target; this.caster = caster; this.body = body;
            this.pull = pull; this.direction = direction; remaining = travel;
            deadline = Time.realtimeSinceStartup + 1.2f;
        }
        private void FixedUpdate()
        {
            var view = QuickThrowCombatTargeting.View(target);
            if (!target || !caster || !body || body.isKinematic || !view || !view.IsValid() || !view.IsOwner()
                || target.IsDead() || target.IsTamed() || caster.IsDead() || !BaseAI.IsEnemy(target, caster)
                || Time.realtimeSinceStartup >= deadline || remaining <= .01f
                || !TelekinesisNetworkManager.Current || !TelekinesisNetworkManager.Current.Config.Enabled.Value)
            { Destroy(this); return; }
            if (pull)
            {
                var delta = caster.transform.position - body.position; delta.y = 0;
                remaining = CreatureForceRules.PullTravel(delta.magnitude, remaining);
                if (remaining <= .01f || delta.sqrMagnitude < .001f) { Destroy(this); return; }
                direction = delta.normalized;
            }
            var step = Mathf.Min(remaining, CreatureForceRules.Speed * Time.fixedDeltaTime);
            if (body.SweepTest(direction, out var hit, step + .03f, QueryTriggerInteraction.Ignore))
                step = Mathf.Max(0, hit.distance - .03f);
            var start = body.position; var end = start + direction * step;
            var radius = target.GetCollider() ? target.GetCollider().bounds.extents.x : .3f;
            if (step <= .01f || !TelekinesisPermissions.Allowed(caster.GetPlayerID(), start, end, radius, true))
            { Destroy(this); return; }
            var velocity = body.linearVelocity; body.linearVelocity = new Vector3(0, velocity.y, 0);
            body.MovePosition(end);
            remaining -= step;
        }
    }
}
