using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class AnomalyConfig
    {
        internal const bool Enabled = true;
        internal const float TravelMin = 1000f;
        internal const float TravelMax = 3000f;
        internal const float MinimumDisplacement = 200f;

        internal const int IntroductoryAnomalies = 2;
        internal const float MatureTravelMultiplier = 2f;

        // Only the introductory stage is relevant to the network. The true
        // closure count remains in the existing character progression save.
        internal static int ProgressionStage(long completed) => completed <= 0 ? 0
            : completed >= IntroductoryAnomalies ? IntroductoryAnomalies : (int)completed;
        internal static int MergeReportedStage(int current, int reported) => System.Math.Max(current,
            reported >= 0 && reported <= IntroductoryAnomalies ? reported : IntroductoryAnomalies);
        internal static int AdvanceStage(int current) => current < 0 ? IntroductoryAnomalies
            : System.Math.Min(IntroductoryAnomalies, current + 1);

        internal static float RequiredTravel(float authoredDistance, float frequency, int stage = 0)
        {
            // Keep the existing cycle when settings change; only new cycles are scaled.
            if (float.IsNaN(frequency) || float.IsInfinity(frequency) || frequency <= 0f) frequency = 1f;
            return authoredDistance / frequency * (stage >= 0 && stage < IntroductoryAnomalies ? 1f : MatureTravelMultiplier);
        }
    }
}
