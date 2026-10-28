using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class RecallDropAttempt
    {
        public static T Execute<T>(RecallState state, Func<T> create, Action<T> observe, Action release, Action<Exception> report)
        {
            if (state == null) return create();
            // A nested callback must neither spawn nor release the outer attempt.
            if (!state.TryBeginDrop()) return default;
            try
            {
                T result;
                try { result = create(); }
                catch (Exception error) { RecallTransferTransaction.Report(report, error); throw; }
                try { observe(result); }
                catch (Exception error) { RecallTransferTransaction.Report(report, error); }
                return result;
            }
            finally
            {
                if (state.Phase == RecallPhase.Thrown) state.MoveTo(RecallPhase.Cancelled);
                try { release(); }
                catch (Exception error) { RecallTransferTransaction.Report(report, error); }
            }
        }
    }
}
