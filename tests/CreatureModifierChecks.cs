using System;
using ReddeqsUtilitySorcery.CreatureModifiers;

internal static class CreatureModifierChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const int future = 1 << 10;
        var flags = CreatureModifierRules.Set(future, CreatureModifier.Shifted, true);
        check(CreatureModifierRules.Has(flags, CreatureModifier.Shifted), "Shifted attaches to an existing modifier mask");
        check(CreatureModifierRules.Set(flags, CreatureModifier.Shifted, true) == flags, "adding twice is idempotent");
        check(CreatureModifierRules.Set(flags, CreatureModifier.Shifted, false) == future, "removal retains other, even unknown, modifier bits");
        check(CreatureModifierRules.Set(flags, (CreatureModifier)future, false) == flags, "unknown modifier cannot be assigned or removed");
        check(!CreatureModifierRules.Has(0, CreatureModifier.Shifted), "ordinary unmarked creatures receive no Shifted behavior");
        check(CreatureModifierRules.Choose(false, 2, 0) == CreatureShiftDirection.Retreat, "combat creature can break close distance");
        check(CreatureModifierRules.Choose(false, 5, 0) == CreatureShiftDirection.None, "normal spacing leaves vanilla AI in control");
        check(CreatureModifierRules.Choose(false, 13, 0) == CreatureShiftDirection.Approach, "combat creature can shorten distance");
        check(CreatureModifierRules.Choose(false, 25, 0) == CreatureShiftDirection.None, "out-of-range target cannot trigger Shift");
        check(CreatureModifierRules.Choose(true, 5, 0) == CreatureShiftDirection.Retreat, "fleeing animal only retreats");
        check(CreatureModifierRules.Choose(true, 15, 0) == CreatureShiftDirection.None, "fleeing animal never approaches its threat");
        check(CreatureModifierRules.Choose(false, 13, 4) == CreatureShiftDirection.None, "targets on different elevation do not trigger Shift");
        check(CreatureModifierRules.Choose(false, float.NaN, 0) == CreatureShiftDirection.None, "nonfinite target coordinates are rejected");
        check(CreatureModifierRules.Improves(CreatureShiftDirection.Approach, 13, 5), "approach candidate closes the gap");
        check(!CreatureModifierRules.Improves(CreatureShiftDirection.Approach, 13, 1), "approach cannot land on the target");
        check(!CreatureModifierRules.Improves(CreatureShiftDirection.Approach, 13, 14), "detour cannot move in the wrong direction");
        check(CreatureModifierRules.Improves(CreatureShiftDirection.Retreat, 2, 8), "retreat candidate increases the gap");
        check(!CreatureModifierRules.Improves(CreatureShiftDirection.Retreat, 2, 2.5f), "negligible retreat is rejected");
        long stamp = 100 * TimeSpan.TicksPerSecond;
        check(CreatureModifierRules.Ready(0, stamp), "no cooldown on a never-shifted creature");
        check(!CreatureModifierRules.Ready(stamp, stamp + 9 * TimeSpan.TicksPerSecond), "replicated timestamp preserves cooldown across ownership changes");
        check(CreatureModifierRules.Ready(stamp, stamp + 10 * TimeSpan.TicksPerSecond), "cooldown expires after ten seconds");
        check(!CreatureModifierRules.Ready(stamp, stamp - 1), "future timestamp cannot trigger another cast");
        check(CreatureModifierRules.Fresh(stamp, stamp + TimeSpan.TicksPerSecond), "recent receipt can play visual effect");
        check(!CreatureModifierRules.Fresh(stamp, stamp + 3 * TimeSpan.TicksPerSecond), "old receipts never replay on load");
    }
}
