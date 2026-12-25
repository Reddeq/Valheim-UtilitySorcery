using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using ReddeqsUtilitySorcery.CreatureModifiers;

internal static class CreatureModifierChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const int future = 1 << 10;
        var flags = CreatureModifierRules.Set(future, CreatureModifier.Shifted, true);
        check(CreatureModifierRules.Has(flags, CreatureModifier.Shifted), "Shifted attaches to an existing modifier mask");
        check(CreatureModifierRules.Set(flags, CreatureModifier.Shifted, true) == flags, "adding twice is idempotent");
        check(CreatureModifierRules.Set(flags, CreatureModifier.Shifted, false) == future, "removal retains other, even unknown, modifier bits");
        check(CreatureModifierRules.Set(flags, (CreatureModifier)future, false) == flags, "unknown modifier cannot be assigned or removed");
        check(!CreatureModifierRules.Has(0, CreatureModifier.Shifted), "ordinary unmarked creatures receive no Shifted behavior");
        check(CreatureModifierRules.IsModified(flags) && CreatureModifierRules.PrimaryAbility(flags) == AbilityIds.Shift
            && !CreatureModifierRules.IsModified(future) && CreatureModifierRules.PrimaryAbility(future) == null
            && !CreatureModifierRules.IsModified(0), "only known modifiers select special visuals and the canonical ability palette");
        var origin = Vector3.zero; var corner = Vector3.right * 12; var goal = new Vector3(12, 0, 20);
        check(CreatureModifierRules.RouteStep(origin, corner, goal, false, 1, true, out var direction, out var range)
            && direction == Vector3.right && range == 8f, "Shift follows the first native route segment, not a direct line to the goal");
        check(CreatureModifierRules.RouteStep(origin, Vector3.right * 6, Vector3.right * 6, true, 2, true, out direction, out range)
            && range == 4f, "Shift respects the native final stopping distance");
        check(!CreatureModifierRules.RouteStep(origin, Vector3.right, goal, false, 0, true, out _, out _),
            "nearby path corners are walked normally rather than skipped");
        check(!CreatureModifierRules.RouteStep(origin, new Vector3(float.NaN, 0, 0), goal, false, 0, true, out _, out _),
            "invalid native route cannot trigger Shift");
        check(CreatureModifierRules.MatchesPathGoal(goal, goal + Vector3.right)
            && !CreatureModifierRules.MatchesPathGoal(goal, goal - Vector3.right * 10), "stale route from a different movement intention is rejected");
        check(CreatureModifierRules.OnRouteSegment(origin, corner, Vector3.right * 6, 8), "shorter safe point on the same segment is accepted");
        check(!CreatureModifierRules.OnRouteSegment(origin, corner, new Vector3(6, 0, 2), 8), "sideways detour is rejected");
        check(!CreatureModifierRules.OnRouteSegment(origin, Vector3.right * 5, Vector3.right * 6, 8), "cannot overshoot a route corner");
        check(!CreatureModifierRules.OnRouteSegment(origin, corner, new Vector3(6, 3, 0), 8), "cannot land on a different floor");
        long stamp = 100 * TimeSpan.TicksPerSecond;
        check(CreatureModifierRules.Ready(0, stamp), "no cooldown on a never-shifted creature");
        check(!CreatureModifierRules.Ready(stamp, stamp + 9 * TimeSpan.TicksPerSecond), "replicated timestamp preserves cooldown across ownership changes");
        check(CreatureModifierRules.Ready(stamp, stamp + 10 * TimeSpan.TicksPerSecond), "cooldown expires after ten seconds");
        check(!CreatureModifierRules.Ready(stamp, stamp - 1), "future timestamp cannot trigger another cast");
        check(CreatureModifierRules.Fresh(stamp, stamp + TimeSpan.TicksPerSecond), "recent receipt can play visual effect");
        check(!CreatureModifierRules.Fresh(stamp, stamp + 3 * TimeSpan.TicksPerSecond), "old receipts never replay on load");
        var deer = new Bounds(Vector3.up, new Vector3(1f, 2f, 1f));
        var troll = new Bounds(Vector3.up * 4f, new Vector3(4f, 8f, 4f));
        check(ShiftPoseBaker.ValidCreaturePose(deer, deer, deer), "small creature's spectral pose is valid");
        check(ShiftPoseBaker.ValidCreaturePose(troll, troll, troll), "large creature's spectral pose is not capped at humanoid dimensions");
        check(!ShiftPoseBaker.ValidCreaturePose(new Bounds(troll.center, Vector3.one * 100f), troll, troll)
            && !ShiftPoseBaker.ValidCreaturePose(new Bounds(Vector3.one * 100f, troll.size), troll, troll),
            "oversized or detached creature snapshots are rejected");
        using var module = ModuleDefinition.ReadModule(typeof(ShiftedCreature).Assembly.Location);
        bool Calls(Type type, string method, string target) => module.GetType(type.FullName).Methods.Single(m => m.Name == method)
            .Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == target);
        var tick = module.GetType(typeof(ShiftedCreature).FullName).Methods.Single(m => m.Name == "TryShiftAlongPath");
        var calls = tick.Body.Instructions.Where(i => i.Operand is MethodReference).Select(i => ((MethodReference)i.Operand).Name).ToList();
        check(calls.IndexOf("PrepareModifiedCreatureShift") >= 0
            && calls.IndexOf("PrepareModifiedCreatureShift") < calls.IndexOf("TryMove")
            && calls.Contains("Cancel"), "owner captures the departure before movement and discards it if movement fails");
        check(Calls(typeof(CreaturePathHooks), "AfterMoveTo", "CanShiftOnRoute")
            && Calls(typeof(CreaturePathHooks), "AfterMoveTo", "TryShiftAlongPath")
            && Calls(typeof(ShiftedCreature), "TryShiftAlongPath", "RouteStep")
            && Calls(typeof(ShiftedCreature), "TryShiftAlongPath", "FindDirectional")
            && !Calls(typeof(ShiftedCreature), "Tick", "TryMove"), "only native MoveTo path results trigger movement, not the periodic receipt scan");
        check(Calls(typeof(ShiftedCreature), "Observe", "PlayModifiedCreatureShift")
            && !Calls(typeof(ShiftedCreature), "Observe", "PlayCreatureShift"), "Shifted no longer invokes legacy creature effects");
        check(Calls(typeof(ShiftEffectsSystem), "PlayModifiedCreatureShift", "PlayCreatureRustle")
            && Calls(typeof(ShiftEffectsSystem), "PlayModifiedCreatureShift", "PlayCreature")
            && Calls(typeof(SpectralShiftVfx), "PlayCreature", "CollectCreature")
            && Calls(typeof(SpectralShiftVfx), "PlayCreature", "PlayCore")
            && Calls(typeof(SpectralShiftVfx), "Play", "PlayCore"), "creatures and players share the current spectral effect with their own model collectors");
    }
}
