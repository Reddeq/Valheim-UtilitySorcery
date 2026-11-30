using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Single timeline, sampled by the existing rune renderer. No competing coroutines.
    public sealed class MarkVisualController
    {
        private Color from = UnityEngine.Color.white, target = UnityEngine.Color.white, flash;
        private float transition, errorEnd, flashEnd, flashDuration, heldAt, releasedAt, releasedBrightness = 1f;
        private bool selected, holding;
        public Color BaseColor(float now) => UnityEngine.Color.Lerp(from, target, Mathf.SmoothStep(0f, 1f, (now - transition) / 0.25f));
        public void Select(Color color, float now)
        { from = selected ? BaseColor(now) : color; target = color; transition = now; selected = true; }
        public void Error(float now) { if (errorEnd <= now) errorEnd = now + 0.4f; }
        public void Flash(Color color, float now, float duration = 0.2f)
        { flash = color; flashDuration = duration; flashEnd = now + duration; }
        public void Hold(bool active, float now, float maximum = 2f)
        {
            if (holding == active) return;
            releasedBrightness = Brightness(now, maximum);
            holding = active;
            if (active) heldAt = now; else releasedAt = now;
        }
        public float Brightness(float now, float maximum)
        {
            maximum = Mathf.Max(1f, maximum);
            if (!holding) return Mathf.Lerp(releasedBrightness, 1f, Mathf.Clamp01((now - releasedAt) / 0.25f));
            var ramp = Mathf.Clamp01((now - heldAt) / 2.5f);
            return Mathf.Min(maximum, Mathf.Lerp(1f, maximum, ramp) * (1f - 0.025f * ramp * (1f + Mathf.Sin(now * 4f))));
        }
        internal bool HasTransient(float now) => errorEnd > now || flashEnd > now;
        public float VisualBrightness(float now, float maximum)
        {
            var value = Brightness(now, maximum);
            if (errorEnd > now) return Mathf.Lerp(value, 1.8f, Mathf.Clamp01((errorEnd - now) / 0.4f));
            if (flashEnd > now) return Mathf.Lerp(value, Mathf.Max(value, 2f), Mathf.Clamp01((flashEnd - now) / flashDuration));
            return value;
        }
        public Color Color(float now)
        {
            var current = BaseColor(now);
            if (flashEnd > now) current = UnityEngine.Color.Lerp(current, flash, Mathf.Clamp01((flashEnd - now) / flashDuration));
            if (errorEnd > now) current = UnityEngine.Color.Lerp(current, new Color(1f, 1f/3f, 1f/3f), Mathf.Clamp01((errorEnd - now) / 0.4f));
            return current;
        }
    }
}
