using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class MarkAbilityReactionConfig
    {
        private const string Section = "MarkAbilityReaction";
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<Color> ActiveColor { get; }
        internal ConfigEntry<float> GlowMultiplier { get; }
        internal ConfigEntry<float> PulseSpeed { get; }
        internal ConfigEntry<float> PulseScale { get; }
        internal ConfigEntry<float> InstantDuration { get; }

        internal MarkAbilityReactionConfig(ConfigFile file)
        {
            Enabled = file.Bind(Section, "MarkAbilityReactionEnabled", true, "Show local and remote equipped Mark ability reactions.");
            ActiveColor = file.Bind(Section, "MarkAbilityActiveColor", new Color(178f / 255f, 102f / 255f, 1f, 1f),
                "Default active RGBA tint (#B266FF). An ability's ActivationColor overrides this fallback.");
            GlowMultiplier = Number(file, "MarkAbilityGlowMultiplier", 1.3f, 1f, 3f, "Active glow opacity multiplier.");
            PulseSpeed = Number(file, "MarkAbilityPulseSpeed", 2f, 0.1f, 10f, "Active pulse frequency in cycles per second.");
            PulseScale = Number(file, "MarkAbilityPulseScale", 0.05f, 0f, 0.05f, "Active relative scale/pulse amplitude, at most five percent.");
            InstantDuration = Number(file, "MarkInstantAbilityReactionDuration", 1f, 0.3f, 10f,
                "Instant ability reaction seconds, including 0.1 s attack and 0.2 s release.");
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            file.Bind(Section, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
