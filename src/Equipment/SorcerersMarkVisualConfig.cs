using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class SorcerersMarkVisualConfig
    {
        private const string Section = "SorcerersMarkVisual";
        internal ConfigEntry<Vector3> Offset { get; }
        internal ConfigEntry<Vector3> Rotation { get; }
        internal ConfigEntry<float> Size { get; }
        internal ConfigEntry<Color> Color { get; }
        internal ConfigEntry<float> GlowOpacity { get; }
        internal ConfigEntry<float> GlowScale { get; }
        internal ConfigEntry<float> BobAmplitude { get; }
        internal ConfigEntry<float> BobPeriod { get; }
        internal ConfigEntry<float> PulseStrength { get; }

        internal SorcerersMarkVisualConfig(ConfigFile file)
        {
            Offset = file.Bind(Section, "Offset", new Vector3(0f, -0.12f, 0.02f),
                "Metres relative to VisEquipment.m_leftHand. Default floats over the back of the hand; purely cosmetic, local to this client.");
            Rotation = file.Bind(Section, "Rotation", Vector3.zero,
                "Euler degrees relative to the camera-facing rune plane.");
            Size = Number(file, "Size", 0.15f, 0.03f, 0.5f, "Rune plane size in metres.");
            Color = file.Bind(Section, "Color", new Color(0.6f, 0.85f, 1f, 1f),
                "Rune tint and main opacity (RGBA). Pale blue by default.");
            GlowOpacity = Number(file, "GlowOpacity", 0.12f, 0f, 0.5f, "Faint enlarged rune opacity; no Bloom or PointLight required.");
            GlowScale = Number(file, "GlowScale", 1.18f, 1f, 1.5f, "Glow plane size relative to the main rune.");
            BobAmplitude = Number(file, "BobAmplitude", 0.015f, 0f, 0.05f, "Floating amplitude in metres along the hand attachment's local up axis.");
            BobPeriod = Number(file, "BobPeriod", 2.5f, 0.5f, 10f, "Floating/pulse cycle in seconds.");
            PulseStrength = Number(file, "PulseStrength", 0.08f, 0f, 0.25f, "Relative glow opacity variation, without flashes.");
        }

        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            file.Bind(Section, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
