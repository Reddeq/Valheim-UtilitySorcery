using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Cosmetic state held by the existing teleport service, not a second teleport.
    internal sealed class DreamCandleFade
    {
        internal const float Seconds = .15f;
        internal bool Active { get; private set; }
        private float started;
        private bool presented;
        internal bool Begin(float now)
        {
            if (Active) return false;
            started = now; presented = false; Active = true; return true;
        }
        internal float Alpha(float now) => Active ? Math.Max(0, Math.Min(1, (now - started) / Seconds)) : 0;
        internal bool ReadyToSend(float now)
        {
            if (!Active || Alpha(now) < 1) return false;
            if (presented) return true;
            presented = true; return false;
        }
        internal void Clear() => Active = false;
    }
}
