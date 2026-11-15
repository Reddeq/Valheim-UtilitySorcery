using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Localization;

internal static class DreamNpcVisualChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DreamNpcVisual.PrefabName(DreamEncounterKind.Merchant) == "Skeleton"
            && DreamNpcVisual.PrefabName(DreamEncounterKind.Craftsman) == "Troll", "NPC roles use the requested vanilla models");
        check(DreamNpcVisual.IdleName(DreamEncounterKind.Merchant) == "Idle"
            && DreamNpcVisual.IdleName(DreamEncounterKind.Craftsman) == "Idle_Breathing", "NPCs select the audited neutral looping clips, not combat/bow idles");
        check(DreamNpcVisual.NameToken(DreamEncounterKind.Merchant) == SorceryLocalizationKeys.Dreams.MerchantName
            && DreamNpcVisual.NameToken(DreamEncounterKind.Craftsman) == SorceryLocalizationKeys.Dreams.CraftsmanName,
            "Hover and menu names use dream roles instead of enemy/trader names");
        check(DreamNpcVisual.Scale(DreamEncounterKind.Merchant, 1.85f) == 1
            && DreamNpcVisual.Scale(DreamEncounterKind.Merchant, 2.1f) == 1, "Skeleton keeps its native scale, independently of pose height");
        float troll = DreamNpcVisual.Scale(DreamEncounterKind.Craftsman, 6.6f);
        check(Math.Abs(6.6f * troll - 1.85f) < .00001f && troll < .3f, "Troll is uniformly reduced to human height");
        check(DreamNpcVisual.Scale(DreamEncounterKind.Craftsman, 1.5f) == 1, "NPC fitting never enlarges a small model");
        check(DreamNpcVisual.Radius(DreamFloorPlanner.P(.8f, 1.85f, .5f)) == .4f
            && DreamNpcVisual.Radius(DreamFloorPlanner.P(3, 1.85f, .5f)) == .925f, "Capsule uses measured width/depth and stays within half its height");
        foreach (float bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            try { DreamNpcVisual.Scale(DreamEncounterKind.Craftsman, bad); throw new Exception("Invalid height accepted"); }
            catch (ArgumentOutOfRangeException) { check(true, "Invalid model height fails closed"); }
        }
        foreach (var bad in new[] { DreamFloorPlanner.P(0, 1, 1), DreamFloorPlanner.P(1, -1, 1), DreamFloorPlanner.P(float.NaN, 1, 1) })
        {
            try { DreamNpcVisual.Radius(bad); throw new Exception("Invalid bounds accepted"); }
            catch (ArgumentOutOfRangeException) { check(true, "Degenerate/nonfinite bounds cannot produce a collider"); }
        }
        check(DreamNpcIdle.LoopTime(0, 7.5) == 0 && DreamNpcIdle.LoopTime(7.5, 7.5) == 0
            && Math.Abs(DreamNpcIdle.LoopTime(75.125, 7.5) - .125) < .000001, "Idle timeline repeats exactly across multiple cycles");
        foreach (var value in new[] { (double.NaN, 1d), (1d, 0d), (double.PositiveInfinity, 1d), (-1d, 2d) })
        {
            try { DreamNpcIdle.LoopTime(value.Item1, value.Item2); throw new Exception("Invalid clip time accepted"); }
            catch (ArgumentOutOfRangeException) { check(true, "Invalid playback time or duration is rejected"); }
        }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamNpcVisual).Assembly.Location);
        var visual = mod.MainModule.Types.Single(t => t.Name == "DreamNpcVisual");
        var idle = mod.MainModule.Types.Single(t => t.Name == "DreamNpcIdle");
        MethodReference[] Calls(MethodDefinition m) => m.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var build = visual.Methods.Single(m => m.Name == "Build");
        check(Calls(build).Any(m => m.DeclaringType.Name == "DreamContentVisual" && m.Name == "Project"), "NPCs keep the existing mesh/bone projection path");
        check(build.Body.Instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "DreamContentVisual" && m.Name == "Project"
            && i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0), "NPC projection never briefly runs an enemy animator controller before idle setup");
        var projection = mod.MainModule.Types.Single(t => t.Name == "DreamContentVisual").Methods.Single(m => m.Name == "Project");
        check(projection.Parameters.Last().HasConstant && Equals(projection.Parameters.Last().Constant, true),
            "Existing loot/candle/exit projections retain their default animator behaviour");
        check(!visual.Methods.Concat(idle.Methods).Where(m => m.HasBody).SelectMany(Calls).Any(m => m.Name == "Instantiate"
            || new[] { "Character", "Humanoid", "MonsterAI", "ZNetView", "ZSyncAnimation" }.Contains(m.DeclaringType.Name)),
            "NPC presentation never constructs native entities or equips skeleton weapons");
        var start = idle.Methods.Single(m => m.Name == "StartPlayback"); var startCalls = Calls(start);
        check(startCalls.Any(m => m.DeclaringType.Name == "AnimationClipPlayable" && m.Name == "Create")
            && !startCalls.Any(m => m.DeclaringType.Name == "AnimatorControllerPlayable" || m.Name == "SetTrigger"),
            "Playback graph has one clip and no enemy controller/transition triggers");
        foreach (string setter in new[] { "set_runtimeAnimatorController", "set_applyRootMotion", "set_fireEvents", "SetApplyFootIK", "SetApplyPlayableIK" })
            check(start.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == setter
                && (i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0 || i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldnull)),
                "NPC playback explicitly disables " + setter);
        var sample = idle.Methods.Single(m => m.Name == "Sample");
        check(new[] { "set_localPosition", "set_localRotation", "set_localScale" }.All(name => Calls(sample).Any(m => m.Name == name))
            && sample.Body.ExceptionHandlers.Any(h => h.HandlerType == Mono.Cecil.Cil.ExceptionHandlerType.Finally),
            "Every animation sample pins model position, rotation and fitted scale even on failure");
        check(new[] { "OnDisable", "OnDestroy" }.All(name => Calls(idle.Methods.Single(m => m.Name == name)).Any(m => m.Name == "Release"))
            && Calls(idle.Methods.Single(m => m.Name == "Release")).Any(m => m.DeclaringType.Name == "PlayableGraph" && m.Name == "Destroy"),
            "Hidden/destroyed NPCs dispose their graphs; re-enabled NPCs rebuild playback");
        var content = mod.MainModule.Types.Single(t => t.Name == "DreamContentView").Methods.Single(m => m.Name == "CreateEncounter");
        check(Calls(content).Any(m => m.Name == "Create" && m.DeclaringType.Name == "DreamNpcVisual")
            && Calls(content).Count(m => m.Name == "AddComponent" && m is GenericInstanceMethod generic
                && new[] { "DreamMerchant", "DreamCraftsman" }.Contains(generic.GenericArguments.Single().Name)) == 2,
            "NPC visual replacement retains both existing interaction components");
        var ui = mod.MainModule.Types.Single(t => t.Name == "DreamEncounterUI").Methods.Single(m => m.Name == "Render");
        check(Calls(ui).Any(m => m.Name == "NameToken") && !ui.Body.Instructions.Any(i => i.Operand is string s
            && (s.Contains("npc_haldor") || s.Contains("npc_hildir") || s.Contains("enemy_skeleton") || s.Contains("enemy_troll"))),
            "Trading/upgrading window uses the same localized role names as hover");
    }
}
