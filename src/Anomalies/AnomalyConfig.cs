using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Bind the real server settings independently of Unity's MonoBehaviour
    // lifecycle, so headless config preflight tests use the same definitions.
    internal sealed class AnomalyConfig
    {
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<float> TravelMin { get; }
        internal ConfigEntry<float> TravelMax { get; }
        internal ConfigEntry<float> MinimumDisplacement { get; }

        internal AnomalyConfig(ConfigFile config)
        {
            var section = SorceryConfigSections.Anomalies;
            Enabled = ConfigBindings.Server(config, section, "Enabled", true, new ConfigDescription("Enable exploration anomalies."));
            TravelMin = ConfigBindings.Server(config, section, "TravelMin", 1000f, new ConfigDescription("Minimum credited travel before an anomaly.", new AcceptableValueRange<float>(20f, 3000f)));
            TravelMax = ConfigBindings.Server(config, section, "TravelMax", 3000f, new ConfigDescription("Maximum credited travel before an anomaly.", new AcceptableValueRange<float>(20f, 3000f)));
            MinimumDisplacement = ConfigBindings.Server(config, section, "MinimumDisplacement", 200f, new ConfigDescription("Minimum distance from the exploration cycle origin.", new AcceptableValueRange<float>(0f, 1000f)));
        }
    }
}
