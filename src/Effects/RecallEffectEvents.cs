using System;

namespace ReddeqsUtilitySorcery.Effects
{
    // The inventory transaction may synchronously disable the world item. Defer that
    // cosmetic cancellation until its result is known, so a real catch is never lost.
    internal sealed class RecallEffectEvents
    {
        private readonly Action<AbilityEffectKind> publish;
        private bool started, finished, transferring;
        internal RecallEffectEvents(Action<AbilityEffectKind> publish) { this.publish = publish; }
        internal void Start()
        {
            if (started || finished) return;
            started = true; publish(AbilityEffectKind.RecallReturnStarted);
        }
        internal void BeginTransfer() { transferring = true; }
        internal void Transferred(bool recovered) { transferring = false; Finish(recovered); }
        internal void Cancel() { if (!transferring) Finish(false); }
        private void Finish(bool caught)
        {
            if (finished) return;
            finished = true;
            if (started) publish(caught ? AbilityEffectKind.RecallCaught : AbilityEffectKind.RecallCancelled);
        }
    }
}
