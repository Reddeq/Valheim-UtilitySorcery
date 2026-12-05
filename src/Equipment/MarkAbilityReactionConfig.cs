using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class MarkAbilityReactionConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> ContextEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> ContextUseActivityTimer = new TuningValue<bool>(false);
        internal readonly TuningValue<Color> ActiveColor = new TuningValue<Color>(new Color(178f / 255f, 102f / 255f, 1f, 1f));
        internal readonly TuningValue<float> GlowMultiplier = new TuningValue<float>(1.3f);
        internal readonly TuningValue<float> PulseSpeed = new TuningValue<float>(2f);
        internal readonly TuningValue<float> PulseScale = new TuningValue<float>(0.05f);
        internal readonly TuningValue<float> InstantDuration = new TuningValue<float>(1f);
        internal readonly TuningValue<float> ContextSeconds = new TuningValue<float>(60f);
        internal readonly TuningValue<float> ReadyBrightness = new TuningValue<float>(1.25f);
        internal readonly TuningValue<float> ActiveBrightness = new TuningValue<float>(1.75f);
        internal readonly TuningValue<float> ContextOpacity = new TuningValue<float>(.95f);
        internal readonly TuningValue<float> ContextSize = new TuningValue<float>(.85f);
        internal readonly TuningValue<float> ContextDelay = new TuningValue<float>(.15f);
        internal readonly TuningValue<float> ContextFade = new TuningValue<float>(.15f);
        internal readonly TuningValue<float> ContextHz = new TuningValue<float>(20f);
        internal MarkAbilityReactionConfig(ConfigFile file) { }
    }
}
