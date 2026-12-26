using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class CreatureNaturalSpawnChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(CreatureNaturalSpawning.RollRange == 100
            && Enumerable.Range(0, 100).Count(CreatureNaturalSpawning.Wins) == 1
            && !CreatureNaturalSpawning.Wins(-1) && !CreatureNaturalSpawning.Wins(100),
            "natural spawn roll has exactly one winning result out of 100");
        using (var mod = ModuleDefinition.ReadModule(typeof(CreatureModifierRules).Assembly.Location))
        {
            bool PicksModifier(string type, string method) => mod.Types.Single(t => t.Name == type)
                .Methods.Single(m => m.Name == method).Body.Instructions.Any(i => i.Operand is MethodReference call
                    && call.DeclaringType.Name == nameof(CreatureModifierRules) && call.Name == "Choose");
            check(PicksModifier(nameof(CreatureNaturalSpawning), "Consider")
                && PicksModifier("AnomalyHunt", "Spawn"), "both natural and hunt spawns can choose Slowing");
        }
        using var module = ModuleDefinition.ReadModule(typeof(SpawnSystem).Assembly.Location);
        var spawn = module.Types.Single(t => t.Name == nameof(SpawnSystem)).Methods.Single(m => m.Name == "Spawn"
            && m.Parameters.Count == 3 && m.Parameters[2].ParameterType.FullName == "System.Boolean");
        check(spawn.Body.Instructions.Count(i => i.Operand is GenericInstanceMethod call
            && call.DeclaringType.FullName == "UnityEngine.Object" && call.Name == "Instantiate"
            && call.Parameters.Count == 3 && call.GenericArguments.Single().FullName == "UnityEngine.GameObject") == 1,
            "installed native spawn method has exactly one eligible creation site");
        var instantiate = typeof(Object).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(Object.Instantiate) && m.IsGenericMethodDefinition && m.GetParameters().Length == 3
                && m.GetParameters()[1].ParameterType == typeof(Vector3) && m.GetParameters()[2].ParameterType == typeof(Quaternion))
            .MakeGenericMethod(typeof(GameObject));
        var creation = new CodeInstruction(OpCodes.Call, instantiate);
        var store = new CodeInstruction(OpCodes.Stloc_0);
        var ret = new CodeInstruction(OpCodes.Ret);
        var code = CreatureNaturalSpawning.Transpiler(new[] { creation, store, ret }).ToArray();
        check(code.Length == 8 && ReferenceEquals(code[0], creation) && code[1].opcode == OpCodes.Dup
            && code[2].opcode == OpCodes.Ldarg_0 && code[3].opcode == OpCodes.Ldarg_1
            && code[4].opcode == OpCodes.Ldarg_3 && code[5].operand is MethodInfo hook && hook.Name == "Consider"
            && ReferenceEquals(code[6], store) && ReferenceEquals(code[7], ret),
            "natural hook observes the exact newly created GameObject while preserving native stack and continuation");
        var missing = new[] { store, ret };
        var ambiguous = new[] { creation, creation, store, ret };
        check(CreatureNaturalSpawning.Transpiler(missing).SequenceEqual(missing)
            && CreatureNaturalSpawning.Transpiler(ambiguous).SequenceEqual(ambiguous),
            "missing or ambiguous creation site leaves the original instructions unchanged");
    }
}
