using System;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    internal enum EntanglementWorldResult { Rejected, Committed, Uncertain }

    // One writer, two existing world objects. Reservation blocks pickup and
    // ownership changes. An uncertain publish is withdrawn BEFORE restoring
    // the consumed second form. Once finalization begins, never roll back:
    // the second object may already have been scheduled for destruction.
    internal static class EntanglementWorldTransaction
    {
        internal static EntanglementWorldResult Execute(Action reserve, Action consumeSecond,
            Action publishFirst, Action finalize, Action withdrawFirst, Action restoreSecond,
            Action releaseRollback, Action cleanup, Action<Exception> report)
        {
            void Report(Exception error)
            {
                try { report(error); } catch { }
            }
            try { reserve(); consumeSecond(); publishFirst(); }
            catch (Exception error)
            {
                Report(error);
                try { withdrawFirst(); restoreSecond(); releaseRollback(); }
                catch (Exception rollback) { Report(rollback); return EntanglementWorldResult.Uncertain; }
                return EntanglementWorldResult.Rejected;
            }
            try { finalize(); }
            catch (Exception error) { Report(error); return EntanglementWorldResult.Uncertain; }
            try { cleanup(); }
            catch (Exception error) { Report(error); }
            return EntanglementWorldResult.Committed;
        }
    }
}
