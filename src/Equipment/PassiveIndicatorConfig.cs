using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class PassiveIndicatorConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> EnableTrail = new TuningValue<bool>(true);
        internal readonly TuningValue<float> OrbitRadius = new TuningValue<float>(0.15f);
        internal readonly TuningValue<float> OrbSize = new TuningValue<float>(0.03f);
        internal readonly TuningValue<float> OrbitPeriod = new TuningValue<float>(3.5f);
        internal readonly TuningValue<float> ReadyBrightness = new TuningValue<float>(1f);
        internal readonly TuningValue<float> CooldownBrightness = new TuningValue<float>(0.2f);
        internal readonly TuningValue<float> UnavailableBrightness = new TuningValue<float>(0.15f);
        internal PassiveIndicatorConfig(ConfigFile file) { }
    }
}
