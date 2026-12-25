using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisPhysicsController
    {
        private readonly TelekinesisTargetAdapter target;
        private readonly TelekinesisConfig config;
        private float effectiveMass;
        private float massRefresh;
        private readonly float initialHeight, initialPitch, captureDistance, maximumGain, fullGainDegrees;
        private Vector3 heading;
        internal float HoldDistance { get; private set; }

        internal TelekinesisPhysicsController(Player player, TelekinesisTargetAdapter target, TelekinesisConfig config, float range)
        {
            this.target = target;
            this.config = config;
            var eye = player.GetEyePoint();
            var direction = player.GetLookDir().normalized;
            var offset = target.Body.worldCenterOfMass - eye;
            initialHeight = offset.y;
            initialPitch = Pitch(direction);
            heading = Horizontal(direction);
            if (heading.sqrMagnitude < 0.0001f) heading = Horizontal(player.transform.forward);
            if (heading.sqrMagnitude < 0.0001f) heading = Vector3.forward;
            HoldDistance = TelekinesisBalance.HoldDistance(Horizontal(offset).magnitude,
                0, 0, config.MinimumHoldDistance.Value, range);
            heading = heading.normalized;
            captureDistance = HoldDistance;
            maximumGain = config.VerticalHoldMaximumGain.Value;
            fullGainDegrees = config.VerticalHoldFullGainDegrees.Value;
        }

        internal void Scroll(float steps, float range) => HoldDistance = TelekinesisBalance.HoldDistance(
            HoldDistance, steps, config.ScrollDistanceStep.Value, config.MinimumHoldDistance.Value, range);

        private static Vector3 Horizontal(Vector3 value) => new Vector3(value.x, 0f, value.z);

        private static float Pitch(Vector3 direction) =>
            Mathf.Atan2(direction.y, Horizontal(direction).magnitude) * Mathf.Rad2Deg;

        internal bool TryGetDestination(Player player, int level, out Vector3 destination)
        {
            destination = Vector3.zero;
            var direction = player.GetLookDir().normalized;
            if (!Finite(direction) || direction.sqrMagnitude < 0.9f) return false;
            var horizontal = Horizontal(direction);
            // Keep the last valid heading when looking straight up or down.
            if (horizontal.sqrMagnitude >= 0.0001f) heading = horizontal.normalized;
            else heading = heading.normalized;
            var range = config.Range(level);
            HoldDistance = TelekinesisBalance.HoldDistance(HoldDistance, 0, 0, config.MinimumHoldDistance.Value, range);
            var height = TelekinesisBalance.RelativeHoldHeight(initialHeight, captureDistance,
                Pitch(direction) - initialPitch, maximumGain, fullGainDegrees);
            var desired = player.GetEyePoint() + heading * HoldDistance + Vector3.up * height;
            // Keep the commanded centre inside the existing three-dimensional caster range.
            // At the range boundary height and depth compete; never extend the lease radius.
            var origin = player.transform.position;
            destination = origin + Vector3.ClampMagnitude(desired - origin, range);
            return Finite(destination);
        }

        internal bool TryApplyAt(Vector3 destination, int power, float deltaTime)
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
            var acceleration = TelekinesisPhysicsMath.Acceleration(error, velocity, effectiveMass,
                config.MassReference.Value, config.MassInfluence.Value, config.BaseControlForce.Value,
                config.Damping.Value, config.ControlSpeed(power), config.ControlAcceleration(power), deltaTime);
            if (!Finite(acceleration)) return false;
            target.ApplyAcceleration(acceleration, -Physics.gravity);
            return true;
        }

        private static bool Finite(Vector3 value) => TelekinesisBalance.Finite(value.x)
            && TelekinesisBalance.Finite(value.y) && TelekinesisBalance.Finite(value.z);
    }
}
