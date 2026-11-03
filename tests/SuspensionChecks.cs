using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using Jotunn;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Progression;

internal static class SuspensionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        for (var i = 0; i <= 4; i++)
        {
            check(SuspensionRules.Capacity(i * 30, 30) == i, "Suspension: exact reserve capacity " + i);
            check(SuspensionRules.AvailableMaximum(120, 30, i) == 120 - i * 30, "Suspension: independent additive reserve " + i);
        }
        check(SuspensionRules.Capacity(29.99f, 30) == 0 && SuspensionRules.Capacity(89.99f, 30) == 2,
            "Suspension: insufficient fractional maximum never rounds up");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1f })
            check(SuspensionRules.Capacity(invalid, 30) == 0 && SuspensionRules.Capacity(100, invalid) == 0,
                "Suspension: invalid resource values cannot grant objects " + invalid);
        check(SuspensionRules.Capacity(100, 0) == 0, "Suspension: invalid zero reserve cannot create unbounded leases");
        check(SuspensionRules.Capacity(120 - 20 - 10, 30) == 3, "Suspension: defensive and Recall reserves retain first priority");
        check(SuspensionRules.Capacity(80, 30) == 2 && SuspensionRules.Capacity(80, 40) == 2
            && SuspensionRules.Capacity(59, 30) == 1, "Suspension: food/config reductions compute the required remaining FIFO count");
        var a = -1f; var b = -1f;
        check(!SuspensionRules.RangeExpired(true, 0, 10, ref a) && a == 0, "Suspension: first out-of-range tick starts the timer even at time zero");
        check(!SuspensionRules.RangeExpired(true, 9.99f, 10, ref a), "Suspension: continuous range grace lasts the full ten seconds");
        check(!SuspensionRules.RangeExpired(true, 5, 10, ref b) && b == 5, "Suspension: second object has its own timer");
        check(SuspensionRules.RangeExpired(true, 10, 10, ref a) && !SuspensionRules.RangeExpired(true, 10, 10, ref b),
            "Suspension: only the first object expires at its boundary");
        check(!SuspensionRules.RangeExpired(false, 11, 10, ref b) && b == -1
            && !SuspensionRules.RangeExpired(true, 20, 10, ref b) && b == 20, "Suspension: return to range completely resets the timer");
        check(SuspensionRules.RangeExpired(true, 30, 10, ref b), "Suspension: later excursion receives its own full timeout");

        check(SuspensionRules.HoldAction(true, true, true, true, true) == SuspensionHoldAction.Suspend,
            "Suspension: ordinary held object takes priority over own suspension and Quick Throw");
        check(SuspensionRules.HoldAction(true, false, false, true, true) == SuspensionHoldAction.Release,
            "Suspension: own visible aimed object takes priority over Quick Throw");
        check(SuspensionRules.HoldAction(true, false, false, false, true) == SuspensionHoldAction.QuickThrow,
            "Suspension: all other available cases retain Quick Throw");
        check(SuspensionRules.HoldAction(false, false, false, true, true) == SuspensionHoldAction.QuickThrow,
            "Suspension: disabled modifier cannot release a suspended object");
        check(SuspensionRules.HoldAction(true, false, true, true, true) == SuspensionHoldAction.None,
            "Suspension: an existing quick session cannot trigger another action");
        var gesture = new AbilityHoldGesture();
        gesture.Press(0, 0.7f);
        check(gesture.Tick(false, true, 0.3f) == AbilityGestureAction.Tap, "Suspension: short release retains ordinary ability tap");
        gesture.Press(1, 0.7f);
        check(gesture.Tick(true, true, 1.7f) == AbilityGestureAction.Hold
            && gesture.Tick(true, true, 4) == AbilityGestureAction.None
            && gesture.Tick(false, true, 5) == AbilityGestureAction.None, "Suspension: success or rejection consumes one hold, including key-up");
        var state = new TelekinesisNetworkState();
        check(!state.Transition(TelekinesisPhase.Suspended), "Suspension: cannot bypass actual acquisition");
        state.Transition(TelekinesisPhase.Held);
        check(state.Transition(TelekinesisPhase.Suspended) && !state.Transition(TelekinesisPhase.Suspended)
            && !state.Transition(TelekinesisPhase.Launching) && !state.AcceptImpact(1), "Suspension: transfer occurs once and cannot authorize projectile damage");
        check(state.Transition(TelekinesisPhase.Released) && !state.Transition(TelekinesisPhase.Held), "Suspension: terminated lease cannot resume");
        var resumed = new TelekinesisNetworkState();
        resumed.Transition(TelekinesisPhase.Held); resumed.Transition(TelekinesisPhase.Suspended);
        check(resumed.Transition(TelekinesisPhase.Held) && !resumed.Transition(TelekinesisPhase.Held) && !resumed.AcceptImpact(1),
            "Suspension: reclaim returns directly to ordinary holding once without a release or projectile damage");
        check(resumed.Transition(TelekinesisPhase.Suspended) && resumed.Transition(TelekinesisPhase.Held)
            && resumed.Transition(TelekinesisPhase.Launching), "Suspension: reclaimed object can be suspended again or thrown normally");
        var resumeLocks = new TelekinesisReservationBook();
        resumeLocks.Reserve(1, "item", "suspended"); resumeLocks.ReleasePlayer(1, "suspended");
        check(!resumeLocks.ResumePlayer(1, "item", "wrong") && !resumeLocks.ResumePlayer(1, "missing", "suspended"),
            "Suspension: reclaim requires the exact existing object reservation");
        check(resumeLocks.ResumePlayer(1, "item", "suspended") && !resumeLocks.Reserve(2, "item", "foreign")
            && !resumeLocks.Reserve(1, "another", "other"), "Suspension: reclaim reserves only the holding slot and retains the exclusive object lock");
        check(!resumeLocks.ResumePlayer(1, "item", "suspended"), "Suspension: repeated reclaim cannot allocate a second active holding slot");
        resumeLocks.ReleasePlayer(1, "suspended"); resumeLocks.Reserve(1, "busy", "active");
        check(!resumeLocks.ResumePlayer(1, "item", "suspended") && !resumeLocks.Reserve(2, "item", "foreign"),
            "Suspension: busy player slot denies reclaim while preserving the original suspension lock");
        resumeLocks.Release(1, "busy", "active");
        check(resumeLocks.ResumePlayer(1, "item", "suspended"), "Suspension: denied reclaim can succeed after the actual holding slot is free");
        resumeLocks.Release(1, "item", "suspended");
        check(!resumeLocks.ResumePlayer(1, "item", "suspended") && resumeLocks.Reserve(2, "item", "new"),
            "Suspension: finished suspension cannot be reclaimed or resurrected");
        var reply = new TelekinesisLease { ResumeOrder = 10 };
        reply.ReceiveResumeResult(9, false);
        check(!reply.ResumeRejected, "Suspension: stale denial cannot cancel a newer reclaim");
        reply.ReceiveResumeResult(10, false);
        check(reply.ResumeRejected, "Suspension: current server denial is reported without terminating the lease");
        reply.ResumeOrder = 11; reply.ResumeRejected = false; reply.ReceiveResumeResult(10, false);
        check(!reply.ResumeRejected, "Suspension: a retry ignores the previous request result");
        reply.ReceiveResumeResult(11, true);
        check(!reply.ResumeRejected, "Suspension: matching grant retains the confirmed reclaim");
        var locks = new TelekinesisReservationBook();
        locks.Reserve(1, "cart-a", "a"); locks.ReleasePlayer(1, "a");
        check(locks.Reserve(1, "ship-b", "b") && !locks.Reserve(2, "cart-a", "foreign"),
            "Suspension: first transfer frees ordinary holding while preserving exclusive object ownership");
        locks.ReleasePlayer(1, "b");
        check(locks.Reserve(1, "cart-c", "c"), "Suspension: several suspensions leave ordinary acquisition available");
        locks.Release(1, "cart-a", "a");
        check(!locks.Reserve(2, "ship-b", "other") && !locks.Reserve(1, "cart-d", "d"),
            "Suspension: releasing one old object cannot unlock another suspension or the new active session");
        var data = new PlayerSorceryData { version = 3 }; SorceryProgression.FirstAwakening(data); SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        check(SorceryProgression.LearnModifier(data, AbilityIds.Telekinesis, ModifierIds.Suspension), "Suspension: standard progression learns new stable ID");
        SorceryProgression.SetParameter(data, AbilityIds.Telekinesis, ModifierIds.Suspension, true);
        check(SorceryProgression.Parameter(SorceryDataCodec.Copy(data), AbilityIds.Telekinesis, ModifierIds.Suspension),
            "Suspension: learned/enabled state survives existing save codec");
        Inspect(check);
    }

    private static void Inspect(Action<bool, string> check)
    {
        var assembly = typeof(TelekinesisNetworkState).Assembly;
        using var module = ModuleDefinition.ReadModule(assembly.Location);
        TypeDefinition Type(string name) => module.Types.Single(t => t.Name == name);
        MethodDefinition Method(string type, string name) => Type(type).Methods.Single(m => m.Name == name);
        bool Calls(MethodDefinition method, string type, string name) => method.Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == type && m.Name == name);
        check(Calls(Method("SuspensionService", "Tick"), "TelekinesisPhysicsController", "TryApplyAt")
            && Calls(Method("TelekinesisPhysicsController", "TryApplyAt"), "TelekinesisPhysicsMath", "Acceleration"),
            "Suspension: actual follow path shares the existing bounded mass-aware physics controller");
        var calls = Type("SuspensionService").Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name == "UseEitr" || m.Name == "AddEitr" || m.Name == "AddExperience" || m.Name == "set_position"
            || m.Name == "set_isKinematic" || m.Name == "set_useGravity"), "Suspension: passive service cannot drain/refill Eitr, grant XP, teleport or override native body settings");
        check(Calls(Method("SuspensionService", "Tick"), "SuspensionRules", "RangeExpired")
            && Calls(Method("SuspensionService", "Tick"), "AbilityEffectEvents", "Failure"), "Suspension: actual range lifecycle reuses common ability failure effect");
        check(Calls(Method("SuspensionTargeting", "Visible"), "Physics", "RaycastAll"), "Suspension: tolerant selection still requires visibility");
        check(Calls(Method("TelekinesisServer", "Suspend"), "TelekinesisReservationBook", "ReleasePlayer")
            && Calls(Method("TelekinesisServer", "Suspend"), "TelekinesisServer", "PlayerAllowed")
            && Calls(Method("TelekinesisServer", "TrimSuspensions"), "TelekinesisServer", "Finish"), "Suspension: server retains identity, object exclusion and FIFO cleanup");
        check(Calls(Method("TelekinesisSession", "FixedTick"), "SuspensionService", "Adopt")
            && Calls(Method("SuspensionService", "ReleaseAt"), "TelekinesisNetworkManager", "Release"), "Suspension: transferred active lease uses existing network release lifecycle");
        check(Calls(Method("TelekinesisServer", "Suspend"), "TelekinesisNetworkObject", "Supported")
            && Calls(Method("TelekinesisServer", "Acquire"), "TelekinesisNetworkObject", "Supported"),
            "Suspension: server authorizes the same prefab types as ordinary Telekinesis");
        check(!Method("TelekinesisServer", "Suspend").Body.Instructions.Any(i => i.Operand is FieldReference field
                && field.DeclaringType.Name == "TelekinesisLease" && field.Name == "Item")
            && !Method("TelekinesisSession", "Suspend").Body.Instructions.Any(i => i.Operand is TypeReference type
                && type.Name == "TelekinesisTransportAdapter")
            && Type("SuspensionService").NestedTypes.Single(t => t.Name == "Entry").Fields.Single(f => f.Name == "Target")
                .FieldType.Name == "TelekinesisTargetAdapter",
            "Suspension: dropped items, logs and ordinary adapters are not restricted to transport at request or adoption");
        check(Calls(Method("TelekinesisTargetAdapter", "CanFollow"), "TelekinesisTargetAdapter", "CanControl")
            && Calls(Method("TelekinesisTransportAdapter", "CanFollow"), "TelekinesisTargetAdapter", "CanRequest"),
            "Suspension: ordinary target control checks and transport container behavior are preserved");
        check(Calls(Method("SuspensionService", "Tick"), "TelekinesisItemImpact", "get_Unchanged")
            && Calls(Method("TelekinesisItemLocks", "Locked"), "TelekinesisNetworkManager", "Locked"),
            "Suspension: item integrity and existing pickup/merge locks remain active while following");
        check(Calls(Method("TelekinesisTargeting", "Resolve"), "SuspensionService", "CanReclaim")
            && Calls(Method("TelekinesisTargeting", "Resolve"), "Physics", "RaycastAll")
            && Calls(Method("SuspensionService", "CanReclaim"), "TelekinesisTargetAdapter", "CanControl"),
            "Suspension: ordinary capture preserves first-obstacle targeting and only permits reclaimable own suspensions");
        check(Calls(Method("TelekinesisServer", "Resume"), "TelekinesisServer", "Valid")
            && Calls(Method("TelekinesisServer", "Resume"), "TelekinesisServer", "PlayerAllowed")
            && Calls(Method("TelekinesisServer", "Resume"), "TelekinesisReservationBook", "ResumePlayer")
            && !Calls(Method("TelekinesisServer", "Resume"), "TelekinesisServer", "Finish")
            && !Calls(Method("TelekinesisServer", "Resume"), "TelekinesisNetworkObject", "SetOwner"),
            "Suspension: server reclaim checks authority and holding slot without releasing the object or transferring ownership");
        check(Calls(Method("TelekinesisSession", "FixedTick"), "SuspensionService", "CompleteReclaim")
            && Calls(Method("SuspensionService", "CompleteReclaim"), "SorceryAwakeningService", "Recalculate")
            && !Calls(Method("SuspensionService", "CompleteReclaim"), "TelekinesisNetworkManager", "Release")
            && !Calls(Method("SuspensionService", "CompleteReclaim"), "Player", "AddEitr"),
            "Suspension: confirmed reclaim detaches only its passive entry and restores maximum Concentration without a release/refill");
        check(Calls(Method("TelekinesisNetworkManager", "ReceiveReply"), "TelekinesisLease", "ReceiveResumeResult")
            && Method("TelekinesisSession", "FixedTick").Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "heldBaseline")
            && Method("TelekinesisSession", "FixedTick").Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "concentrationBaseline"),
            "Suspension: actual resume replies are correlated and heartbeat totals retain previous holding/resource counters");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        var file = new ConfigFile(Path.Combine(root.FullName, ".tools/suspension-check.cfg"), false) { SaveOnConfigSet = false };
        var config = new SuspensionConfig(file);
        check(config.Enabled.Value && config.UnlockCost.Value == 5
            && config.ActivationHoldSeconds.Value == 0.7f && config.OutOfRangeTimeoutSeconds.Value == 10
            && config.OutOfRangeWarningInterval.Value == 1, "Suspension: actual configuration defaults match specification");
        check(file.All(entry => entry.Value.IsSyncable()), "Suspension: every balance setting uses standard server synchronization");
        check(ConfigReloadValidation.Timing(config.ActivationHoldSeconds.Definition) == ConfigApplyTiming.NextAction
            && ConfigReloadValidation.Timing(config.Enabled.Definition) == ConfigApplyTiming.Immediate,
            "Suspension: reload timing distinguishes the next gesture from immediate reserve/disable");
        using var icon = assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.suspension.png");
        check(icon != null, "Suspension: menu icon is embedded in the delivered DLL");
    }
}
