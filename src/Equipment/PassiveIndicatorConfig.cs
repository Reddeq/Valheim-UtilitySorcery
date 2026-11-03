using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class PassiveIndicatorConfig
    {
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<float> OrbitRadius { get; }
        internal ConfigEntry<float> OrbSize { get; }
        internal ConfigEntry<float> OrbitPeriod { get; }
        internal ConfigEntry<float> ReadyBrightness { get; }
        internal ConfigEntry<float> CooldownBrightness { get; }
        internal ConfigEntry<float> UnavailableBrightness { get; }
        internal ConfigEntry<bool> EnableTrail { get; }

        internal PassiveIndicatorConfig(ConfigFile file)
        {
            Enabled = file.Bind(SorceryConfigSections.PassiveIndicators, nameof(Enabled), true, "Client-local passive indicator visuals only; does not disable protection.");
            OrbitRadius = Number(file, nameof(OrbitRadius), 0.15f, 0.03f, 0.4f, "Orbit radius in metres around the Mark.");
            OrbSize = Number(file, nameof(OrbSize), 0.03f, 0.005f, 0.06f, "Orb radius in metres.");
            OrbitPeriod = Number(file, nameof(OrbitPeriod), 3.5f, 0.5f, 20f, "Seconds per full orbit.");
            ReadyBrightness = Number(file, nameof(ReadyBrightness), 1f, 0f, 1.5f, "Ready orb brightness.");
            CooldownBrightness = Number(file, nameof(CooldownBrightness), 0.2f, 0f, 1f, "Cooldown orb brightness.");
            UnavailableBrightness = Number(file, nameof(UnavailableBrightness), 0.15f, 0f, 1f, "Unstable orb brightness while Concentration capacity is insufficient.");
            EnableTrail = file.Bind(SorceryConfigSections.PassiveIndicators, nameof(EnableTrail), true, "Show three faint motes behind ready orbs.");
        }

        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            file.Bind(SorceryConfigSections.PassiveIndicators, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
