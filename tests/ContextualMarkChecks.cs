using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

internal static class ContextualMarkChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var pixels = new Color32[25];
        pixels[12] = new Color32(255, 255, 255, 255);
        var outlined = MarkContextOutline.Build(pixels, 5, 5, 1);
        check(outlined[12].r == 255 && outlined[12].a == 255, "Context: high-contrast outline preserves opaque glyph");
        check(outlined[11].a >= 220 && outlined[11].r < 20 && outlined[0].a == 0,
            "Context: outline adds a dark edge without a background");
        check(pixels[11].a == 0 && Math.Abs(MarkContextLayout.CenterOffset(.85f) - 1.045f) < .001f,
            "Context: source untouched and larger symbols clear the Mark");
        var always = new SorceryActivityTracker();
        check(always.IsActive(0, 60, false) && always.IsActive(600, 60, false),
            "Context: default always-on mode needs no prior sorcery and never times out");
        check(!always.IsActive(600, 60, false, true), "Context: enabling timer does not invent activity");
        always.Touch(610);
        check(always.IsActive(620, 60, false) && always.IsActive(620, 60, false, true),
            "Context: timer can be enabled live using recent manual activity");
        check(always.IsActive(700, 60, false) && !always.IsActive(700, 60, false, true),
            "Context: optional timer still expires independently of default mode");
        always.IsActive(800, 60, true);
        always.IsActive(900, 60, false);
        check(always.IsActive(950, 60, false, true) && !always.IsActive(960, 60, false, true),
            "Context: always-on mode preserves session release tracking for optional timer");
        var clock = new SorceryActivityTracker();
        check(!clock.IsActive(0, 60, false, true), "Context: initially dormant");
        clock.Touch(10);
        check(clock.IsActive(69.99f, 60, false, true) && !clock.IsActive(70, 60, false, true), "Context: sixty seconds from manual input");
        clock.Touch(100);
        check(clock.IsActive(159, 60, false, true), "Context: new input renews window");
        check(clock.IsActive(200, 60, true, true) && clock.IsActive(500, 60, true, true), "Context: sustained session stays active");
        check(clock.IsActive(501, 60, false, true) && !clock.IsActive(561, 60, false, true), "Context: full window after release");
        clock.Reset();
        check(!clock.IsActive(600, 60, false, true), "Context: world reset clears activity");
        var preview = new AbilityContextPreview(false, false, ModifierIds.Push, ModifierIds.Pull, ModifierIds.QuickThrow);
        check(!preview.Ready && preview.Primary == ModifierIds.Push && preview.Alternative == ModifierIds.Pull
            && preview.Hold == ModifierIds.QuickThrow, "Context: Push, Pull and Quick Throw occupy three independent slots");
        check(default(AbilityContextPreview).Hold == null, "Context: empty preview clears the hold slot");
        check(!AbilityContextPreviewService.ShowAlternate(false, false, false)
            && AbilityContextPreviewService.ShowAlternate(false, true, false)
            && !AbilityContextPreviewService.ShowPrimary(false, true)
            && AbilityContextPreviewService.ShowPrimary(false, false),
            "Context: keyboard alternate replaces primary only while its modifier is held");
        check(!AbilityContextPreviewService.ShowAlternate(true, true, false)
            && AbilityContextPreviewService.ShowAlternate(true, false, true)
            && AbilityContextPreviewService.ShowPrimary(true, false),
            "Context: gamepad alternate is offered only during its accepted chord, without hiding the available tap");
        var upper = MarkContextLayout.Position(MarkContextSlot.Primary, .85f);
        var lower = MarkContextLayout.Position(MarkContextSlot.Alternative, .85f);
        var left = MarkContextLayout.Position(MarkContextSlot.Hold, .85f);
        check(upper.x == 0f && upper.y > 0f && lower.x == 0f && lower.y == -upper.y
            && left.x == -upper.y && left.y == 0f, "Context: hold is left of the Mark, tap above and alternate below");
        check(MarkContextLayout.Position(MarkContextSlot.Hold, 1.5f).x < left.x,
            "Context: larger hold symbols move further left to preserve clearance");
        check(SuspensionRules.HoldAction(true, true, true, false, true) == SuspensionHoldAction.Suspend, "Context: held suspension wins quick throw");
        check(SuspensionRules.HoldAction(true, false, false, true, true) == SuspensionHoldAction.Release, "Context: aimed suspension wins quick throw");
    }
}
