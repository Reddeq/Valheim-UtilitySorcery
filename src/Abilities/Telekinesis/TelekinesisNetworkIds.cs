namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisNetworkIds
    {
        internal const string Request = "reddeq.us.telekinesis.request.v1";
        internal const string Reply = "reddeq.us.telekinesis.reply.v1";
        internal const string Commit = "reddeq.us.telekinesis.commit.v1";
        // Native PrivateArea per-player keys, verified in GetPermittedPlayers.
        internal const string WardPlayerPrefix = "pu_id";
    }
    internal enum TelekinesisMessage { Hello, Acquire, Prepared, Heartbeat, Launch, Launched, Release, Impact, Receipt,
        Welcome, Lease, Prepare, ApplyDamage, Result, Reject }
}
