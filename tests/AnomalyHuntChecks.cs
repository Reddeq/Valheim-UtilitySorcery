using System;
using System.Linq;
using System.Reflection;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;

internal static class AnomalyHuntChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var biomes = new[] { Heightmap.Biome.Meadows, Heightmap.Biome.BlackForest,
            Heightmap.Biome.Swamp, Heightmap.Biome.Mountain, Heightmap.Biome.Plains,
            Heightmap.Biome.Mistlands, Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth };
        for (int i = 0; i < biomes.Length; i++)
        {
            int amount = CreatureKnowledgeRules.BiomeReward((int)biomes[i]);
            int remaining = AnomalyHuntRules.Budget(biomes[i]);
            int count = 0;
            while (AnomalyHuntRules.Fits(remaining, amount)) { remaining -= amount; count++; }
            check(amount == i + 1 && count == 3 && remaining == 0,
                "same-biome hunt exhausts exact budget in three creatures: " + biomes[i]);
        }
        check(AnomalyHuntRules.Fits(8, 8) && !AnomalyHuntRules.Fits(5, 6)
            && !AnomalyHuntRules.Fits(2, 0) && !AnomalyHuntRules.Fits(24, 9),
            "mixed-biome hunt cannot overspend or deduct invalid amounts");
        check(AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(40, 15, 0))
            && AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(0, -30, 100))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(39, 0, 0))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(101, 0, 0))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(40, float.NaN, 0)),
            "hunt uses bounded planar radius and finite points");
        check(!AnomalyHuntRules.AllowedFaction(Character.Faction.Boss)
            && !AnomalyHuntRules.AllowedFaction(Character.Faction.PlayerSpawned)
            && !AnomalyHuntRules.AllowedFaction(Character.Faction.Dverger)
            && AnomalyHuntRules.AllowedFaction(Character.Faction.ForestMonsters)
            && AnomalyHuntRules.AllowedFaction(Character.Faction.DeepNorth),
            "hunt excludes bosses, summons and neutral humanoids");
        var native = typeof(SpawnSystem);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        check(native.GetField("m_instances", flags)?.FieldType == typeof(System.Collections.Generic.List<SpawnSystem>)
            && native.GetMethod("IsSpawnPointGood", flags, null,
                new[] { typeof(SpawnSystem.SpawnData), typeof(Vector3).MakeByRefType() }, null)?.ReturnType == typeof(bool)
            && native.GetMethod("GetLevelUpChance", flags | BindingFlags.Public, null,
                new[] { typeof(Vector3), typeof(SpawnSystem.SpawnData) }, null)?.ReturnType == typeof(float),
            "installed native spawn table, point and level hooks have exact signatures");
    }
}
