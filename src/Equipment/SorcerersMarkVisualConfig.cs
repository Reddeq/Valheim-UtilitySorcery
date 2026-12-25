using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class SorcerersMarkVisualConfig
    {
        // Default pale-blue rune shared by the character mark and Trance.
        internal static readonly Color DefaultMarkTint = new Color(.6f, .85f, 1f, 1f);
        internal Vector3 Offset => new Vector3(MarkOffsetX.Value, MarkOffsetY.Value, MarkOffsetZ.Value);
        internal readonly TuningValue<float> MarkOffsetX = new TuningValue<float>(-0.38f);
        internal readonly TuningValue<float> MarkOffsetY = new TuningValue<float>(0.19f);
        internal readonly TuningValue<float> MarkOffsetZ = new TuningValue<float>(-0.12f);
        internal readonly TuningValue<float> MarkScale = new TuningValue<float>(1f);
        internal readonly TuningValue<float> Size = new TuningValue<float>(0.15f);
        internal readonly TuningValue<float> GlowOpacity = new TuningValue<float>(0.12f);
        internal readonly TuningValue<float> GlowScale = new TuningValue<float>(1.18f);
        internal readonly TuningValue<float> BobAmplitude = new TuningValue<float>(0.015f);
        internal readonly TuningValue<float> BobPeriod = new TuningValue<float>(2.5f);
        internal readonly TuningValue<float> PulseStrength = new TuningValue<float>(0.08f);
        internal readonly TuningValue<Vector3> Rotation = new TuningValue<Vector3>(Vector3.zero);
        internal readonly TuningValue<Color> Color = new TuningValue<Color>(DefaultMarkTint);
        internal SorcerersMarkVisualConfig(ConfigFile file) { }
    }
}
