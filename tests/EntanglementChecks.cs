using System;
using ReddeqsUtilitySorcery.Abilities.Entanglement;

internal static class EntanglementChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var values = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(ReddeqsUtilitySorcery.Core.AbilityIds.Entanglement, null, 0, 100);
        check(Math.Abs(values.Cost - 3.2f) < .001f && values.Range == 5f, "Entanglement uses native skill discount and a bounded selection range");
        // Inspect the shipped assembly: the visual rig must never construct
        // a native gameplay actor or invoke Instantiate on a live prefab.
        using (var module = Mono.Cecil.ModuleDefinition.ReadModule(typeof(EntanglementTransformState).Assembly.Location))
        {
            var visual = module.GetType("ReddeqsUtilitySorcery.Effects.EntanglementPhantomVisual");
            bool forbidden = false;
            foreach (var method in visual.Methods)
                if (method.HasBody)
                    foreach (var instruction in method.Body.Instructions)
                        if (instruction.Operand is Mono.Cecil.MethodReference call)
                        {
                            if (call.Name == "Instantiate") forbidden = true;
                            if (call.Name == "AddComponent" && call is Mono.Cecil.GenericInstanceMethod generic)
                                foreach (var type in generic.GenericArguments)
                                    if (type.FullName != "UnityEngine.Animator" && type.FullName != "UnityEngine.MeshFilter"
                                        && type.FullName != "UnityEngine.MeshRenderer" && type.FullName != "UnityEngine.SkinnedMeshRenderer")
                                        forbidden = true;
                        }
            check(!forbidden, "Entanglement animated phantom creates only visual components, never a cloned gameplay actor");
        }
        check(EntanglementCombatSession.ContractAvailable, "Entanglement real attack window fields and weapon anchor exist");
        check(EntanglementAttackTimeline.IsHit("Hit") && EntanglementAttackTimeline.IsHit("OnAttackTrigger")
            && !EntanglementAttackTimeline.IsHit("TrailOn"), "Entanglement uses native damage animation events, not trail events");
        check(EntanglementAttackTimeline.Normalize("Sword_Swing 0") == "swordswing0", "Entanglement normalizes exact clip identity without fuzzy matching");
        check(EntanglementCombatSession.WithinWindow(false)
            && !EntanglementCombatSession.WithinWindow(true),
            "Entanglement accepts the whole live native attack but never a consumed swing");
        check(EntanglementAttackTimeline.VerifiedClipName("swing_longsword0") == "Attack1"
            && EntanglementAttackTimeline.VerifiedClipName("greatsword0") == "Greatsword BaseAttack (1)"
            && EntanglementAttackTimeline.VerifiedClipName("unknown0") == null,
            "Entanglement resolves the exact live-verified sword clips without arbitrary fuzzy matches");
        var ordinary = (Attack)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Attack));
        ordinary.m_attackType = Attack.AttackType.Horizontal;
        ordinary.m_selfDamage = 1;
        ordinary.m_harvest = true;
        ordinary.m_snowShovel = true;
        ordinary.m_consumeItem = true;
        ordinary.m_attach = true;
        check(EntanglementNativeMelee.Supported(ordinary), "Entanglement does not reject native melee attacks because of gameplay flags");
        var detached = ordinary.Clone();
        EntanglementNativeMelee.IsolateActorSideEffects(detached);
        check(ordinary.m_attach && !detached.m_attach && detached.m_snowShovel && detached.m_harvest,
            "Entanglement isolates only actor attachment on the detached attack and preserves native template flags");
        ordinary.m_attackType = Attack.AttackType.Projectile;
        check(!EntanglementNativeMelee.Supported(ordinary), "Entanglement distinguishes unimplemented attack backend from gameplay restrictions");
        check(!EntanglementCombatSession.DeferNextAttack(false, false, false)
            && EntanglementCombatSession.DeferNextAttack(true, false, false)
            && !EntanglementCombatSession.DeferNextAttack(true, false, true)
            && !EntanglementCombatSession.DeferNextAttack(true, true, false),
            "Entanglement allows all combo starts until the phantom finishes, defers only handover, and releases on commit/cancel");
        var independent = new EntanglementTransformState();
        independent.TryBegin(true, 1, true, out var operation);
        independent.TryStartPhantom(operation);
        check(independent.TryFinishPhantomAttack(operation) && independent.Phase == EntanglementTransformPhase.PhantomAttack
            && !independent.TryClaimSwitch(operation),
            "Entanglement waits at the completed phantom pose until the player's current swing ends");
        check(independent.TryFinishPlayerAttack(operation) && independent.TryClaimSwitch(operation)
            && independent.TryComplete(operation),
            "Entanglement commits at the next equip-safe gap, regardless of earlier player combo swings");
        var visualId = Guid.NewGuid();
        var frame = new EntanglementVisualFrame(visualId, "THSwordKrom", "Greatsword BaseAttack (1)", 100000000, .604f, .25f, 90f);
        check(EntanglementVisualFrame.TryDecode(frame.Encode(), out var decodedFrame)
            && decodedFrame.Operation == visualId && decodedFrame.Prefab == frame.Prefab && decodedFrame.Clip == frame.Clip
            && decodedFrame.Time == frame.Time && decodedFrame.Merge == frame.Merge && decodedFrame.Yaw == frame.Yaw,
            "Entanglement cosmetic frame round trips independently of culture");
        check(frame.Fresh(frame.Stamp + EntanglementVisualFrame.Lifetime)
            && !frame.Fresh(frame.Stamp + EntanglementVisualFrame.Lifetime + 1)
            && !frame.Fresh(1), "Entanglement cosmetic frames expire and reject excessive clock skew");
        check(!EntanglementVisualFrame.TryDecode(new string('x', 513), out _)
            && !EntanglementVisualFrame.TryDecode(frame.Encode().Replace("|0.604|", "|NaN|"), out _)
            && !new EntanglementVisualFrame(visualId, "bad|name", "clip", 1, 0f, 0f, 0f).Valid,
            "Entanglement remote frames reject oversized, malformed and nonfinite inputs");
        var strike = new EntanglementNativeMelee.Strike();
        check(strike.TryClaim() && strike.Claimed && !strike.TryClaim(), "Entanglement native strike is claimed before execution and cannot be retried");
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
