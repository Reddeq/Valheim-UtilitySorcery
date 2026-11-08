using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamMarkerEffectsChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var loot = DreamMarkerEffects.Tint(false); var exit = DreamMarkerEffects.Tint(true);
        check(loot.r == 1 && loot.g == 1 && loot.b == 1 && loot.a == 1,
            "Loot marker particles and glow use white");
        check(exit.g == 1 && exit.g > exit.r && exit.g > exit.b && exit.a == 1,
            "Transition and wake marker particles and glow use green");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamMarkerEffects).Assembly.Location);
        var types = mod.MainModule.Types;
        var effects = types.Single(t => t.Name == "DreamMarkerEffects");
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        bool Attaches(string type, string method) => Calls(types.Single(t => t.Name == type).Methods.Single(m => m.Name == method))
            .Any(m => m.DeclaringType.Name == "DreamMarkerEffects" && m.Name == "Attach");
        check(Attaches("DreamFindInteraction", "Initialize"), "Each projected untaken find receives its own child marker effect");
        check(Attaches("DreamNextFloor", "Awake") && Attaches("DreamExit", "Awake"),
            "All transition and wake presentations attach green effects, including historical floors and arenas");
        var attach = Calls(effects.Methods.Single(m => m.Name == "Attach"));
        check(attach.Any(m => m.Name == "IsDedicated") && attach.Any(m => m.Name == "get_graphicsDeviceType")
            && attach.OfType<GenericInstanceMethod>().Any(m => m.Name == "GetComponentInParent" && m.GenericArguments[0].Name == "DreamRoom"),
            "Marker effects are local to dream rooms and skipped on dedicated or graphics-free servers");
        var add = effects.Methods.Single(m => m.Name == "Add"); var calls = Calls(add);
        check(calls.Any(m => m.DeclaringType.Name == "SorceryParticles" && m.Name == "Create")
            && calls.Any(m => m.Name == "set_simulationSpace") && calls.Any(m => m.Name == "set_maxParticles")
            && calls.Any(m => m.Name == "set_rateOverTime"),
            "Small bounded emitters reuse the existing unlit, wall-occluded particle material");
        check(calls.Any(m => m.Name == "set_shadows") && calls.Any(m => m.Name == "set_range")
            && calls.Any(m => m.Name == "set_intensity")
            && calls.Count(m => m.Name == "Tint") == 2,
            "Each marker has matching particle and light colors with bounded local illumination");
        check(!effects.Methods.Any(m => m.Name == "Update" || m.Name == "LateUpdate" || m.Name == "FixedUpdate")
            && !effects.Fields.Any(f => f.IsStatic)
            && Calls(effects.Methods.Single(m => m.Name == "OnDestroy")).Any(m => m.Name == "Dispose"),
            "Floor-owned material resources are disposed without global caches or per-frame marker work");
        var allCalls = effects.Methods.Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(!allCalls.Any(m => m.Name == "Instantiate" || m.Name == "InvokeRPC" || m.Name == "InvokeRoutedRPC"
                || m.Name == "DontDestroyOnLoad" || m.Name == "DetachChildren")
            && !allCalls.OfType<GenericInstanceMethod>().Any(m => m.GenericArguments.Any(t => t.Name == "ZNetView" || t.Name == "ItemDrop")),
            "Marker presentation creates no network objects, item drops or persistent detached trails");
        var view = types.Single(t => t.Name == "DreamContentView");
        var update = view.Methods.Single(m => m.Name == "Update");
        check(Calls(update).Any(m => m.Name == "SetActive") && Calls(update).Any(m => m.Name == "Destroy")
            && view.NestedTypes.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is FieldReference f && f.DeclaringType.Name == "DreamFind" && f.Name == "taken"),
            "Authoritative taken finds are omitted when old visuals and their child particles/lights are hidden and destroyed");
    }
}
