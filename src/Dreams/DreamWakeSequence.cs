using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Owned by the run manager, never by the disposable room visual.
    internal sealed class DreamWakeSequence
    {
        internal const float Duration = 1.5f;
        internal bool Active { get; private set; }
        private float started;
        internal bool Begin(float now)
        {
            if (Active) return false;
            started = now; Active = true; return true;
        }
        internal float Elapsed(float now) => Math.Max(0, now - started);
        internal bool Ready(float now, bool visualAlive) => Active && (!visualAlive || Elapsed(now) >= Duration);
        internal static float Angle(float elapsed)
        {
            float t = Math.Max(0, Math.Min(Duration, elapsed));
            return 720 * t * t; // Constant acceleration, ending at six turns/second.
        }
        internal void Clear() => Active = false;
    }
}
