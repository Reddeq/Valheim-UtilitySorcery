using System;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class AccelerationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var skill in new[] { 0f, 50f, 100f })
        {
            var values = AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.Acceleration, 0, skill);
            check(Math.Abs(values.Drain - (2f - .004f * skill)) < .0001f
                && values.VelocityBonusPercent == 50f && values.Reserve == 0f && values.Cost == 0f,
                "Acceleration fixed sprint bonus and skill-scaled continuous drain: " + skill);
        }
        // Verify the exact installed native call site and the injection stack.
        using var native = ModuleDefinition.ReadModule(typeof(Character).Assembly.Location);
        var walking = native.Types.Single(t => t.Name == "Character").Methods.Single(m => m.Name == "UpdateWalking");
        check(walking.Body.Instructions.Count(i => i.Operand is MethodReference m && m.Name == "GetRunSpeedFactor") == 1
            && walking.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "CheckRun"),
            "Acceleration targets the installed native walking sprint path");
        var factor = typeof(Character).GetMethod("GetRunSpeedFactor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        var code = AccelerationService.Transpiler(new[] { new CodeInstruction(OpCodes.Callvirt, factor), new CodeInstruction(OpCodes.Mul) }).ToArray();
        check(code.Length == 5 && code[1].opcode == OpCodes.Ldarg_0 && code[2].opcode == OpCodes.Ldarg_1
            && code[3].operand is System.Reflection.MethodInfo applied && applied.Name == "Apply" && code[4].opcode == OpCodes.Mul,
            "Acceleration injection receives character and native dt before velocity multiplication");
        var pool = new ConcentrationPool(4f);
        pool.Configure(20f, 1f, 0f);
        var sprint = new AccelerationDrain();
        check(sprint.Pay(pool, 1f, 2f) && pool.Current == 2f, "Acceleration charges a running step");
        pool.Tick(1f, true, false);
        check(pool.Current == 2f, "Acceleration blocks regeneration during sprint");
        check(sprint.Pay(pool, 1f, 2f) && pool.Current == 0f, "Acceleration spends final affordable step");
        check(!sprint.Pay(pool, .02f, 2f), "Acceleration depletion does not grant free speed");
        pool.Tick(1f, false, false);
        check(pool.Current == 1f && !sprint.Pay(pool, .02f, 2f), "Acceleration regenerates without flickering during exhausted sprint");
        sprint.Stop(true);
        check(sprint.Pay(pool, .25f, 2f) && pool.Current == .5f, "Acceleration can restart on next sprint");
        sprint.Stop(true);
        pool.Tick(1f, false, false);
        check(pool.Current == 1.5f, "Acceleration cancellation releases lease");
        check(!sprint.Pay(pool, float.NaN, 2f) && !sprint.Pay(pool, -1f, 2f), "Acceleration rejects invalid native time step");
        var data = new PlayerSorceryData();
        SorceryProgression.FirstAwakening(data);
        SorceryProgression.Learn(data, AbilityIds.Shift);
        check(SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.Acceleration)
            && SorceryProgression.SetParameter(data, AbilityIds.Shift, ModifierIds.Acceleration, true)
            && SorceryProgression.Parameter(SorceryDataCodec.Copy(data), AbilityIds.Shift, ModifierIds.Acceleration),
            "Acceleration learned setting roundtrips through standard progression");
    }
}
