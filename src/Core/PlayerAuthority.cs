namespace ReddeqsUtilitySorcery.Core
{
    internal static class PlayerAuthority
    {
        // A server can own a remote representation without owning its character inventory.
        // Both identities are required before gameplay mutation or publishing Focus state.
        internal static bool IsLocalOwner(Player player)
        {
            if (!player || player != Player.m_localPlayer) return false;
            var view = player.GetComponent<ZNetView>();
            return view && view.IsValid() && view.IsOwner();
        }

        internal static bool IsWorldReady => Game.instance
            && !Game.instance.WaitingForRespawn() && !Game.instance.IsShuttingDown();
    }
}
