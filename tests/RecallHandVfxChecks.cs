using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class RecallHandVfxChecks
{
    internal static void Run(Action<bool, string> check)
    {
        // The hand observes the same authoritative lifecycle as world retention.
        var first = new RecallState(); var second = new RecallState();
        bool Active(RecallState state) => RecallRules.CanRetain(true, true, true, state.Phase);
        check(Active(first) && first.MoveTo(RecallPhase.Landed) && Active(first)
            && first.MoveTo(RecallPhase.Returning) && Active(first),
            "Recall hand: active from outbound throw through delay and actual return");
        check(first.MoveTo(RecallPhase.Recovered) && !Active(first) && Active(second),
            "Recall hand: recovering one weapon leaves another pending operation active");
        check(second.MoveTo(RecallPhase.Cancelled) && !Active(first) && !Active(second),
            "Recall hand: after the final catch/cancellation no operation keeps the hand active");
        check(!RecallRules.CanRetain(false, true, true, RecallPhase.Thrown)
            && !RecallRules.CanRetain(true, false, true, RecallPhase.Returning)
            && !RecallRules.CanRetain(true, true, false, RecallPhase.Landed),
            "Recall hand: ownership loss, disconnect and disabled/unavailable Recall stop local presentation");

        using var module = ModuleDefinition.ReadModule(typeof(RecallRules).Assembly.Location);
        TypeDefinition Type(string name) => module.Types.Single(t => t.Name == name);
        MethodDefinition Method(string type, string name) => Type(type).Methods.Single(m => m.Name == name);
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var collectLocal = Calls(Method("RecallWorldTracking", "CollectActiveShots"));
        check(collectLocal.Any(c => c.Name == "get_Authorized") && collectLocal.Any(c => c.Name == "Removed"),
            "Recall hand: real local snapshot requires authorized tracking and actual inventory consumption, not a hotkey or merely attempted throw");
        var collect = Method("RecallHandVfx", "Collect"); var calls = Calls(collect);
        check(calls.Any(c => c.Name == "CollectActiveShots") && calls.Any(c => c.DeclaringType.Name == "RecallLease" && c.Name == "Read"),
            "Recall hand: local operations and verified remote object leases feed the same hand presentation");
        check(collect.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_rightHand")
            && calls.Count(c => c.DeclaringType.Name == "SorceryParticles" && c.Name == "Create") == 1,
            "Recall hand: one pooled emitter per right hand, shared across pending operations");
        var notifications = Calls(Method("RecallVfxNotifications", "NetworkDataReceived"));
        check(Array.FindIndex(notifications, c => c.Name == "Read") < Array.FindIndex(notifications, c => c.DeclaringType.Name == "RecallHandVfx" && c.Name == "Observe"),
            "Recall hand: network observation follows the existing owner/object/character/prefab lease validation");
        var tick = Calls(Method("RecallHandVfx", "Tick"));
        check(tick.Any(c => c.Name == "ReleaseHands") && tick.Any(c => c.Name == "IsNaN") && tick.Any(c => c.Name == "IsInfinity"),
            "Recall hand: disabled VFX or zero/invalid particle intensity releases emitters");
        var release = Calls(Method("RecallHandVfx", "Release"));
        check(release.Any(c => c.Name == "set_simulationSpace") && release.Any(c => c.Name == "SetParent")
            && release.Any(c => c.DeclaringType.Name == "SorceryParticles" && c.Name == "Release"),
            "Recall hand: pooled emitters restore world simulation and detach from the hand before reuse");
        var handFields = Type("RecallHandVfx").Fields;
        check(handFields.Any(f => f.Name == "returning")
            && collect.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "returning")
            && tick.Any(c => c.Name == "HoldRecallHand"),
            "Recall wraps: hand threads use a separate returning-only set, while outbound particles are preserved");
        check(release.Any(c => c.DeclaringType.Name == "TelekinesisObjectWrap" && c.Name == "Dispose"),
            "Recall wraps: releasing a hand disposes its threads");
        var itemTick = Calls(Method("RecallItemVfx", "LateUpdate"));
        check(itemTick.Any(c => c.Name == "HoldRecallWeapon")
            && Calls(Method("RecallItemVfx", "OnDisable")).Any(c => c.Name == "ReleaseWrap")
            && Calls(Method("RecallItemVfx", "Release")).Any(c => c.Name == "ReleaseWrap"),
            "Recall wraps: weapon follows each render frame and clears on cancellation, disable and destruction");
        var shutdown = Calls(Method("SorceryEffectSystem", "Shutdown"));
        check(Array.FindIndex(shutdown, c => c.DeclaringType.Name == "RecallHandVfx" && c.Name == "Dispose")
            < Array.FindIndex(shutdown, c => c.DeclaringType.Name == "SorceryParticles" && c.Name == "Dispose"),
            "Recall hand: shutdown returns active emitters before shared particles/materials are disposed");
        var all = Type("RecallHandVfx").Methods.Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(!all.Any(c => c.Name is "FindObjectsByType" or "InvokeRoutedRPC" or "UseEitr" or "MovePosition" or "AddItem")
            && !all.Any(c => c.DeclaringType.Namespace == "ReddeqsUtilitySorcery.Audio"),
            "Recall hand: no scene-wide scans, new RPCs, physics, inventory, Concentration or SFX changes");
    }
}
