using System;
using System.Linq;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Creatures;

internal static class DormantCreatureChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(!RunicCreatureFeature.Enabled, "standalone legacy creature registration is disabled");
        var assembly = typeof(RunicCreatureFeature).Assembly;
        var patches = AccessTools.GetTypesFromAssembly(assembly)
            .Where(type => type.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0).ToArray();
        var creaturePatches = patches.Where(type => type.Namespace == typeof(RunicCreatureFeature).Namespace).ToArray();
        check(creaturePatches.Length > 0 && creaturePatches.All(type => !RunicCreatureFeature.ShouldPatch(type)),
            "all legacy creature Harmony patches are excluded, including nested patches");
        check(patches.Where(type => type.Namespace != typeof(RunicCreatureFeature).Namespace)
            .All(RunicCreatureFeature.ShouldPatch), "ordinary sorcery patches remain enabled");
        using var module = ModuleDefinition.ReadModule(assembly.Location);
        var install = module.Types.Single(t => t.Name == "SorceryPlayerHooks").Methods.Single(m => m.Name == "Install");
        check(install.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "ShouldPatch")
            && !install.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "PatchAll"),
            "actual patch installation respects the dormant creature gate");
        var awake = module.Types.Single(t => t.Name == "Plugin").Methods.Single(m => m.Name == "Awake");
        check(awake.Body.Instructions.Any(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "RunicCreatureFeature" && m.Name == "get_Enabled"),
            "actual plugin initialization uses the same feature gate");
    }
}
