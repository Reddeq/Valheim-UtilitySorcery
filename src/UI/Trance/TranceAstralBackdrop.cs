using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Used only by Astral Trance. The regular Trance keeps its original
    // translucent backdrop and mist behavior.
    internal sealed class TranceAstralBackdrop : MonoBehaviour
    {
        private static readonly Color FogColor = new Color(.38f, .46f, .51f, 1f);
        internal const float OpaqueAfterSeconds = .68f;
        private Image background;
        private float started;

        internal void Initialize(Image image)
        {
            background = image;
            started = Time.unscaledTime;
            Apply(0f);
        }

        // All ordinary world pixels, including the HUD behind this Jotunn
        // canvas, are completely hidden once the dive has finished.
        internal static float Opacity(float elapsed)
        {
            var t = Mathf.Clamp01(elapsed / OpaqueAfterSeconds);
            return Mathf.Lerp(.78f, 1f, Mathf.SmoothStep(0f, 1f, t));
        }

        private void Update() => Apply(Time.unscaledTime - started);

        private void Apply(float elapsed)
        {
            if (!background) return;
            var color = FogColor;
            color.a = Opacity(elapsed);
            background.color = color;
            background.raycastTarget = false;
        }
    }
}
