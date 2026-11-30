namespace ReddeqsUtilitySorcery.Abilities
{
    // Pure local UI clock. No progression, casting, or network state.
    internal sealed class SorceryActivityTracker
    {
        private float lastAction = float.NegativeInfinity;
        private bool wasActive;
        internal void Touch(float now) => lastAction = now;
        internal void Reset() { lastAction = float.NegativeInfinity; wasActive = false; }
        internal bool IsActive(float now, float duration, bool session, bool useActivityTimer = false)
        {
            if (session || wasActive) Touch(now);
            wasActive = session;
            // Keep tracking sessions even in always-on mode, so toggling the timer
            // back on immediately uses actual recent activity rather than a stale clock.
            return !useActivityTimer || session || now - lastAction < duration;
        }
    }
}
