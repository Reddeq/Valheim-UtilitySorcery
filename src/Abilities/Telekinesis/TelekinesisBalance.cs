using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisBalance
    {
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static float AtSkill(float level, float atZero, float atHundred) =>
            atZero + (atHundred - atZero) * Math.Max(0f, Math.Min(100f, Finite(level) ? level : 0f)) / 100f;

        public static float HoldExperience(double seconds, float perSecond, float maximum) =>
            (float)Math.Min(maximum, Math.Max(0d, seconds) * perSecond);

        public static float MassResponse(float mass, float reference, float exponent) =>
            (float)Math.Pow(reference / Math.Max(reference, mass), exponent);

        public static float HoldDistance(float current, float wheelSteps, float step, float minimum, float range) =>
            Math.Max(Math.Min(minimum, range), Math.Min(range, current - wheelSteps * step));

        // Implicit damping keeps the response stable at different fixed timesteps.
        // Return the coefficient for (desiredVelocity - velocity), before vector magnitude limiting.
        public static float DampingGain(float damping, float response, float skill, float deltaTime) =>
            damping * response * skill / (1f + damping * response * skill * deltaTime);

        public static float TransportMass(float physical, float cargo, float nativeCargoFactor,
            float cargoMultiplier, float passengers, float passengerMultiplier) =>
            Math.Max(0.1f, physical - cargo * nativeCargoFactor + cargo * cargoMultiplier + passengers * passengerMultiplier);
    }
}
