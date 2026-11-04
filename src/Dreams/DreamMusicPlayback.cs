namespace ReddeqsUtilitySorcery.Dreams
{
    // Session ownership survives floor replacement, including loading and silent fallback.
    internal sealed class DreamMusicPlayback
    {
        internal bool Owned { get; private set; }
        internal bool Playing { get; private set; }
        internal bool Update(bool active, bool ready, bool nativeStopped)
        {
            if (active) { Owned = true; Playing = ready; }
            else { Playing = false; if (nativeStopped) Owned = false; }
            return Owned;
        }
        internal void Clear() { Owned = Playing = false; }
    }
}
