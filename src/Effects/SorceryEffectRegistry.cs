using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class AbilityEffectDefinition
    {
        internal Color Primary, Secondary, Flash;
        internal string RuneResource;
        internal AbilityEffectDefinition(Color primary, Color secondary, Color flash, string rune)
        { Primary = primary; Secondary = secondary; Flash = flash; RuneResource = rune; }
    }

    internal sealed class SorceryEffectRegistry
    {
        private readonly Dictionary<string, AbilityEffectDefinition> definitions = new Dictionary<string, AbilityEffectDefinition>(StringComparer.Ordinal);
        internal void Register(string id, AbilityEffectDefinition definition) => definitions.Add(id, definition);
        internal AbilityEffectDefinition Resolve(string id) => id != null && definitions.TryGetValue(id, out var definition) ? definition : null;
    }

    internal sealed class SorceryEffectConfig
    {
        internal ConfigEntry<float> Particles, BaseBrightness, HoldBrightness, Volume;
        internal ConfigEntry<float> TelekinesisTetherWidth;
        internal ConfigEntry<bool> TelekinesisObjectWrapEnabled;
        internal ConfigEntry<float> HoldVolume, ImpulseVolume, RecallVolume, RecallCatchVolume;
        internal ConfigEntry<bool> ObjectOverlayEnabled;
        internal ConfigEntry<float> ObjectOverlayIntensity, ObjectOverlayOpacity, ObjectOverlayPulse;
        internal ConfigEntry<bool> ShockwaveEnabled;
        internal ConfigEntry<float> ShockwaveIntensity;
        internal ConfigEntry<ShockwaveQuality> ShockwaveQuality;
        internal SorceryEffectConfig(ConfigFile file)
        {
            ShockwaveEnabled = file.Bind(SorceryConfigSections.SorceryEffects, "ShockwaveEnabled", true,
                "Client-local launch shockwaves for Impulse and both throws. Independent of QuickThrow.EnableVfx and SFX volume.");
            ShockwaveIntensity = Number(file, "ShockwaveIntensity", 1f, 0f, 2f);
            ShockwaveQuality = file.Bind(SorceryConfigSections.SorceryEffects, "ShockwaveQuality", Effects.ShockwaveQuality.High,
                "Client-local: High uses native distortion if supported (otherwise Low); Low imitates a wave without refraction; Off disables. Applied live.");
            Particles = Number(file, "ParticleIntensity", 1f, 0f, 2f);
            TelekinesisTetherWidth = Number(file, "TelekinesisTetherWidth", 1f, 0.25f, 2.5f);
            TelekinesisObjectWrapEnabled = file.Bind(SorceryConfigSections.SorceryEffects, "TelekinesisObjectWrapEnabled", true,
                "Client-local: energy strands winding around actively held objects. Applied live, independent of surface glow.");
            BaseBrightness = Number(file, "BaseMarkBrightness", 1f, 0f, 3f);
            HoldBrightness = Number(file, "MaximumHoldBrightness", 2f, 1f, 4f);
            // Read old configurations once; explicit new keys always win in ConfigFile.Bind.
            var legacy = Number(file, "ObjectHighlight", 0.15f, 0f, 0.5f).Value;
            file.Remove(new ConfigDefinition(SorceryConfigSections.SorceryEffects, "ObjectHighlight"));
            ObjectOverlayEnabled = file.Bind(SorceryConfigSections.SorceryEffects, "ObjectOverlayEnabled", legacy > 0,
                "Client-local surface glow on held, suspended, quick-thrown and returning objects. Applied live.");
            ObjectOverlayIntensity = Number(file, "ObjectOverlayIntensity", legacy / 0.15f * 0.8f, 0f, 3f);
            ObjectOverlayOpacity = Number(file, "ObjectOverlayOpacity", 0.16f, 0f, 0.6f);
            ObjectOverlayPulse = Number(file, "ObjectOverlayPulse", 0.08f, 0f, 0.5f);
            Volume = Number(file, "SfxVolume", 0.7f, 0f, 1f);
            HoldVolume = Number(file, "HoldSfxVolume", 0.18f, 0f, 2f);
            ImpulseVolume = Number(file, "ImpulseSfxVolume", 0.9f, 0f, 2f);
            RecallVolume = Number(file, "RecallSfxVolume", 0.65f, 0f, 2f);
            RecallCatchVolume = Number(file, "RecallCatchSfxVolume", 1f, 0f, 2f);
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max) =>
            file.Bind(SorceryConfigSections.SorceryEffects, key, value, new ConfigDescription("Client-local cosmetic setting.", new AcceptableValueRange<float>(min, max)));
    }
}
