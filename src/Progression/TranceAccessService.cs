using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal sealed class TranceAccessService
    {
        private readonly SorceryPersistence persistence;
        private readonly ModConfig config;
        internal TranceAccessService(SorceryPersistence persistence, ModConfig config)
        { this.persistence = persistence; this.config = config; }
        internal bool IsTranceUnlocked(Player player) => persistence.IsTranceUnlocked(player);
        internal bool CanOpenTrance(Player player) => PlayerAuthority.IsLocalOwner(player)
            && PlayerAuthority.IsWorldReady && !player.IsDead() && !player.IsTeleporting()
            && !player.InCutscene() && player.IsSitting() && persistence.CanWrite(player)
            && !Dreams.DreamCharacterContext.IsDreamInventory(player) && Dreams.DreamRunManager.Current?.Active != true
            && (config.DebugMode.Value || IsTranceUnlocked(player));
        // Trusted assembly-only entry point. No RPC accepts an unlock source or a trance reward.
        internal bool UnlockTrance(Player player) => persistence.Update(player, data =>
        { if (data.TranceUnlocked) return false; data.TranceUnlocked = true; return true; });
    }
}
