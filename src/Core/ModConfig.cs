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

        public ConfigEntry<bool> ShiftVfxEnabled { get; }
        public ConfigEntry<int> ShiftVfxParticleCount { get; }
        public ConfigEntry<float> ShiftVfxScale { get; }
        public ConfigEntry<float> ShiftVfxLifetimeMultiplier { get; }
        public ConfigEntry<float> ShiftVfxStartSpeedMultiplier { get; }
        public ConfigEntry<bool> ShiftSoundEnabled { get; }
        public ConfigEntry<float> ShiftSoundVolume { get; }
        public ConfigEntry<float> ShiftSoundPitch { get; }
        public ConfigEntry<float> ShiftSoundMinDistance { get; }
        public ConfigEntry<float> ShiftSoundMaxDistance { get; }

        public ConfigEntry<float> SorcerersMarkEitrBonus { get; }

        public ConfigEntry<float> ShiftBaseDistance { get; }
        public ConfigEntry<float> ShiftMaxDistance { get; }
        public ConfigEntry<float> ShiftBaseEitrCost { get; }
        public ConfigEntry<float> ShiftMinEitrCost { get; }
        public ConfigEntry<float> ShiftCooldown { get; }
        public ConfigEntry<float> ShiftSkillGain { get; }
        public ConfigEntry<float> ShiftProbeDepth { get; }
        public ConfigEntry<float> ShiftMaxSlope { get; }
        public ConfigEntry<bool> EnableDebugLogging { get; }

        // Legacy helpers quote power one. Live casts use the selected power through AbilityBalanceRuntime.
        internal float ShiftCost(float skill) => Abilities.AbilityBalance.Calculate(AbilityIds.Shift, null, 1, skill).Cost;
        internal float ShiftRange(float skill) => Abilities.AbilityBalance.Calculate(AbilityIds.Shift, null, 1, skill).Range;

        private static ConfigEntry<float> Balance(ConfigFile config, string key, float value, float min, float max, string description) =>
            ConfigBindings.Server(config, SorceryConfigSections.Shift, key, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

        public ModConfig(ConfigFile config)
        {
            DebugMode = config.Bind(SorceryConfigSections.Progression, "DebugMode", false,
                new ConfigDescription("Allow seated trance access for everyone and progression tools for administrators. Does not grant progress automatically.",
                    null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ShiftVfxEnabled = config.Bind(SorceryConfigSections.Vfx, "ShiftVfxEnabled", true, "Show Shift particles locally. Other clients retain their own preference.");
            ShiftVfxParticleCount = config.Bind(SorceryConfigSections.Vfx, "ShiftVfxParticleCount", 24,
                new ConfigDescription("Particles per departure/arrival burst.", new AcceptableValueRange<int>(4, 80)));
            ShiftVfxScale = config.Bind(SorceryConfigSections.Vfx, "ShiftVfxScale", 1f,
                new ConfigDescription("Particle size and burst radius multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            ShiftVfxLifetimeMultiplier = config.Bind(SorceryConfigSections.Vfx, "ShiftVfxLifetimeMultiplier", 1f,
                new ConfigDescription("Particle lifetime multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            ShiftVfxStartSpeedMultiplier = config.Bind(SorceryConfigSections.Vfx, "ShiftVfxStartSpeedMultiplier", 1f,
                new ConfigDescription("Particle start speed multiplier.", new AcceptableValueRange<float>(0.25f, 3f)));
            ShiftSoundEnabled = config.Bind(SorceryConfigSections.Audio, "ShiftSoundEnabled", true, "Play Shift events locally. Other clients retain their own sound preference.");
            ShiftSoundVolume = config.Bind(SorceryConfigSections.Audio, "ShiftSoundVolume", 0.7f, new ConfigDescription("Shift sound volume.", new AcceptableValueRange<float>(0f, 1f)));
            ShiftSoundPitch = config.Bind(SorceryConfigSections.Audio, "ShiftSoundPitch", 1f, new ConfigDescription("Shift sound pitch.", new AcceptableValueRange<float>(0.25f, 3f)));
            ShiftSoundMinDistance = config.Bind(SorceryConfigSections.Audio, "ShiftSoundMinDistance", 2f, new ConfigDescription("Full-volume distance in metres.", new AcceptableValueRange<float>(0.1f, 100f)));
            ShiftSoundMaxDistance = config.Bind(SorceryConfigSections.Audio, "ShiftSoundMaxDistance", 25f, new ConfigDescription("Linear falloff limit in metres; clamped to at least min distance.", new AcceptableValueRange<float>(0.1f, 100f)));
            SorcerersMarkEitrBonus = ConfigBindings.Server(config, SorceryConfigSections.Equipment, "SorcerersMarkEitrBonus", 20f,
                new ConfigDescription("Permanent maximum Eitr after first awakening. Independent of Mark visibility; does not refill current Eitr.",
                    new AcceptableValueRange<float>(0f, 1000f)));
            ShiftBaseDistance = Balance(config, "BaseDistance", 10f, 1f, 100f, "Range in metres at skill 0.");
            ShiftMaxDistance = Balance(config, "MaxDistance", 20f, 1f, 100f, "Range in metres at skill 100.");
            ShiftBaseEitrCost = Balance(config, "BaseEitrCost", 20f, 0f, 1000f, "Eitr cost at skill 0; respects the world Eitr rate.");
            ShiftMinEitrCost = Balance(config, "MinEitrCost", 10f, 0f, 1000f, "Eitr cost at skill 100.");
            ShiftCooldown = Balance(config, "Cooldown", 0f, 0f, 600f, "Cooldown in seconds after success.");
            ShiftSkillGain = Balance(config, "SkillGain", 1f, 0f, 100f, "Temporary native skill gain per successful Shift.");
            ShiftProbeDepth = Balance(config, "ProbeDepth", 4f, 0.1f, 10f, "Maximum downward surface search in metres.");
            ShiftMaxSlope = Balance(config, "MaxSlope", 45f, 0f, 60f, "Maximum support slope in degrees; conservative standing limit.");
            EnableDebugLogging = config.Bind(SorceryConfigSections.Debug, "EnableLogging", false, "Log cast/target failures and successful cast ownership/resource/XP counters at Debug level; enable BepInEx Debug logging to see them.");
            UseAbility = config.Bind(SorceryConfigSections.Input, ModConstants.UseAbility,
                new KeyboardShortcut(KeyCode.G), "Use the selected Utility Sorcery ability.");
            SwitchAbility = config.Bind(SorceryConfigSections.Input, ModConstants.SwitchAbility,
                new KeyboardShortcut(KeyCode.H), "Select the next Utility Sorcery ability.");
            DebugAbilityCount = config.Bind(SorceryConfigSections.Debug, "AbilityCount", 0,
                new ConfigDescription("Test-only abilities: 0 = none, 1 = successful no-op, 2 = add rejected no-op. Restart required.",
                    new AcceptableValueRange<int>(0, 2)));
            EnableDebugCommands = config.Bind(SorceryConfigSections.Debug, "EnableCommands", false,
                "Enable the rus_debug console command. Debug-only; applies immediately.");
        }
    }
}
