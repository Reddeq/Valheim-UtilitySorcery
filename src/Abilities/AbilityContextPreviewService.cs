using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Abilities.Shift;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities
{
    internal readonly struct AbilityContextPreview
    {
        internal readonly bool Ready, Active;
        internal readonly string Primary, Alternative, Hold;
        internal AbilityContextPreview(bool ready, bool active, string primary = null, string alternative = null, string hold = null)
        { Ready = ready; Active = active; Primary = primary; Alternative = alternative; Hold = hold; }
    }

    // Only read-only predicates and the same targeting/gesture rules as execution.
    // Preview is advisory: authority and all costs are rechecked on actual use.
    internal sealed class AbilityContextPreviewService
    {
        private float nextQuick;
        private bool quickReady;
        // Nearby-world search is more expensive than a crosshair check. Sample at
        // most five times per second while its actual hold route is available.
        private bool QuickReady(Player player, QuickThrowService quick)
        {
            if (Time.unscaledTime >= nextQuick)
            {
                nextQuick = Time.unscaledTime + .2f;
                quickReady = quick.CanPreview(player);
            }
            return quickReady;
        }
        internal void Reset() { nextQuick = 0f; quickReady = false; }

        internal AbilityContextPreview Resolve(Player player, IUtilityAbility ability, IAbilitySession session, bool ready)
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
                    network.CreatureForce.PreviewBoth(player, out var push, out var pull, out creature);
                    if (push) primary = ModifierIds.Push;
                    if (pull) alternative = ModifierIds.Pull;
                }
                var hold = SuspensionRules.HoldAction(suspendAvailable, held != null, session != null,
                    suspendAvailable && session == null && suspension.HasAimed(player), quick?.Available(player) == true);
                // A creature under the crosshair consumes only the primary tap, not a hold.
                if (hold != SuspensionHoldAction.QuickThrow) Reset();
                string holdModifier = null;
                if (hold == SuspensionHoldAction.Suspend && held.CanPreviewSuspend()) holdModifier = ModifierIds.Suspension;
                else if (hold == SuspensionHoldAction.Release) holdModifier = ModifierIds.Suspension;
                else if (hold == SuspensionHoldAction.QuickThrow && QuickReady(player, quick)) holdModifier = ModifierIds.QuickThrow;
                return new AbilityContextPreview(session == null && ready && !creature && telekinesis.PreviewTarget(player, out _).Success,
                    session != null, primary, alternative, holdModifier);
            }
            Reset();
            if (ability is ShiftAbility shift)
            {
                if (session != null) return new AbilityContextPreview(false, true);
                if (!ready) return default;
                return new AbilityContextPreview(shift.PreviewOrdinary(player), false,
                    alternative: shift.PreviewVertical(player) ? ModifierIds.AirShift : null,
                    hold: shift.PreviewOffensive(player) ? ModifierIds.OffensiveShift : null);
            }
            // Targetless abilities have no Ready glow; sustained use still glows.
            return new AbilityContextPreview(false, session != null);
        }
    }
}
