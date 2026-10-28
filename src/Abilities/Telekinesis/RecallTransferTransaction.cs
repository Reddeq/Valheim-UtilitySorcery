using System;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Inventory.Changed can throw after the native insertion has already committed.
    // Resolve that exact-reference receipt before deciding whether to restore the world.
    public static class RecallTransferTransaction
    {
        // A failing logger must not replace a native exception or interrupt cleanup.
        public static void Report(Action<Exception> report, Exception error)
        {
            try { report(error); }
            catch (Exception loggingError)
            {
                try { System.Diagnostics.Trace.TraceError("Recall error: {0}; logger failed: {1}", error, loggingError); }
                catch (Exception) { /* Both logging sinks failed; cleanup still takes priority. */ }
            }
        }
        public static bool Execute(Action reserveWorld,Func<bool> insert,Func<bool> containsOriginal,
            Action restoreWorld,Action finishWorld,Action<Exception> report, Action uncertain = null, Func<bool> commitReceipt = null)
        {
            var committed=false; var insertStarted=false; var insertReturned=false; var known=false;
            try { reserveWorld(); insertStarted=true; committed=insert(); insertReturned=true; }
            catch(Exception error) { Report(report,error); }
            if (!committed && commitReceipt != null)
            {
                try { committed=commitReceipt(); }
                catch(Exception error) { Report(report,error); }
            }
            if(!committed && insertStarted)
            {
                try { committed=containsOriginal(); known=committed||insertReturned; }
                catch(Exception error) { Report(report,error); }
            }
            // A native throw plus an absent item is not proof: another callback
            // could already have moved it elsewhere. Never restore on uncertainty.
            known=known||committed||!insertStarted;
            try
            {
                if(committed)finishWorld();
                else if(known)restoreWorld();
                else
                {
                    Report(report,new InvalidOperationException("Recall inventory result is unknown; world receipt retained, automatic recovery suppressed."));
                    uncertain?.Invoke();
                }
            }
            catch(Exception error)
            {
                Report(report,error);
                if(!committed && known)
                {
                    try { uncertain?.Invoke(); }
                    catch(Exception holdError) { Report(report,holdError); }
                }
            }
            return committed;
        }
    }
}
