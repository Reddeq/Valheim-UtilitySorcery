using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class AnomalyConfig
    {
        internal const bool Enabled = true;
        internal const float TravelMin = 1000f;
        internal const float TravelMax = 3000f;
        internal const float MinimumDisplacement = 200f;

        internal static float RequiredTravel(float authoredDistance, float frequency)
        {
            // Keep the existing cycle when settings change; only new cycles are scaled.
            if (float.IsNaN(frequency) || float.IsInfinity(frequency) || frequency <= 0f) frequency = 1f;
            return authoredDistance / frequency;
        }
    }
}
