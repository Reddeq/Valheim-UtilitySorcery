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
        internal ConfigEntry<float> Particles, BaseBrightness, HoldBrightness, Highlight, Volume;
        internal SorceryEffectConfig(ConfigFile file)
        {
            Particles = Number(file, "ParticleIntensity", 1f, 0f, 2f);
            BaseBrightness = Number(file, "BaseMarkBrightness", 1f, 0f, 3f);
            HoldBrightness = Number(file, "MaximumHoldBrightness", 2f, 1f, 4f);
            Highlight = Number(file, "ObjectHighlight", 0.15f, 0f, 0.5f);
            Volume = Number(file, "SfxVolume", 0.7f, 0f, 1f);
        }
        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max) =>
            file.Bind(SorceryConfigSections.SorceryEffects, key, value, new ConfigDescription("Client-local cosmetic setting.", new AcceptableValueRange<float>(min, max)));
    }
}
