using System;
using System.Linq;
using Mono.Cecil;
using HarmonyLib;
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
        var slow = CreatureModifierRules.Set(future, CreatureModifier.Slowing, true);
        check(CreatureModifierRules.IsModified(slow) && CreatureModifierRules.PrimaryAbility(slow) == AbilityIds.Telekinesis
            && CreatureModifierRules.Set(slow, CreatureModifier.Slowing, false) == future,
            "Slowing selects the Telekinesis palette and preserves other flag bits");
        check(CreatureModifierRules.Choose(0) == CreatureModifier.Shifted && CreatureModifierRules.Choose(1) == CreatureModifier.Slowing
            && !CreatureModifierRules.ValidSingle(CreatureModifierRules.Known),
            "one modifier per natural or hunt roll, without doubling spawn chance");
        long cast = 100 * TimeSpan.TicksPerSecond;
        check(CreatureSlowRules.Factor == .25f && CreatureSlowRules.Active(cast, cast)
            && CreatureSlowRules.Active(cast, cast + CreatureSlowRules.Duration - 1)
            && !CreatureSlowRules.Active(cast, cast + CreatureSlowRules.Duration),
            "75 percent slower for exactly five world-clock seconds");
        check(!CreatureSlowRules.Active(cast, cast - 1) && CreatureSlowRules.Deadline(cast, cast + CreatureSlowRules.Duration) == 0
            && CreatureSlowRules.Deadline(cast, cast + 2 * TimeSpan.TicksPerSecond) == cast + CreatureSlowRules.Duration,
            "future or expired casts rejected; delayed receipt never restarts duration");
        check(CreatureSlowRules.Ready(0, cast) && !CreatureSlowRules.Ready(cast, cast + CreatureSlowRules.Cooldown - 1)
            && CreatureSlowRules.Ready(cast, cast + CreatureSlowRules.Cooldown) && !CreatureSlowRules.Ready(cast, cast - 1),
            "Slowing cast cooldown persists for ten seconds through ownership changes");
        check(CreatureSlowRules.AcceptDeadline(cast + CreatureSlowRules.Duration, cast + 2 * TimeSpan.TicksPerSecond,
            cast + 2 * TimeSpan.TicksPerSecond) == cast + CreatureSlowRules.Duration
            && CreatureSlowRules.AcceptDeadline(cast + CreatureSlowRules.Duration, cast + CreatureSlowRules.Duration,
            cast + CreatureSlowRules.Duration) == cast + 2 * CreatureSlowRules.Duration,
            "a second Slower cannot stack or refresh the first active binding");
        using (var game = ModuleDefinition.ReadModule(typeof(Character).Assembly.Location))
        {
            var walk = game.Types.Single(t => t.Name == nameof(Character)).Methods.Single(m => m.Name == "UpdateWalking"
                && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Single");
            check(walk.Body.Instructions.Count(i => i.Operand is MethodReference call
                && call.DeclaringType.Name == nameof(SEMan) && call.Name == nameof(SEMan.ApplyStatusEffectSpeedMods)) == 2,
                "installed native walking method contains the two expected speed modification sites");
        }
        bool roots = true, forks = true, rise = true, varied = true;
        for (int trunk = 0; trunk < CreatureSlowThreadGeometry.Trunks; trunk++)
        {
            var start = CreatureSlowThreadGeometry.GroundOffset(trunk);
            start.y = -1.05f - .07f * trunk;
            float forkAt = CreatureSlowThreadGeometry.ForkIndex(trunk) / (float)(CreatureSlowThreadGeometry.Points - 1);
            int branch = trunk + CreatureSlowThreadGeometry.Trunks;
            for (int frame = 0; frame < 5; frame++)
            {
                float age = frame * .7f;
                var parent = CreatureSlowThreadGeometry.Point(start, trunk, forkAt, age);
                var end = CreatureSlowThreadGeometry.Point(start, trunk, 1, age);
                roots &= CreatureSlowThreadGeometry.Point(start, trunk, 0, age) == start;
                forks &= (CreatureSlowThreadGeometry.Point(start, branch, 0, age) - parent).magnitude < .0001f;
                rise &= end.y >= -.25f && end.y <= .1f && end.y > start.y + .7f
                    && new Vector2(end.x, end.z).magnitude < .4f;
                varied &= (CreatureSlowThreadGeometry.Point(start, branch, 1, age) - end).magnitude > .02f
                    && CreatureSlowThreadGeometry.Width(branch) < CreatureSlowThreadGeometry.Width(trunk);
                for (int point = 0; point < CreatureSlowThreadGeometry.Points; point++)
                {
                    var t = point / (float)(CreatureSlowThreadGeometry.Points - 1);
                    foreach (var path in new[] { trunk, branch })
                    {
                        var q = CreatureSlowThreadGeometry.Point(start, path, t, age);
                        rise &= CreatureModifierRules.Finite(q) && q.y >= start.y - .001f && q.y <= .1f;
                    }
                }
            }
            check(CreatureSlowThreadGeometry.BranchGrowth(trunk, forkAt - .01f) == 0f
                && CreatureSlowThreadGeometry.BranchGrowth(trunk, 1f) == 1f,
                "Slow root side branch starts only when its parent reaches the fork");
        }
        check(roots && forks, "Slow roots emerge from level-adjusted ground and branches share actual parent junctions");
        check(rise && varied, "Curving roots reach the waist, with varied thinner offshoots and bounded coordinates");
        check(CreatureSlowThreadGeometry.Growth(0f) == 0f && CreatureSlowThreadGeometry.Growth(.25f) > 0f
            && CreatureSlowThreadGeometry.Growth(.55f) == 1f, "Roots visibly grow from ground over half a second");
        check(CreatureSlowHum.Gain(0f, 5f) == 0f && CreatureSlowHum.Gain(.12f, 2f) == 1f
            && CreatureSlowHum.Gain(3f, .11f) > .49f && CreatureSlowHum.Gain(3f, .11f) < .51f
            && CreatureSlowHum.Gain(5f, 0f) == 0f,
            "Slowing hold hum fades in and fades out against the actual binding deadline");
        var speedMod = typeof(SEMan).GetMethod(nameof(SEMan.ApplyStatusEffectSpeedMods));
        var firstSpeed = new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Callvirt, speedMod);
        var secondSpeed = new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Callvirt, speedMod);
        var slowCode = CreatureSlowBindingsService.Transpiler(new[] { firstSpeed, secondSpeed }).ToArray();
        check(slowCode[0].operand is System.Reflection.MethodInfo wrapper && wrapper.Name == "WalkingSpeed"
            && slowCode[1].Calls(speedMod), "only walking speed is scaled; turning, root motion and other modifiers remain native");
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
