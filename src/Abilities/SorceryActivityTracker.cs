namespace ReddeqsUtilitySorcery.Abilities
{
    // Pure local UI clock. No progression, casting, or network state.
    internal sealed class SorceryActivityTracker
    {
        private float lastAction = float.NegativeInfinity;
        private bool wasActive;
        internal void Touch(float now) => lastAction = now;
        internal void Reset() { lastAction = float.NegativeInfinity; wasActive = false; }
        internal bool IsActive(float now, float duration, bool session)
        {
            if (session || wasActive) Touch(now);
            wasActive = session;
            return session || now - lastAction < duration;
        }
    }
}
