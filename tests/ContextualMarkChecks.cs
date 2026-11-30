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
        check(pixels[11].a == 0 && Math.Abs(MarkContextSymbol.CenterOffset(.85f) - 1.045f) < .001f,
            "Context: source untouched and larger symbols clear the Mark");
        var clock = new SorceryActivityTracker();
        check(!clock.IsActive(0, 60, false), "Context: initially dormant");
        clock.Touch(10);
        check(clock.IsActive(69.99f, 60, false) && !clock.IsActive(70, 60, false), "Context: sixty seconds from manual input");
        clock.Touch(100);
        check(clock.IsActive(159, 60, false), "Context: new input renews window");
        check(clock.IsActive(200, 60, true) && clock.IsActive(500, 60, true), "Context: sustained session stays active");
        check(clock.IsActive(501, 60, false) && !clock.IsActive(561, 60, false), "Context: full window after release");
        clock.Reset();
        check(!clock.IsActive(600, 60, false), "Context: world reset clears activity");
        var preview = new AbilityContextPreview(false, false, ModifierIds.Push, ModifierIds.Pull);
        check(!preview.Ready && preview.Primary == ModifierIds.Push && preview.Alternative == ModifierIds.Pull, "Context: modifier slots independent of base readiness");
        check(SuspensionRules.HoldAction(true, true, true, false, true) == SuspensionHoldAction.Suspend, "Context: held suspension wins quick throw");
        check(SuspensionRules.HoldAction(true, false, false, true, true) == SuspensionHoldAction.Release, "Context: aimed suspension wins quick throw");
    }
}
