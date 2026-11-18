using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class SorcerersMarkVisualConfig
    {
        // Default pale-blue rune shared by the character mark and Trance.
        internal static readonly Color DefaultMarkTint = new Color(.6f, .85f, 1f, 1f);
        private const string Section = SorceryConfigSections.SorcerersMarkVisual;
        internal ConfigEntry<float> MarkOffsetX { get; }
        internal ConfigEntry<float> MarkOffsetY { get; }
        internal ConfigEntry<float> MarkOffsetZ { get; }
        internal ConfigEntry<float> MarkScale { get; }
        internal Vector3 Offset => new Vector3(MarkOffsetX.Value, MarkOffsetY.Value, MarkOffsetZ.Value);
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
            // Retire the old hand-relative Offset; keeping its saved value would place the rune in the chest.
            const string placement = SorceryConfigSections.SorcerersMarkVisual;
            MarkOffsetX = file.Bind(placement, "OffsetX", -0.38f,
                "Metres along upper-torso local X: negative is left. Client-local; applies live after config reload.");
            MarkOffsetY = file.Bind(placement, "OffsetY", 0.19f,
                "Metres along upper-torso local Y: positive is up. Default places the rune above the left shoulder.");
            MarkOffsetZ = file.Bind(placement, "OffsetZ", -0.12f,
                "Metres along upper-torso local Z: negative is behind the character, toward the usual third-person camera.");
            MarkScale = file.Bind(placement, "Scale", 1f,
                new ConfigDescription("Rune size multiplier, including glow and cast pulses. Applies live after config reload.",
                    new AcceptableValueRange<float>(0.1f, 5f)));
            Rotation = file.Bind(Section, "Rotation", Vector3.zero,
                "Euler degrees relative to the camera-facing rune plane.");
            Size = Number(file, "Size", 0.15f, 0.03f, 0.5f, "Rune plane size in metres.");
            Color = file.Bind(Section, "Color", DefaultMarkTint,
                "Rune tint and main opacity (RGBA). Pale blue by default.");
            GlowOpacity = Number(file, "GlowOpacity", 0.12f, 0f, 0.5f, "Faint enlarged rune opacity; no Bloom or PointLight required.");
            GlowScale = Number(file, "GlowScale", 1.18f, 1f, 1.5f, "Glow plane size relative to the main rune.");
            BobAmplitude = Number(file, "BobAmplitude", 0.015f, 0f, 0.05f, "Floating amplitude in metres along the upper-torso attachment's local up axis.");
            BobPeriod = Number(file, "BobPeriod", 2.5f, 0.5f, 10f, "Floating/pulse cycle in seconds.");
            PulseStrength = Number(file, "PulseStrength", 0.08f, 0f, 0.25f, "Relative glow opacity variation, without flashes.");
        }

        private static ConfigEntry<float> Number(ConfigFile file, string key, float value, float min, float max, string help) =>
            file.Bind(Section, key, value, new ConfigDescription(help, new AcceptableValueRange<float>(min, max)));
    }
}
