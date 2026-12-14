using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class RecallHandVfxChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var first = new RecallState(); var second = new RecallState();
        bool Active(RecallState state) => state.Phase == RecallPhase.Returning;
        check(!Active(first) && first.MoveTo(RecallPhase.Landed) && !Active(first)
            && first.MoveTo(RecallPhase.Returning) && Active(first),
            "Recall threads: absent on outbound/landed weapons, active only during return");
        check(second.MoveTo(RecallPhase.Landed) && second.MoveTo(RecallPhase.Returning)
            && first.MoveTo(RecallPhase.Recovered) && !Active(first) && Active(second),
            "Recall threads: one recovery does not remove another returning weapon's hand threads");
        check(second.MoveTo(RecallPhase.Cancelled) && !Active(second),
            "Recall threads: final catch/cancellation clears the hand");

        using var module = ModuleDefinition.ReadModule(typeof(RecallRules).Assembly.Location);
        TypeDefinition Type(string name) => module.Types.Single(t => t.Name == name);
        MethodDefinition Method(string type, string name) => Type(type).Methods.Single(m => m.Name == name);
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var collectLocal = Calls(Method("RecallWorldTracking", "CollectActiveShots"));
        check(collectLocal.Any(c => c.Name == "get_Authorized") && collectLocal.Any(c => c.Name == "Removed"),
            "Recall threads: local snapshot requires authorized tracking and actual inventory consumption");
        var collect = Method("RecallHandVfx", "Collect"); var calls = Calls(collect);
        check(calls.Any(c => c.Name == "CollectActiveShots") && calls.Any(c => c.DeclaringType.Name == "RecallLease" && c.Name == "Read")
            && calls.Any(c => c.Name == "Remove"),
            "Recall threads: local operations and verified remote leases feed the hand; invalid remote leases are removed");
        var notifications = Calls(Method("RecallVfxNotifications", "NetworkDataReceived"));
        check(Array.FindIndex(notifications, c => c.Name == "Read") < Array.FindIndex(notifications, c => c.DeclaringType.Name == "RecallHandVfx" && c.Name == "Observe"),
            "Recall threads: network observation follows existing lease validation");
        var tick = Calls(Method("RecallHandVfx", "Tick"));
        check(Array.FindIndex(tick, c => c.Name == "Collect") < Array.FindIndex(tick, c => c.Name == "ReleaseHands")
            && tick.Any(c => c.Name == "IsNaN") && tick.Any(c => c.Name == "IsInfinity"),
            "Recall threads: expired remote entries are collected even when VFX or thread intensity are disabled");
        check(Type("RecallHandVfx").Fields.Any(f => f.Name == "returning")
            && tick.Any(c => c.Name == "HoldRecallHand")
            && Calls(Method("RecallHandVfx", "Release")).Any(c => c.DeclaringType.Name == "TelekinesisObjectWrap" && c.Name == "Dispose"),
            "Recall threads: one returning-only hand wrap and explicit disposal");
        var itemTick = Calls(Method("RecallItemVfx", "LateUpdate"));
        check(itemTick.Any(c => c.Name == "HoldRecallWeapon") && itemTick.Any(c => c.Name == "ReleaseWrap")
            && !itemTick.Any(c => c.Name == "Destroy" || c.Name == "ReleaseGlow"),
            "Recall threads: weapon wrapping follows each render frame and a wrapping failure cannot remove glow");
        check(Calls(Method("RecallItemVfx", "Update")).Any(c => c.DeclaringType.Name == "SurfaceGlowSystem" && c.Name == "Begin")
            && Calls(Method("RecallItemVfx", "OnDisable")).Any(c => c.Name == "Release")
            && Calls(Method("RecallItemVfx", "OnDestroy")).Any(c => c.Name == "Release")
            && Calls(Method("RecallItemVfx", "Release")).Any(c => c.Name == "ReleaseGlow")
            && Calls(Method("RecallItemVfx", "Release")).Any(c => c.Name == "ReleaseWrap"),
            "Recall threads: retained surface glow and thread resources are released on disable and destruction");
        var all = Type("RecallHandVfx").Methods.Where(m => m.HasBody).SelectMany(Calls).ToArray();
        var itemCalls = Type("RecallItemVfx").Methods.Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(!all.Concat(itemCalls).Any(c => c.DeclaringType.Name == "ParticleSystem"
            || c.DeclaringType.Name == "SorceryParticles" && (c.Name == "Create" || c.Name == "Emit" || c.Name == "Release"))
            && !module.Types.Any(t => t.Name == "RecallParticleTail"),
            "Recall threads: no old emitters, particle emission, pooling or particle tail component remains");
        var shutdown = Calls(Method("SorceryEffectSystem", "Shutdown"));
        check(Array.FindIndex(shutdown, c => c.DeclaringType.Name == "RecallHandVfx" && c.Name == "Dispose")
            < Array.FindIndex(shutdown, c => c.DeclaringType.Name == "SorceryParticles" && c.Name == "Dispose"),
            "Recall threads: hand cleanup precedes shared material disposal");
        check(!all.Any(c => c.Name is "FindObjectsByType" or "InvokeRoutedRPC" or "UseEitr" or "MovePosition" or "AddItem")
            && !all.Any(c => c.DeclaringType.Namespace == "ReddeqsUtilitySorcery.Audio"),
            "Recall threads: no scene-wide scans, new RPCs, physics, inventory, Concentration or SFX changes");
    }
}
