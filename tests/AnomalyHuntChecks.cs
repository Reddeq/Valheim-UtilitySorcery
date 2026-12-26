using System;
using System.Linq;
using System.Reflection;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;
using ReddeqsUtilitySorcery.Progression;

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
            check(amount == i + 1 && count == 9 && count <= AnomalyHuntRules.MaximumCreatures && remaining == 0,
                "same-biome hunt exhausts exact budget in nine creatures: " + biomes[i]);
        }
        check(AnomalyHuntRules.Fits(8, 8) && !AnomalyHuntRules.Fits(5, 6)
            && !AnomalyHuntRules.Fits(2, 0) && !AnomalyHuntRules.Fits(24, 9),
            "mixed-biome hunt cannot overspend or deduct invalid amounts");
        check(AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(40, 15, 0))
            && AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(0, -30, 120))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(39, 0, 0))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(121, 0, 0))
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(40, float.NaN, 0)),
            "hunt uses bounded planar radius and finite points");
        check(!AnomalyHuntRules.AllowedFaction(Character.Faction.Boss)
            && !AnomalyHuntRules.AllowedFaction(Character.Faction.PlayerSpawned)
            && !AnomalyHuntRules.AllowedFaction(Character.Faction.Dverger)
            && AnomalyHuntRules.AllowedFaction(Character.Faction.ForestMonsters)
            && AnomalyHuntRules.AllowedFaction(Character.Faction.DeepNorth),
            "hunt excludes bosses, summons and neutral humanoids");
        check(AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(150, 0, 0), AnomalyHuntRules.RetryRadius)
            && !AnomalyHuntRules.WithinRing(Vector3.zero, new Vector3(161, 0, 0), AnomalyHuntRules.RetryRadius),
            "fallback search expands only within a bounded safe ring");
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data);
        var receipt = Guid.NewGuid().ToString("N");
        check(AnomalyHuntRules.Enqueue(data, receipt, 101L, new Vector3(1, 2, 3), Heightmap.Biome.BlackForest)
            && !AnomalyHuntRules.Enqueue(data, receipt, 101L, Vector3.zero, Heightmap.Biome.BlackForest)
            && data.pendingAnomalyHunts[0].remaining == 18, "hunt queue records frozen full budget only once");
        check(!AnomalyHuntRules.RecordSpawn(data, receipt, 17, 2, Vector3.zero)
            && !AnomalyHuntRules.RecordSpawn(data, receipt, 18, 9, Vector3.zero)
            && data.pendingAnomalyHunts[0].remaining == 18, "failed or stale spawn does not debit hunt");
        check(AnomalyHuntRules.RecordSpawn(data, receipt, 18, 2, new Vector3(50, 0, 0)),
            "successful spawn debits exactly its fixed reward");
        data = SorceryDataCodec.Copy(data);
        SorceryPersistence.Validate(data);
        check(data.pendingAnomalyHunts[0].remaining == 16 && data.pendingAnomalyHunts[0].world == 101L
            && data.pendingAnomalyHunts[0].spawned.Count == 1, "unspent budget and original world survive character save");
        check(AnomalyHuntRules.SearchCenter(data.pendingAnomalyHunts[0], new Vector3(20,0,20)) == new Vector3(1,2,3)
            && AnomalyHuntRules.SearchCenter(data.pendingAnomalyHunts[0], new Vector3(500,0,500)) == new Vector3(500,0,500),
            "unspent budget stays near the site or follows the hunter into newly loaded terrain");
        check(AnomalyHuntRules.RecordSpawn(data, receipt, 16, 8, Vector3.zero)
            && AnomalyHuntRules.RecordSpawn(data, receipt, 8, 7, Vector3.zero)
            && AnomalyHuntRules.RecordSpawn(data, receipt, 1, 1, Vector3.zero)
            && data.pendingAnomalyHunts == null, "last partial reward exactly exhausts and retires hunt");
        check(CreatureKnowledgeRules.PreferRecipient(10, float.PositiveInfinity)
            && CreatureKnowledgeRules.PreferRecipient(2, 10) && !CreatureKnowledgeRules.PreferRecipient(20, 10)
            && !CreatureKnowledgeRules.PreferRecipient(float.NaN, 10), "nearest awakened selection uses finite ordered distances");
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
