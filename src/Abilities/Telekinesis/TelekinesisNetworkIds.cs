namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisNetworkIds
    {
        // Native PrivateArea per-player keys, verified in GetPermittedPlayers.
        internal const string WardPlayerPrefix = "pu_id";
    }
    internal enum TelekinesisMessage { Hello, Acquire, Prepared, Heartbeat, Launch, Launched, Release, Impact, Receipt,
        Welcome, Lease, Prepare, ApplyDamage, Result, Reject, QuickAcquire, QuickPrepare, NearImpact, NearResult, Suspend, Resume, ResumeResult,
        InventoryRequest, InventoryPermit, InventoryAcquire, InventoryResolved, InventoryCancel,
        LaunchCharge, LaunchCharged, SplitPrepare, SplitPrepared,
        CreatureForceRequest, CreatureForceApply, CreatureForceReceipt, CreatureForceResult, CreatureForceVfx,
        LivingRagdollFrame, LivingRagdollEnd, LivingRagdollRecover }
}
