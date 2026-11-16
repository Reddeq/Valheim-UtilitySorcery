namespace ReddeqsUtilitySorcery.Dreams
{
    // Session ownership survives floor replacement, including loading and silent fallback.
    internal enum DreamMusicSelection { Keep, CancelPending, Queue }
    internal sealed class DreamMusicPlayback
    {
        internal bool Owned { get; private set; }
        internal bool Playing { get; private set; }
        internal bool IntroCompleted { get; private set; }
        private bool introStarted;
        internal bool AdvanceIntro(bool active, bool introAttached, bool sourcePlaying, bool transitioning)
        {
            if (!active) { introStarted = IntroCompleted = false; return false; }
            if (IntroCompleted || !introAttached) return false;
            if (sourcePlaying) introStarted = true;
            if (!introStarted || sourcePlaying || transitioning) return false;
            IntroCompleted = true;
            return true;
        }
        internal bool Update(bool active, bool ready, bool nativeStopped)
        {
            if (active) { Owned = true; Playing = ready; }
            else { Playing = false; if (nativeStopped) Owned = false; }
            return Owned;
        }
        internal static DreamMusicSelection Select(bool currentMatches, bool queuedMatches, bool hasQueued, bool stopping)
            => currentMatches && (stopping || hasQueued && !queuedMatches) ? DreamMusicSelection.CancelPending
                : !currentMatches && !queuedMatches ? DreamMusicSelection.Queue : DreamMusicSelection.Keep;
        internal void Clear() { Owned = Playing = introStarted = IntroCompleted = false; }
    }
}
