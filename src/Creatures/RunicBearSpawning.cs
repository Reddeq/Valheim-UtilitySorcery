using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    // Only the two native base-table rows participate. Mod-added tables/rows and event
    // spawners retain their own spawn/count semantics. No table or prefab is mutated.
    internal static class RunicBearSpawning
    {
        internal const string NativeBear = "Bjorn", BaseList = "_SpawnList_base";
        internal const string DayRow = "Bjorn DAY", NightRow = "Bjorn NIGHT";
        private static readonly int BearHash = SorceryPrefabIds.Creatures.RunicBear.GetStableHashCode();
        private static readonly int SleepingHash = SorceryPrefabIds.Creatures.RunicBearSleeping.GetStableHashCode();
        private static readonly Func<GameObject, Vector3, float, bool> NativeInRange =
            (Func<GameObject, Vector3, float, bool>)Delegate.CreateDelegate(typeof(Func<GameObject, Vector3, float, bool>),
                typeof(SpawnSystem).GetMethod("HaveInstanceInRange", BindingFlags.Static | BindingFlags.NonPublic));

        internal static bool NativeRow(string name, Heightmap.Biome biome) =>
            (name == DayRow || name == NightRow) && biome == Heightmap.Biome.BlackForest;
        internal static bool Roll(float chance, float roll) => RunicBearConfig.Finite(chance) && chance > 0 && (chance >= 100 || roll < chance);
        internal static bool RunicPrefab(int hash) => hash == BearHash || hash == SleepingHash;
        private static bool NativeList(SpawnSystem system, List<SpawnSystem.SpawnData> rows, bool events, string salt)
        {
            if (events || salt != "b_" || !system) return false;
            foreach (var list in system.m_spawnLists)
                if (list && Utils.GetPrefabName(list.gameObject) == BaseList && ReferenceEquals(list.m_spawners, rows)) return true;
            return false;
        }
        private static bool Eligible(SpawnSystem system, SpawnSystem.SpawnData row, bool events)
        {
            if (!system || events || row == null || !row.m_prefab || row.m_prefab.name != NativeBear || !NativeRow(row.m_name, row.m_biome)) return false;
            foreach (var list in system.m_spawnLists)
                if (list && Utils.GetPrefabName(list.gameObject) == BaseList && list.m_spawners.Contains(row)) return true;
            return false;
        }
        internal static GameObject SelectPrefab(GameObject original, SpawnSystem system, SpawnSystem.SpawnData row, Vector3 point, bool events)
        {
            var content = RunicBearContent.Current;
            if (content?.Creature == null || !content.Config.Enabled.Value || content.Config.SpawnChance.Value <= 0 || row == null || original != row.m_prefab
                || !Eligible(system, row, events)) return original;
            var view = system.GetComponent<ZNetView>();
            // Natural spawning runs on the zone owner (often a remote client, not the
            // dedicated server). Observers only instantiate the replicated chosen prefab.
            if (!view || !view.IsValid() || !view.IsOwner() || WorldGenerator.instance == null
                || WorldGenerator.instance.GetBiome(point) != Heightmap.Biome.BlackForest) return original;
            return Roll(content.Config.SpawnChance.Value, UnityEngine.Random.value * 100f) ? content.Creature.Prefab : original;
        }
        internal static int Count(GameObject prefab, List<ZDO> zdos, bool eventOnly,
            SpawnSystem system, List<SpawnSystem.SpawnData> rows, bool events, string salt)
        {
            var count = SpawnSystem.GetNrOfZDOInstances(prefab, zdos, eventOnly);
            if (!prefab || prefab.name != NativeBear || !NativeList(system, rows, events, salt)) return count;
            // Include unloaded and legacy sleeping Runic Bears, even at Enabled=false/0%.
            foreach (var zdo in zdos)
                if (RunicPrefab(zdo.GetPrefab()) && (!eventOnly || zdo.GetBool(ZDOVars.s_eventCreature, false))) count++;
            return count;
        }
        internal static bool InRange(GameObject prefab, Vector3 center, float distance,
            SpawnSystem system, List<SpawnSystem.SpawnData> rows, bool events, string salt)
        {
            if (NativeInRange(prefab, center, distance)) return true;
            if (!prefab || prefab.name != NativeBear || !NativeList(system, rows, events, salt)) return false;
            foreach (var ai in BaseAI.BaseAIInstances)
            {
                if (!ai) continue;
                var name = Utils.GetPrefabName(ai.gameObject);
                if ((name == SorceryPrefabIds.Creatures.RunicBear || name == SorceryPrefabIds.Creatures.RunicBearSleeping)
                    && Utils.DistanceXZ(ai.transform.position, center) < distance) return true;
            }
            return false;
        }
    }

    // SpawnSystem has no pre-instantiation event. Change only the value on the IL
    // evaluation stack; native level/star rolls and all post-spawn setup remain intact.
    [HarmonyPatch(typeof(SpawnSystem), "Spawn")]
    internal static class RunicBearNaturalSpawn
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = typeof(SpawnSystem.SpawnData).GetField(nameof(SpawnSystem.SpawnData.m_prefab));
            var index = code.FindIndex(i => i.LoadsField(field));
            if (index < 0 || index + 3 >= code.Count || !(code[index + 3].operand is MethodInfo instantiate)
                || instantiate.Name != "Instantiate" || instantiate.DeclaringType != typeof(UnityEngine.Object))
                throw new InvalidOperationException("Runic Bear: SpawnSystem.Spawn creation site changed; refusing unsafe patch.");
            code.InsertRange(index + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Call, typeof(RunicBearSpawning).GetMethod(nameof(RunicBearSpawning.SelectPrefab), BindingFlags.Static | BindingFlags.NonPublic)) });
            return code;
        }
    }

    // Extend only the two checks inside natural UpdateSpawnList, never global count
    // APIs used by events, CreatureSpawner, console commands or other mods.
    [HarmonyPatch(typeof(SpawnSystem), "UpdateSpawnList")]
    internal static class RunicBearNaturalLimits
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var count = 0; var range = 0;
            for (var i = 0; i < code.Count; i++)
            {
                if (!(code[i].operand is MethodInfo method) || method.DeclaringType != typeof(SpawnSystem)) continue;
                string replacement;
                if (method.Name == nameof(SpawnSystem.GetNrOfZDOInstances)) { replacement = nameof(RunicBearSpawning.Count); count++; }
                else if (method.Name == "HaveInstanceInRange") { replacement = nameof(RunicBearSpawning.InRange); range++; }
                else continue;
                var first = new CodeInstruction(OpCodes.Ldarg_0);
                code[i].MoveLabelsTo(first);
                code[i].MoveBlocksTo(first);
                code.InsertRange(i, new[] { first, new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Ldarg_3), new CodeInstruction(OpCodes.Ldarg_S, (byte)4) });
                i += 4; code[i].operand = typeof(RunicBearSpawning).GetMethod(replacement, BindingFlags.Static | BindingFlags.NonPublic);
            }
            if (count != 1 || range != 1) throw new InvalidOperationException("Runic Bear: native spawn limit sites changed; refusing incomplete patch.");
            return code;
        }
    }
}
