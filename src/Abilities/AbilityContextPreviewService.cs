using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Abilities.Shift;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities
{
    internal readonly struct AbilityContextPreview
    {
        internal readonly bool Ready, Active;
        internal readonly string Primary, Alternative;
        internal AbilityContextPreview(bool ready, bool active, string primary = null, string alternative = null)
        { Ready = ready; Active = active; Primary = primary; Alternative = alternative; }
    }

    // Only read-only predicates and the same targeting/gesture rules as execution.
    // Preview is advisory: authority and all costs are rechecked on actual use.
    internal static class AbilityContextPreviewService
    {
        internal static AbilityContextPreview Resolve(Player player, IUtilityAbility ability, IAbilitySession session, bool ready)
        {
            if (ability is TelekinesisAbility telekinesis)
            {
                var network = TelekinesisNetworkManager.Current;
                if (!network || !network.Ready || !network.Config.Enabled.Value) return default;
                var suspension = SuspensionService.Current;
                var quick = QuickThrowService.Current;
                var suspendAvailable = suspension && suspension.Available(player);
                var held = session as TelekinesisSession;
                var primary = (string)null;
                var alternative = (string)null;
                bool creature = false;
                if (session == null)
                {
                    if (network.CreatureForce.Preview(player, false, out creature)) primary = ModifierIds.Push;
                    if (network.CreatureForce.Preview(player, true, out _)) alternative = ModifierIds.Pull;
                }
                var hold = SuspensionRules.HoldAction(suspendAvailable, held != null, session != null,
                    suspendAvailable && session == null && suspension.HasAimed(player), quick?.Available(player) == true);
                if (primary == null && !creature)
                {
                    if (hold == SuspensionHoldAction.Suspend && held.CanPreviewSuspend()) primary = ModifierIds.Suspension;
                    else if (hold == SuspensionHoldAction.Release) primary = ModifierIds.Suspension;
                    else if (hold == SuspensionHoldAction.QuickThrow && quick.CanPreview(player)) primary = ModifierIds.QuickThrow;
                }
                return new AbilityContextPreview(session == null && ready && !creature && telekinesis.PreviewTarget(player, out _).Success,
                    session != null, primary, alternative);
            }
            if (ability is ShiftAbility shift)
            {
                if (session != null) return new AbilityContextPreview(false, true);
                if (!ready) return default;
                return new AbilityContextPreview(shift.PreviewOrdinary(player), false,
                    shift.PreviewOffensive(player) ? ModifierIds.OffensiveShift : null,
                    shift.PreviewVertical(player) ? ModifierIds.AirShift : null);
            }
            // Targetless abilities have no Ready glow; sustained use still glows.
            return new AbilityContextPreview(false, session != null);
        }
    }
}
