using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // One roll on a native natural-spawn creation, not on loading an existing
    // ZDO, an AI update, console spawning, or the separately budgeted hunt.
    internal static class CreatureNaturalSpawning
    {
        internal const int RollRange = 100;
        internal static bool Wins(int roll) => roll == 0;
        private static readonly System.Random random = new System.Random();
        private static Harmony harmony;
        private static ManualLogSource log;
        private static bool active, warnedLayout;
        private static float nextWarning;

        internal static void Install(ManualLogSource logger)
        {
            log = logger;
            warnedLayout = false;
            try
            {
                var spawn = AccessTools.Method(typeof(SpawnSystem), "Spawn",
                    new[] { typeof(SpawnSystem.SpawnData), typeof(Vector3), typeof(bool) });
                if (spawn == null || spawn.IsStatic || spawn.ReturnType != typeof(void))
                    throw new InvalidOperationException("Native SpawnSystem.Spawn signature changed.");
                harmony = new Harmony(ModConstants.PluginGuid + ".creaturenaturalspawn");
                harmony.Patch(spawn, transpiler: new HarmonyMethod(AccessTools.Method(
                    typeof(CreatureNaturalSpawning), nameof(Transpiler))) { priority = Priority.Low });
                active = true;
            }
            catch (Exception error)
            {
                Uninstall();
                logger.LogWarning("Natural anomalous creature spawns unavailable; native spawning remains active: " + error);
            }
        }

        // Match only the real GameObject creation overload. Preserve the
        // original reference on the stack, then native level and event setup.
        internal static bool NativeCreation(CodeInstruction instruction)
        {
            if (instruction.opcode != OpCodes.Call || !(instruction.operand is MethodInfo method)
                || method.DeclaringType != typeof(Object) || method.Name != nameof(Object.Instantiate)
                || method.ReturnType != typeof(GameObject)) return false;
            var parameters = method.GetParameters();
            return parameters.Length == 3 && parameters[0].ParameterType == typeof(GameObject)
                && parameters[1].ParameterType == typeof(Vector3) && parameters[2].ParameterType == typeof(Quaternion);
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var matches = code.Select((instruction, index) => (instruction, index))
                .Where(entry => NativeCreation(entry.instruction)).Select(entry => entry.index).ToArray();
            if (matches.Length != 1)
            {
                if (!warnedLayout)
                {
                    warnedLayout = true;
                    log?.LogWarning("Natural anomalous creature spawn site changed; leaving native spawning untouched.");
                }
                return code;
            }
            // Native instantiate leaves the new GameObject on the stack. A
            // duplicate is observed without changing the object or RNG used by
            // Valheim. No Harmony patch on generic Instantiate or Awake.
            code.InsertRange(matches[0] + 1, new[]
            {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Call, typeof(CreatureNaturalSpawning).GetMethod(nameof(Consider), BindingFlags.Static | BindingFlags.NonPublic))
            });
            return code;
        }

        private static void Consider(GameObject created, SpawnSystem system, SpawnSystem.SpawnData row, bool eventCreature)
        {
            if (!active || eventCreature || row == null || !created || !system
                || !string.IsNullOrEmpty(row.m_requiredPersistentEvent) || !CreatureKnowledgeRewards.Ready) return;
            try
            {
                // A separate RNG keeps the native level/star roll stream intact.
                if (!Wins(random.Next(RollRange))) return;
                var zoneView = system.GetComponent<ZNetView>();
                if (!zoneView || !zoneView.IsValid() || !zoneView.IsOwner() || system.m_spawnLists == null
                    || !system.m_spawnLists.Exists(list => list && list.m_spawners != null && list.m_spawners.Contains(row))) return;
                var creature = created.GetComponent<Character>();
                var view = created.GetComponent<ZNetView>();
                if (!CreatureModifierSystem.ValidCharacter(creature) || !view || !view.IsValid() || !view.IsOwner()
                    || creature.IsBoss() || creature.IsTamed() || !created.GetComponent<MonsterAI>()
                    || !AnomalyHuntRules.AllowedFaction(creature.m_faction)
                    || CreatureModifierRules.IsModified(CreatureModifierSystem.Flags(creature))) return;
                // Same frozen biome/receipt, HUD, corpse effect and reward as
                // a creature created by the anomaly hunt. No extra spawn.
                CreatureModifierSystem.TrySet(creature, CreatureModifierRules.Choose(random.Next(2)), true);
            }
            catch (Exception error)
            {
                if (Time.realtimeSinceStartup < nextWarning) return;
                nextWarning = Time.realtimeSinceStartup + 30f;
                log?.LogWarning("Natural anomalous creature assignment interrupted: " + error);
            }
        }

        internal static void Uninstall()
        {
            active = false;
            try { harmony?.UnpatchSelf(); }
            catch (Exception error) { log?.LogWarning("Natural anomalous creature hook cleanup failed: " + error); }
            harmony = null;
        }
    }
}
