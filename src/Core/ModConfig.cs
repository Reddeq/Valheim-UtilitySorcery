using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Core
{
    public sealed class ModConfig
    {
        public ConfigEntry<bool> DebugMode { get; }
        public ConfigEntry<KeyboardShortcut> UseAbility { get; }
        public ConfigEntry<KeyboardShortcut> SwitchAbility { get; }
        public ConfigEntry<int> DebugAbilityCount { get; }
        public ConfigEntry<bool> EnableDebugCommands { get; }

        public ConfigEntry<bool> BlinkVfxEnabled { get; }
        public ConfigEntry<int> BlinkVfxParticleCount { get; }
        public ConfigEntry<float> BlinkVfxScale { get; }
        public ConfigEntry<float> BlinkVfxLifetimeMultiplier { get; }
        public ConfigEntry<float> BlinkVfxStartSpeedMultiplier { get; }
        public ConfigEntry<bool> BlinkSoundEnabled { get; }
        public ConfigEntry<float> BlinkSoundVolume { get; }
        public ConfigEntry<float> BlinkSoundPitch { get; }
        public ConfigEntry<float> BlinkSoundMinDistance { get; }
        public ConfigEntry<float> BlinkSoundMaxDistance { get; }

        public ConfigEntry<float> SorcerersMarkEitrBonus { get; }

        public ConfigEntry<float> BlinkBaseDistance { get; }
        public ConfigEntry<float> BlinkMaxDistance { get; }
        public ConfigEntry<float> BlinkBaseEitrCost { get; }
        public ConfigEntry<float> BlinkMinEitrCost { get; }
        public ConfigEntry<float> BlinkCooldown { get; }
        public ConfigEntry<float> BlinkSkillGain { get; }
        public ConfigEntry<float> BlinkProbeDepth { get; }
        public ConfigEntry<float> BlinkMaxSlope { get; }
        public ConfigEntry<bool> AllowAirBlinkDebug { get; }
        public ConfigEntry<bool> EnableDebugLogging { get; }

        private static ConfigEntry<float> Balance(ConfigFile config, string key, float value, float min, float max, string description) =>
            ConfigBindings.Server(config, "Blink", key, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

        public ModConfig(ConfigFile config)
        {
            DebugMode = config.Bind("Progression", "DebugMode", false,
                new ConfigDescription("Allow seated trance access for everyone and progression tools for administrators. Does not grant progress automatically.",
                    null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BlinkVfxEnabled = config.Bind("VFX", "BlinkVfxEnabled", true, "Show Blink particles locally. Other clients retain their own preference.");
            BlinkVfxParticleCount = config.Bind("VFX", "BlinkVfxParticleCount", 24,
                new ConfigDescription("Particles per departure/arrival burst.", new AcceptableValueRange<int>(4, 80)));
            BlinkVfxScale = config.Bind("VFX", "BlinkVfxScale", 1f,
                new ConfigDescription("Particle size and burst radius multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            BlinkVfxLifetimeMultiplier = config.Bind("VFX", "BlinkVfxLifetimeMultiplier", 1f,
                new ConfigDescription("Particle lifetime multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            BlinkVfxStartSpeedMultiplier = config.Bind("VFX", "BlinkVfxStartSpeedMultiplier", 1f,
                new ConfigDescription("Particle start speed multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            BlinkSoundEnabled = config.Bind("Audio", "BlinkSoundEnabled", true, "Play Blink events locally. Other clients retain their own sound preference.");
            BlinkSoundVolume = config.Bind("Audio", "BlinkSoundVolume", 0.7f, new ConfigDescription("Blink sound volume.", new AcceptableValueRange<float>(0f, 1f)));
            BlinkSoundPitch = config.Bind("Audio", "BlinkSoundPitch", 1f, new ConfigDescription("Blink sound pitch.", new AcceptableValueRange<float>(0.25f, 3f)));
            BlinkSoundMinDistance = config.Bind("Audio", "BlinkSoundMinDistance", 2f, new ConfigDescription("Full-volume distance in metres.", new AcceptableValueRange<float>(0.1f, 100f)));
            BlinkSoundMaxDistance = config.Bind("Audio", "BlinkSoundMaxDistance", 25f, new ConfigDescription("Linear falloff limit in metres; clamped to at least min distance.", new AcceptableValueRange<float>(0.1f, 100f)));
            SorcerersMarkEitrBonus = ConfigBindings.Server(config, "Equipment", "SorcerersMarkEitrBonus", 20f,
                new ConfigDescription("Maximum Eitr added by an equipped Sorcerer's Mark. Does not refill current Eitr.",
                    new AcceptableValueRange<float>(0f, 1000f)));
            BlinkBaseDistance = Balance(config, "BlinkBaseDistance", 10f, 1f, 100f, "Range in metres at skill 0.");
            BlinkMaxDistance = Balance(config, "BlinkMaxDistance", 20f, 1f, 100f, "Range in metres at skill 100.");
            BlinkBaseEitrCost = Balance(config, "BlinkBaseEitrCost", 20f, 0f, 1000f, "Eitr cost at skill 0; respects the world Eitr rate.");
            BlinkMinEitrCost = Balance(config, "BlinkMinEitrCost", 10f, 0f, 1000f, "Eitr cost at skill 100.");
            BlinkCooldown = Balance(config, "BlinkCooldown", 0f, 0f, 600f, "Cooldown in seconds after success.");
            BlinkSkillGain = Balance(config, "BlinkSkillGain", 1f, 0f, 100f, "Temporary native skill gain per successful Blink.");
            BlinkProbeDepth = Balance(config, "BlinkProbeDepth", 4f, 0.1f, 10f, "Maximum downward surface search in metres.");
            BlinkMaxSlope = Balance(config, "BlinkMaxSlope", 45f, 0f, 60f, "Maximum support slope in degrees; conservative standing limit.");
            AllowAirBlinkDebug = config.Bind("Debug", "AllowAirBlinkDebug", false, "Legacy option retained for config compatibility; no longer overrides character progression. Use the trance UI or rus_debug air after learning Blink.");
            EnableDebugLogging = config.Bind("Debug", "EnableLogging", false, "Log cast/target failures and successful cast ownership/resource/XP counters at Debug level; enable BepInEx Debug logging to see them.");
            UseAbility = config.Bind("Input", ModConstants.UseAbility,
                new KeyboardShortcut(KeyCode.G), "Use the selected Utility Sorcery ability.");
            SwitchAbility = config.Bind("Input", ModConstants.SwitchAbility,
                new KeyboardShortcut(KeyCode.H), "Select the next Utility Sorcery ability.");
            DebugAbilityCount = config.Bind("Debug", "AbilityCount", 0,
                new ConfigDescription("Test-only abilities: 0 = none, 1 = successful no-op, 2 = add rejected no-op. Restart required.",
                    new AcceptableValueRange<int>(0, 2)));
            EnableDebugCommands = config.Bind("Debug", "EnableCommands", false,
                "Enable the rus_debug console command. Debug-only; applies immediately.");
        }
    }
}
