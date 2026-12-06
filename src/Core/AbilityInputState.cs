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

        // World interaction is not a cast; the ordinary attack/dodge animation
        // gate must not swallow a valid private encounter press. Keep hard
        // character-state restrictions and the caller's UI/focus checks.
        internal static bool CanInteract(Player player) => player && PermitsInteraction(
            player.IsDead(), player.IsTeleporting(), player.InCutscene(), player.IsAttached(),
            player.IsSitting(), player.IsStaggering());

        internal static bool PermitsInteraction(bool dead, bool teleporting, bool cutscene,
            bool attached, bool sitting, bool staggering) =>
            !dead && !teleporting && !cutscene && !attached && !sitting && !staggering;

        // Furniture seats attach the player, so attachment must NOT block Trance.
        internal static bool CanEnterTrance(Player player) => player && player.IsSitting()
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
            && !player.IsStaggering() && !player.InAttack() && !player.InDodge();
    }
}
