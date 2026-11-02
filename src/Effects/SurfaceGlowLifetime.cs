using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Effects
{
    // Pure presentation state. A handle removes only its own reason, never another operation.
    internal sealed class SurfaceGlowLifetime
    {
        private readonly HashSet<object> reasons = new HashSet<object>();
        private float flashUntil = float.NegativeInfinity;
        private float fadeSeconds = 0.3f;
        internal float Alpha { get; private set; }
        internal bool Finished => reasons.Count == 0 && Alpha <= 0 && float.IsNegativeInfinity(flashUntil);
        internal int Reasons => reasons.Count;
        internal void Begin(object reason) { reasons.Add(reason); fadeSeconds = 0.3f; }
        internal void End(object reason, bool fast = false)
        {
            if (!reasons.Remove(reason)) return;
            if (reasons.Count == 0) fadeSeconds = fast ? 0.18f : 0.3f;
        }
        internal void Flash(float now)
        {
            Alpha = 1;
            flashUntil = Math.Max(flashUntil, now + 0.1f);
            fadeSeconds = 0.18f;
        }
        internal void Tick(float now, float delta)
        {
            if (now >= flashUntil) flashUntil = float.NegativeInfinity;
            var on = reasons.Count > 0 || !float.IsNegativeInfinity(flashUntil);
            var step = Math.Max(0, delta) / (on ? 0.25f : fadeSeconds);
            Alpha = on ? Math.Min(1, Alpha + step) : Math.Max(0, Alpha - step);
        }
    }
}
