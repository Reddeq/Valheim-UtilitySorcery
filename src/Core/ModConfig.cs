using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Core
{
    public sealed class ModConfig
    {
        public ConfigEntry<bool> DebugMode { get; }
        public ConfigEntry<float> AwakeningDelaySeconds { get; }
        public ConfigEntry<float> SkillGainMultiplier { get; }
        public ConfigEntry<float> AnomalyFrequencyMultiplier { get; }
        public ConfigEntry<KeyboardShortcut> UseAbility { get; }
        public ConfigEntry<KeyboardShortcut> SwitchAbility { get; }
        public ConfigEntry<bool> EnableGamepadGestures { get; }
        public ConfigEntry<float> EffectsVolume { get; }
        public ConfigEntry<bool> ReduceScreenEffects { get; }
        public ConfigEntry<bool> EnableDebugLogging { get; }

        // Test-only abilities are never registered in a public release.
        internal readonly TuningValue<int> DebugAbilityCount = new TuningValue<int>(0);

        internal readonly TuningValue<bool> ShiftVfxEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> UseLegacyShiftEffects = new TuningValue<bool>(false);
        internal readonly TuningValue<int> ShiftVfxParticleCount = new TuningValue<int>(24);
        internal readonly TuningValue<float> ShiftVfxScale = new TuningValue<float>(1f);
        internal readonly TuningValue<float> ShiftVfxLifetimeMultiplier = new TuningValue<float>(1f);
        internal readonly TuningValue<float> ShiftVfxStartSpeedMultiplier = new TuningValue<float>(1f);
        internal readonly TuningValue<bool> ShiftSoundEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ShiftSoundVolume;
        internal readonly TuningValue<float> ShiftSoundPitch = new TuningValue<float>(1f);
        internal readonly TuningValue<float> ShiftSoundMinDistance = new TuningValue<float>(2f);
        internal readonly TuningValue<float> ShiftSoundMaxDistance = new TuningValue<float>(25f);

        internal readonly TuningValue<float> ShiftCooldown = new TuningValue<float>(0f);
        internal readonly TuningValue<float> ShiftSkillGain = new TuningValue<float>(1f);
        internal readonly TuningValue<float> ShiftProbeDepth = new TuningValue<float>(4f);
        internal readonly TuningValue<float> ShiftMaxSlope = new TuningValue<float>(45f);

        public ModConfig(ConfigFile config)
        {
            DebugMode = ConfigBindings.Server(config, SorceryConfigSections.Debug, "DebugMode", false,
                "Allow seated trance access and administrator-only progression tools and debug commands. Does not grant progress automatically.");
            AwakeningDelaySeconds = ConfigBindings.Server(config, SorceryConfigSections.Gameplay, "AwakeningDelaySeconds", 300f,
                new ConfigDescription("Active play seconds before a private awakening encounter can begin.", new FiniteConfigRange(0f, 3600f, 300f)));
            SkillGainMultiplier = ConfigBindings.Server(config, SorceryConfigSections.Gameplay, "SkillGainMultiplier", 1f,
                new ConfigDescription("Multiplier for native Sorcery skill XP from gameplay.", new FiniteConfigRange(0.1f, 10f, 1f)));
            AnomalyFrequencyMultiplier = ConfigBindings.Server(config, SorceryConfigSections.Gameplay, "AnomalyFrequencyMultiplier", 1f,
                new ConfigDescription("Multiplier for exploration anomaly frequency. Applies to the next exploration cycle; 2 halves required travel.", new FiniteConfigRange(0.25f, 4f, 1f)));
            EnableDebugLogging = ConfigBindings.DebugLogging(config);
            EffectsVolume = ConfigBindings.EffectsVolume(config);
            ReduceScreenEffects = ConfigBindings.ReduceScreenEffects(config);
            ShiftSoundVolume = ConfigBindings.ScaledVolume(config, 0.7f);
            UseAbility = config.Bind(SorceryConfigSections.Input, ModConstants.UseAbility,
                new KeyboardShortcut(KeyCode.G), "Use the selected Utility Sorcery ability.");
            SwitchAbility = config.Bind(SorceryConfigSections.Input, ModConstants.SwitchAbility,
                new KeyboardShortcut(KeyCode.H), "Select the next Utility Sorcery ability.");
            EnableGamepadGestures = config.Bind(SorceryConfigSections.Input, "EnableGamepadGestures", true,
                "Enable gamepad casting chords and their native input filters. Disable for controller-remapping conflicts. Local setting; restart required.");
        }
    }
}
