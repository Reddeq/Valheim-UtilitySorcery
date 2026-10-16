using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisPhysicsMath
    {
        public static Vector3 ClosestXZ(Vector3 from, Vector3 to, Vector3 point)
        {
            var delta = to - from; delta.y = 0;
            var offset = point - from; offset.y = 0;
            var t = delta.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(offset, delta) / delta.sqrMagnitude) : 0;
            return from + (to - from) * t;
        }
        // Pure PD calculation, independent of Unity's physics world, for numerical verification.
        // Bound commanded speed, then acceleration; never overwrite collision-induced velocity.
        public static Vector3 Acceleration(Vector3 error, Vector3 velocity, float effectiveMass,
            float skillMultiplier, float referenceMass, float massInfluence, float positionGain,
            float damping, float maximumSpeed, float maximumAcceleration, float deltaTime)
        {
            var response = TelekinesisBalance.MassResponse(effectiveMass, referenceMass, massInfluence);
            var desiredVelocity = Vector3.ClampMagnitude(error * (positionGain / damping), maximumSpeed);
            var acceleration = (desiredVelocity - velocity)
                * TelekinesisBalance.DampingGain(damping, response, skillMultiplier, deltaTime);
            return Vector3.ClampMagnitude(acceleration, maximumAcceleration * Mathf.Min(1, response * skillMultiplier));
        }
    }
}
