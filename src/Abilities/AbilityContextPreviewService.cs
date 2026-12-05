using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Abilities.Shift;
using UnityEngine;
using ReddeqsUtilitySorcery.Input;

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

        internal static bool ShowAlternate(bool gamepad, bool keyboardModifier, bool gamepadChord) =>
            gamepad ? gamepadChord : keyboardModifier;

        internal static bool ShowPrimary(bool gamepad, bool keyboardModifier) =>
            gamepad || !keyboardModifier;

        internal AbilityContextPreview Resolve(Player player, IUtilityAbility ability, IAbilitySession session, bool ready)
        {
            bool gamepad = SorceryInput.GamepadContext;
            bool padAlternate = SorceryInput.GamepadAlternateAvailable;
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
                    bool pullHeld = SorceryInput.PullModifierHeld;
                    network.CreatureForce.PreviewBoth(player, out var push, out var pull, out creature, out var consumesPull);
                    if (push && ShowPrimary(gamepad, pullHeld)) primary = ModifierIds.Push;
                    if (pull && ShowAlternate(gamepad, pullHeld, padAlternate)) alternative = ModifierIds.Pull;
                    if (!gamepad && pullHeld)
                    {
                        // Pull is an immediate chord, even if the cast is rejected.
                        // It consumes this input before any tap/hold route can start.
                        if (consumesPull)
                        {
                            Reset();
                            return new AbilityContextPreview(false, false, alternative: alternative);
                        }
                        creature = false; // Shift prevents the ordinary Push gesture.
                    }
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
                bool vertical = ShowAlternate(gamepad, SorceryInput.VerticalModifierHeld, padAlternate)
                    && shift.VerticalEnabled(player);
                bool verticalReady = vertical && shift.PreviewVertical(player);
                return new AbilityContextPreview((gamepad || !vertical) && shift.PreviewOrdinary(player), false,
                    alternative: verticalReady ? ModifierIds.AirShift : null,
                    hold: shift.PreviewOffensive(player) ? ModifierIds.OffensiveShift : null);
            }
            // Targetless abilities have no Ready glow; sustained use still glows.
            return new AbilityContextPreview(false, session != null);
        }
    }
}
