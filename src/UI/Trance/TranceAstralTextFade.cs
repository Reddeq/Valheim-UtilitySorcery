using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // A gentle glow-in of text after changing the selected rune. Transparent
    // CanvasGroup affects only this writing surface, not the 3D rune scene.
    internal sealed class TranceAstralTextFade : MonoBehaviour
    {
        internal const float FadeSeconds = .36f;
        private CanvasGroup group;
        private float start = -1f;

        internal void Initialize(CanvasGroup canvasGroup)
        {
            group = canvasGroup;
            Pulse();
        }

        internal static float Opacity(float elapsed)
        {
            float t = Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01(elapsed / FadeSeconds));
            return Mathf.Lerp(.2f, 1f, t);
        }

        internal void Pulse()
        {
            start = Time.unscaledTime;
            if (group) group.alpha = Opacity(0f);
        }

        private void Update()
        {
            if (group) group.alpha = Opacity(Time.unscaledTime - start);
        }
    }
}