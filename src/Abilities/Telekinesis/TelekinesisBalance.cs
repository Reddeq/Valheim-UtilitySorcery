using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisBalance
    {
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static float HoldExperience(double seconds, float perSecond, float maximum) =>
            (float)Math.Min(maximum, Math.Max(0d, seconds) * perSecond);

        public static float MassResponse(float mass, float reference, float exponent) =>
            (float)Math.Pow(reference / Math.Max(reference, mass), exponent);

        public static float HoldDistance(float current, float wheelSteps, float step, float minimum, float range) =>
            Math.Max(Math.Min(minimum, range), Math.Min(range, current - wheelSteps * step));

        // Relative pitch is monotonic even if the player crosses the vertical pole.
        // Capture distance is fixed so scrolling changes depth, not commanded height.
        public static float RelativeHoldHeight(float initialHeight, float captureDistance,
            float pitchDeltaDegrees, float maximumGain, float fullGainDegrees)
        {
            var angle = Math.Max(-90f, Math.Min(90f, pitchDeltaDegrees));
            var gain = 1f + (maximumGain - 1f) * Math.Min(Math.Abs(angle) / fullGainDegrees, 1f);
            return initialHeight + captureDistance * (float)Math.Sin(angle * Math.PI / 180d) * gain;
        }

        // Implicit damping keeps the response stable at different fixed timesteps.
        // Return the coefficient for (desiredVelocity - velocity), before vector magnitude limiting.
        public static float DampingGain(float damping, float response, float deltaTime) =>
            damping * response / (1f + damping * response * deltaTime);

        public static float TransportMass(float physical, float cargo, float nativeCargoFactor,
            float cargoMultiplier, float passengers, float passengerMultiplier) =>
            Math.Max(0.1f, physical - cargo * nativeCargoFactor + cargo * cargoMultiplier + passengers * passengerMultiplier);
    }
}
