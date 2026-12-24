using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Concentration;

internal static class WaterWardRuntimeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var ns = typeof(TelekinesisAbility).Namespace;
        foreach (var (capacity, assigned, enabled, left, state) in new[] {
            (20f, false, true, 20f, 0), (20f, true, false, 20f, 0), (16.99f, true, true, 16.99f, 1),
            (17f, true, true, 0f, 2), (20f, true, true, 3f, 2) })
        {
            check(WaterWard.Claim(capacity, 17f, assigned, enabled, out int grant) == left && grant == state,
                "Ward: claim " + (capacity, state));
        }
        foreach (float skill in new[] { 0f, 50f, 100f })
        {
            float cost = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.WaterWard, 0, skill).Reserve;
            check(WaterWard.Claim(cost, cost, true, true, out int exact) == 0 && exact == 2,
                "Ward: exact discounted capacity at " + skill);
            float shortCapacity = cost - .01f;
            check(WaterWard.Claim(shortCapacity, cost, true, true, out int denied) == shortCapacity && denied == 1,
                "Ward: no partial discounted reservation at " + skill);
        }
        var pool = new ConcentrationPool(20);
        pool.Configure(20, 1, 17);
        check(pool.Current == 3 && pool.TrySpend(3) && pool.Current == 0 && pool.Reserved == 17, "Ward: empty still reserved");
        pool.Tick(1, false, false);
        pool.Configure(20, 1, 0);
        check(pool.AvailableMaximum == 20 && pool.Current == 1, "Ward: normal regen, no refill");

        using var native = AssemblyDefinition.ReadAssembly(typeof(SEMan).Assembly.Location);
        var seMan = native.MainModule.GetType("SEMan");
        bool IsHashAdd(MethodReference call) => call.DeclaringType.Name == "SEMan" && call.Name == "AddStatusEffect"
            && call.Parameters[0].ParameterType.FullName == "System.Int32";
        foreach (var (type, method) in new[] { ("Character", "UpdateWater"), ("Player", "UpdateEnvStatusEffects") })
        {
            var body = native.MainModule.GetType(type).Methods.Single(m => m.Name == method).Body.Instructions;
            check(body.Any(i => i.Operand is FieldReference f && f.Name == "s_statusEffectWet"
                && i.Next.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_1
                && body.Skip(body.IndexOf(i) + 2).Take(5).Any(j => j.Operand is MethodReference c && IsHashAdd(c))),
                "Ward: native Wet source with reset enabled " + method);
        }
        foreach (var entry in seMan.Methods.Where(m => m.Name == "RPC_AddStatusEffect" || IsHashAdd(m)))
        {
            var calls = Calls(entry).Select(c => c.Name).ToList();
            check(calls.IndexOf("IsOwner") >= 0 && calls.IndexOf("IsOwner") < calls.IndexOf("Internal_AddStatusEffect"),
                "Ward: owner checked before hash implementation in " + entry.Name);
        }
        foreach (var entry in seMan.Methods.Where(m => m.Name == "Internal_AddStatusEffect"
            || m.Name == "AddStatusEffect" && !IsHashAdd(m)))
            check(Calls(entry).Any(c => c.Name == "ResetTime"), "Ward: native in-place refresh " + entry.Name);

        using var mod = AssemblyDefinition.ReadAssembly(typeof(TelekinesisAbility).Assembly.Location);
        var plugin = mod.MainModule.GetType("ReddeqsUtilitySorcery.Plugin");
        var chain = plugin.NestedTypes.Append(plugin).SelectMany(t => t.Methods).Where(m => m.HasBody)
            .Select(m => Calls(m).Where(c => c.Name is "ApplyReserve" or "Apply" or "Configure" or "AfterConfigure")
                .Select(c => (c.DeclaringType.Name, c.Name)).ToArray())
            .Single(c => c.Any(x => x.Item1 == "CatsEyeReserve") && c.Any(x => x.Item1 == "ConcentrationPool"));
        check(chain.SequenceEqual(new[] { ("DefensiveShiftService", "ApplyReserve"), ("RecallService", "ApplyReserve"),
            ("CatsEyeReserve", "Apply"), ("WaterWard", "Apply"), ("SuspensionService", "ApplyReserve"),
            ("ConcentrationPool", "Configure"), ("WaterWard", "AfterConfigure") }), "Ward: priority, single clamp, then dry");

        for (int mask = 0; mask < 16; ++mask)
            foreach (int state in new[] { 0, 1, 2 })
                check(WaterWard.Protects(state, (mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0)
                    == (mask == 15 && state == 2), "Ward: owner gate " + (mask, state));
        var targets = WaterWardHooks.ResolveTargets();
        check(targets.Length == 3 && targets[0].Name == "Internal_AddStatusEffect"
            && targets[1].Name == "AddStatusEffect" && targets[2].Name == "Load",
            "Ward: validate native targets before patch installation");
        foreach (var (method, first, hook) in new[] {
            ("Internal_AddStatusEffect", typeof(int), "WetByHash"), ("AddStatusEffect", typeof(StatusEffect), "WetByEffect") })
        {
            var signature = new[] { first, typeof(bool), typeof(int), typeof(float), typeof(short) };
            var target = typeof(SEMan).GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, signature, null);
            check(target?.ReturnType == typeof(StatusEffect), "Ward: native signature " + method);
            var patch = mod.MainModule.GetType(ns + "." + hook);
            check(patch != null && !patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPatch")
                && patch.Methods.Any(m => m.Name == "Prefix" && m.ReturnType.FullName == "System.Boolean"
                    && Calls(m).Any(c => c.Name == "Allow")), "Ward: isolated patch definition " + hook);
        }
        var wardType = mod.MainModule.GetType(typeof(WaterWard).FullName);
        bool CallsWard(TypeDefinition type, string from, string to) => type.Methods.Any(m => m.Name == from
            && m.HasBody && Calls(m).Any(c => c.Name == to));
        var load = mod.MainModule.GetType(ns + ".WaterWardLoad");
        var hooks = mod.MainModule.GetType(typeof(WaterWardHooks).FullName);
        check(!WaterWardHooks.Ready && CallsWard(hooks, "Install", "ResolveTargets")
            && CallsWard(hooks, "Install", "Patch") && CallsWard(hooks, "Install", "Uninstall")
            && CallsWard(hooks, "Uninstall", "UnpatchSelf")
            && hooks.Methods.Single(m => m.Name == "Install").Body.ExceptionHandlers.Any(h => h.HandlerType == Mono.Cecil.Cil.ExceptionHandlerType.Catch)
            && CallsWard(wardType, "Apply", "get_Ready") && CallsWard(wardType, "Allow", "get_Ready")
            && plugin.Methods.Any(m => m.Name == "Awake" && Calls(m).Any(c => c.DeclaringType.Name == "WaterWardHooks" && c.Name == "Install"))
            && plugin.Methods.Any(m => m.Name == "Shutdown" && Calls(m).Any(c => c.DeclaringType.Name == "WaterWardHooks" && c.Name == "Uninstall")),
            "Ward: optional hook install, rollback and no reserve without protection");
        check(load != null && !load.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPatch")
            && CallsWard(load, "Prefix", "BeginLoad") && CallsWard(load, "Finalizer", "EndLoad")
            && CallsWard(wardType, "BeginLoad", "ResetGrant") && CallsWard(wardType, "EndLoad", "ResetGrant"),
            "Ward: load invalidates the previous grant and handles failure");
        check(CallsWard(wardType, "RemoveExisting", "HaveStatusEffect") && CallsWard(wardType, "RemoveExisting", "RemoveStatusEffect")
            && !CallsWard(wardType, "Allow", "PlayWetWave"), "Ward: repeated Wet does not scan for absent effects or start visuals synchronously");
        check(plugin.Methods.Any(m => m.Name == "LateUpdate" && Calls(m).Any(c => c.Name == "FlushWave")),
            "Ward: render request outside SEMan");
        check(CallsWard(wardType, "FlushWave", "PlayWetWave") && CallsWard(wardType, "FlushWave", "ReportVisualFailure")
            && CallsWard(wardType, "FlushWave", "CanResumeDrying") && CallsWard(wardType, "FlushWave", "DryExisting"),
            "Ward: deferred drying and failure-isolated render request");
    }

    private static System.Collections.Generic.IEnumerable<MethodReference> Calls(MethodDefinition method) =>
        method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>();
}
