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
        internal readonly TuningValue<float> Particles = new TuningValue<float>(1f);
        internal readonly TuningValue<float> BaseBrightness = new TuningValue<float>(1f);
        internal readonly TuningValue<float> HoldBrightness = new TuningValue<float>(2f);
        internal readonly TuningValue<float> TelekinesisTetherWidth = new TuningValue<float>(1f);
        internal readonly TuningValue<bool> TelekinesisObjectWrapEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> ObjectOverlayEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ObjectOverlayIntensity = new TuningValue<float>(0.8f);
        internal readonly TuningValue<float> ObjectOverlayOpacity = new TuningValue<float>(0.16f);
        internal readonly TuningValue<float> ObjectOverlayPulse = new TuningValue<float>(0.08f);
        internal readonly TuningValue<float> Volume;
        internal readonly TuningValue<float> HoldVolume = new TuningValue<float>(0.18f);
        internal readonly TuningValue<float> ImpulseVolume = new TuningValue<float>(0.9f);
        internal readonly TuningValue<float> RecallVolume = new TuningValue<float>(0.65f);
        internal readonly TuningValue<float> RecallCatchVolume = new TuningValue<float>(1f);
        internal readonly TuningValue<bool> ShockwaveEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ShockwaveIntensity = new TuningValue<float>(1f);
        internal readonly TuningValue<ShockwaveQuality> ShockwaveQuality;

        internal SorceryEffectConfig(ConfigFile file)
        {
            Volume = ConfigBindings.ScaledVolume(file, 0.7f);
            var reduced = ConfigBindings.ReduceScreenEffects(file);
            ShockwaveQuality = new TuningValue<ShockwaveQuality>(Effects.ShockwaveQuality.High,
                quality => reduced.Value && quality == Effects.ShockwaveQuality.High
                    ? Effects.ShockwaveQuality.Low : quality);
        }
    }
}
