using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisPhysicsController
    {
        private readonly TelekinesisTargetAdapter target;
        private readonly TelekinesisConfig config;
        private float effectiveMass;
        private float massRefresh;
        internal float HoldDistance { get; private set; }

        internal TelekinesisPhysicsController(Player player, TelekinesisTargetAdapter target, TelekinesisConfig config, float range)
        {
            this.target = target;
            this.config = config;
            var eye = player.GetEyePoint();
            var direction = player.GetLookDir().normalized;
            // Only the desired point is clamped. Even a large off-centre target moves
            // towards it gradually through bounded forces, never by snapping its transform.
            HoldDistance = TelekinesisBalance.HoldDistance(Vector3.Dot(target.Body.worldCenterOfMass - eye, direction),
                0, 0, config.MinimumHoldDistance.Value, range);
        }

        internal void Scroll(float steps, float range) => HoldDistance = TelekinesisBalance.HoldDistance(
            HoldDistance, steps, config.ScrollDistanceStep.Value, config.MinimumHoldDistance.Value, range);

        internal bool TryApply(Player player, float level, float deltaTime)
        {
            var direction = player.GetLookDir().normalized;
            if (direction.sqrMagnitude < 0.9f) return false;
            HoldDistance = TelekinesisBalance.HoldDistance(HoldDistance, 0, 0, config.MinimumHoldDistance.Value, config.Range(level));
            return TryApplyAt(player.GetEyePoint() + direction * HoldDistance, level, deltaTime);
        }

        internal bool TryApplyAt(Vector3 destination, float level, float deltaTime)
        {
            massRefresh -= deltaTime;
            if (massRefresh <= 0f)
            {
                effectiveMass = target.EffectiveMass(config.CargoMassMultiplier.Value, config.PassengerMassMultiplier.Value);
                massRefresh = 0.25f;
            }
            if (!TelekinesisBalance.Finite(effectiveMass) || effectiveMass <= 0) return false;
            var error = destination - target.Body.worldCenterOfMass;
            var velocity = target.Body.linearVelocity;
            if (!Finite(error) || !Finite(velocity)) return false;
            var skill = TelekinesisBalance.AtSkill(level, 1, config.ControlForceMultiplierAtSkill100.Value);
            var acceleration = TelekinesisPhysicsMath.Acceleration(error, velocity, effectiveMass, skill,
                config.MassReference.Value, config.MassInfluence.Value, config.BaseControlForce.Value,
                config.Damping.Value, config.MaximumMovementSpeed.Value, config.MaximumAcceleration.Value, deltaTime);
            if (!Finite(acceleration)) return false;
            target.ApplyAcceleration(acceleration, -Physics.gravity);
            return true;
        }

        private static bool Finite(Vector3 value) => TelekinesisBalance.Finite(value.x)
            && TelekinesisBalance.Finite(value.y) && TelekinesisBalance.Finite(value.z);
    }
}
