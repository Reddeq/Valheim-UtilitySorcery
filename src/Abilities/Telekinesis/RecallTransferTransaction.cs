using System;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Inventory.Changed can throw after the native insertion has already committed.
    // Resolve that exact-reference receipt before deciding whether to restore the world.
    public static class RecallTransferTransaction
    {
        public static bool Execute(Action reserveWorld,Func<bool> insert,Func<bool> containsOriginal,
            Action restoreWorld,Action finishWorld,Action<Exception> report)
        {
            var committed=false;
            try { reserveWorld(); committed=insert(); }
            catch(Exception error) { report(error); }
            finally
            {
                committed=committed||containsOriginal();
                try { if(committed)finishWorld(); else restoreWorld(); }
                catch(Exception error) { report(error); }
            }
            return committed;
        }
    }
}
