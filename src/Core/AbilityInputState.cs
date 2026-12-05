namespace ReddeqsUtilitySorcery.Core
{
    // Character-state gate for deliberate casts. Keep GUI, progression and
    // automatic/passive effects separate: a seated player may still open Trance.
    internal static class AbilityInputState
    {
        internal static bool CanCast(Player player) => player && PermitsCast(
            player.IsDead(), player.IsTeleporting(), player.InCutscene(), player.IsAttached(),
            player.IsSitting(), player.IsStaggering(), player.InAttack(), player.InDodge());

        internal static bool PermitsCast(bool dead, bool teleporting, bool cutscene, bool attached,
            bool sitting, bool staggering, bool attacking, bool dodging) =>
            !dead && !teleporting && !cutscene && !attached && !sitting && !staggering && !attacking && !dodging;

        // Furniture seats attach the player, so attachment must NOT block Trance.
        internal static bool CanEnterTrance(Player player) => player && player.IsSitting()
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
            && !player.IsStaggering() && !player.InAttack() && !player.InDodge();
    }
}
