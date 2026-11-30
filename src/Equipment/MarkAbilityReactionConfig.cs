using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class MarkAbilityReactionConfig
    {
        private const string Section = SorceryConfigSections.MarkAbilityReaction;
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<Color> ActiveColor { get; }
        internal ConfigEntry<float> GlowMultiplier { get; }
        internal ConfigEntry<float> PulseSpeed { get; }
        internal ConfigEntry<float> PulseScale { get; }
        internal ConfigEntry<float> InstantDuration { get; }

        internal ConfigEntry<bool> ContextEnabled { get; }
        internal ConfigEntry<bool> ContextUseActivityTimer { get; }
        internal ConfigEntry<float> ContextSeconds { get; }
        internal ConfigEntry<float> ReadyBrightness { get; }
        internal ConfigEntry<float> ActiveBrightness { get; }
        internal ConfigEntry<float> ContextOpacity { get; }
        internal ConfigEntry<float> ContextSize { get; }
        internal ConfigEntry<float> ContextDelay { get; }
        internal ConfigEntry<float> ContextFade { get; }
        internal ConfigEntry<float> ContextHz { get; }

        internal MarkAbilityReactionConfig(ConfigFile file)
        {
            ContextEnabled = file.Bind(Section, "ContextEnabled", true, "Show local contextual Mark feedback during eligible gameplay.");
            ContextUseActivityTimer = file.Bind(Section, "ContextUseActivityTimer", false,
                "If true, show contextual feedback only after recent manual sorcery activity. False keeps it available during eligible gameplay.");
            ContextSeconds = Number(file, "ContextSeconds", 60f, 1f, 300f, "Seconds since manual sorcery activity, only when ContextUseActivityTimer is enabled.");
            ReadyBrightness = Number(file, "ReadyBrightness", 1.25f, 1f, 3f, "Ready glow multiplier.");
            ActiveBrightness = Number(file, "ActiveBrightness", 1.75f, 1f, 3f, "Minimum sustained-use glow multiplier.");
            ContextOpacity = Number(file, "ContextOpacity", .95f, .05f, 1f, "Modifier symbol opacity.");
            ContextSize = Number(file, "ContextSize", .85f, .1f, 1.5f, "Symbol size relative to the Mark.");
            // Upgrade the original experimental defaults once, including existing
            // configs generated during the first playtest. Keep other custom values.
            var visualRevision = file.Bind(Section, "ContextVisualRevision", 0,
                "Internal contextual symbol appearance migration version.");
            if (visualRevision.Value < 1)
            {
                if (ContextOpacity.Value == .6f) ContextOpacity.Value = .95f;
                if (ContextSize.Value == .4f) ContextSize.Value = .85f;
                visualRevision.Value = 1;
            }
            ContextDelay = Number(file, "ContextDelay", .15f, 0f, 1f, "Stable context before showing a symbol.");
            ContextFade = Number(file, "ContextFade", .15f, .01f, 1f, "Context fade duration.");
            ContextHz = Number(file, "ContextHz", 20f, 1f, 30f, "Maximum local context samples per second.");
            Enabled = file.Bind(Section, "Enabled", true, "Show local and remote equipped Mark ability reactions.");
            ActiveColor = file.Bind(Section, "ActiveColor", new Color(178f / 255f, 102f / 255f, 1f, 1f),
                "Default active RGBA tint (#B266FF). An ability's ActivationColor overrides this fallback.");
            GlowMultiplier = Number(file, "GlowMultiplier", 1.3f, 1f, 3f, "Active glow opacity multiplier.");
            PulseSpeed = Number(file, "PulseSpeed", 2f, 0.1f, 10f, "Active pulse frequency in cycles per second.");
            PulseScale = Number(file, "PulseScale", 0.05f, 0f, 0.05f, "Active relative scale/pulse amplitude, at most five percent.");
            InstantDuration = Number(file, "InstantDuration", 1f, 0.3f, 10f,
                "Instant ability reaction seconds, including 0.1 s attack and 0.2 s release.");
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            file.Bind(Section, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
