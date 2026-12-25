using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Observe the actual native MoveTo result, after pathfinding/waypoint removal.
    // No new path search and no steering override. Fail closed if the game's
    // private route layout changes; all ordinary creature AI remains untouched.
    internal static class CreaturePathHooks
    {
        private static Harmony harmony;
        private static CreatureModifierSystem current;
        private static FieldInfo path, pathGoal;
        internal static void Install(CreatureModifierSystem system, ManualLogSource log)
        {
            try
            {
                var move = AccessTools.Method(typeof(BaseAI), "MoveTo", new[] { typeof(float), typeof(Vector3), typeof(float), typeof(bool) });
                path = AccessTools.Field(typeof(BaseAI), "m_path");
                pathGoal = AccessTools.Field(typeof(BaseAI), "m_lastFindPathTarget");
                if (move == null || move.ReturnType != typeof(bool) || path == null
                    || !typeof(IList<Vector3>).IsAssignableFrom(path.FieldType) || pathGoal?.FieldType != typeof(Vector3))
                    throw new InvalidOperationException("Native BaseAI MoveTo route layout is unavailable.");
                harmony = new Harmony(ModConstants.PluginGuid + ".creaturepath");
                harmony.Patch(move, postfix: new HarmonyMethod(AccessTools.Method(typeof(CreaturePathHooks), nameof(AfterMoveTo))));
                current = system;
            }
            catch (Exception error)
            {
                current = null;
                try { harmony?.UnpatchSelf(); } catch (Exception cleanup) { log.LogWarning("Creature path hook cleanup failed: " + cleanup); }
                harmony = null;
                log.LogWarning("Shifted path hook unavailable; native movement remains active: " + error);
            }
        }
        internal static void Uninstall(CreatureModifierSystem system)
        {
            if (current != system) return;
            current = null; path = pathGoal = null;
            harmony?.UnpatchSelf(); harmony = null;
        }
        private static void AfterMoveTo(BaseAI __instance, Vector3 __1, float __2, bool __3, bool __result)
        {
            var system = current;
            if (__result || system == null || !system.TryGetShifted(__instance, out var runtime)) return;
            try
            {
                if (!runtime.CanShiftOnRoute(out var now)) return;
                // MoveTo can reuse the previous route for a short time when
                // the AI switches between pursuit and retreat. Never Shift on it.
                if (!(pathGoal.GetValue(__instance) is Vector3 cachedGoal)
                    || !CreatureModifierRules.MatchesPathGoal(cachedGoal, __1)
                    || !(path.GetValue(__instance) is IList<Vector3> corners) || corners.Count == 0) return;
                runtime.TryShiftAlongPath(corners[0], __1, corners.Count == 1, __2, __3, now);
            }
            catch (Exception error) { system.Warn(error); }
        }
    }
}
