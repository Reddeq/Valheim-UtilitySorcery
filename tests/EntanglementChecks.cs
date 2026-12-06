using System;
using ReddeqsUtilitySorcery.Abilities.Entanglement;

internal static class EntanglementChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var values = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(ReddeqsUtilitySorcery.Core.AbilityIds.Entanglement, null, 0, 100);
        check(Math.Abs(values.Cost - 3.2f) < .001f && values.Range == 5f, "Entanglement uses native skill discount and a bounded selection range");
        var state = new EntanglementTransformState();
        check(!state.TryBegin(true, 1, false, out _), "Entanglement rejects an ineligible activation");
        check(!state.TryBegin(true, 0, true, out _), "Entanglement requires a valid native attack serial");
        check(state.TryBegin(true, 1, true, out var first), "Entanglement starts one combat transform");
        check(!state.TryBegin(true, 2, true, out _), "Entanglement rejects concurrent transformations");
        check(!state.TryFinishPhantomAttack(first), "Entanglement cannot finish an unstarted phantom");
        check(state.TryStartPhantom(first) && !state.TryStartPhantom(first), "Entanglement claims phantom execution once");
        check(!state.TryClaimSwitch(first), "Entanglement cannot switch mid-attack");
        check(state.TryFinishPlayerAttack(first) && state.Phase == EntanglementTransformPhase.PhantomAttack,
            "Entanglement waits for the phantom after the player finishes");
        check(state.TryFinishPhantomAttack(first) && state.Phase == EntanglementTransformPhase.Merging,
            "Entanglement merges only when both attacks finish");
        check(state.TryClaimSwitch(first) && !state.TryClaimSwitch(first), "Entanglement claims a single form switch");
        check(!state.TryCancel(first), "Entanglement cannot discard an unresolved native commit");
        check(state.TryComplete(first) && state.Phase == EntanglementTransformPhase.Idle,
            "Entanglement releases the completed operation");
        check(!state.TryBegin(true, 1, true, out _), "Entanglement cannot repeat a consumed native attack");
        check(state.TryBegin(true, 2, true, out var second), "Entanglement allows the next native attack");
        check(!state.TryFinishPlayerAttack(first), "Entanglement ignores callbacks from earlier operations");
        check(state.TryStartPhantom(second) && state.TryFinishPhantomAttack(second)
            && state.Phase == EntanglementTransformPhase.PhantomAttack,
            "Entanglement also waits when the phantom finishes first");
        check(state.TryCancel(second) && !state.TryBegin(true, 2, true, out _),
            "Entanglement cancellation does not permit a second phantom in the same attack");
        check(!state.TryFinishPlayerAttack(second), "Entanglement ignores callbacks after cancellation");
        check(state.TryBegin(false, 0, true, out var normal) && !state.TryStartPhantom(normal)
            && state.TryClaimSwitch(normal) && state.TryComplete(normal),
            "Entanglement normal transformation switches without a phantom");
        check(state.TryBegin(false, 0, true, out var cancelled) && state.TryCancel(cancelled)
            && !state.TryClaimSwitch(cancelled),
            "Entanglement cancelled normal transformation cannot later switch forms");
    }
}
