using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;

internal static class ContextualMarkChecks
{
    internal static void Run(Action<bool,string> check)
    {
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
