using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Progression;

internal static class OdinEncounterChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var a = new OdinAwakeningJourney(3);
        var b = new OdinAwakeningJourney(3);
        a.TryBegin(); b.TryBegin();
        a.TryApproachRaven(); a.TryApproachRaven(); a.TryApproachRaven();
        check(a.Phase == OdinAwakeningPhase.Odin && b.Phase == OdinAwakeningPhase.Raven && b.Approaches == 0,
            "Odin encounter: local player journeys have independent state");
        var first = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        var second = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        check(a.TryTouchOdin(() => SorceryProgression.AwakenFromOdin(first))
            && first.FirstAwakeningCompleted && !second.FirstAwakeningCompleted
            && !b.TryTouchOdin(() => SorceryProgression.AwakenFromOdin(second)),
            "Odin encounter: one journey cannot grant another player's Mark");
        using var module = ModuleDefinition.ReadModule(typeof(OdinAwakeningJourney).Assembly.Location);
        var types = module.GetTypes().Where(t => t.Name == "OdinLocalVisual" || t.Name == "OdinAwakeningEncounter").ToArray();
        var calls = types.SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name == "Instantiate" || m.Name == "InvokeRoutedRPC" || m.Name == "InvokeRPC"
            || m.DeclaringType.Name == "ZNetView" || m.DeclaringType.Name == "ZDO" || m.DeclaringType.Name == "ZRoutedRpc"),
            "Odin encounter: no network instantiation, ZDO manipulation or RPC in visual/controller code");
        var components = calls.OfType<GenericInstanceMethod>().Where(m => m.Name == "AddComponent")
            .SelectMany(m => m.GenericArguments).Select(t => t.Name).Distinct().ToArray();
        check(components.All(n => new[] { "MeshFilter", "MeshRenderer", "SkinnedMeshRenderer", "Outline" }.Contains(n))
            && components.Contains("SkinnedMeshRenderer"),
            "Odin encounter: generated visual and overlay components are allowlisted");
    }
}
