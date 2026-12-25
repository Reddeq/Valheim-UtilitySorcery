using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal static class AnomalyHuntRules
    {
        internal const int MaximumAttempts = 192, MaximumCreatures = 8;
        internal const float MinRadius = 40f, MaxRadius = 100f, Separation = 12f;
        internal static int Budget(Heightmap.Biome biome) => 3 * CreatureKnowledgeRules.BiomeReward((int)biome);
        internal static bool Fits(int remaining, int amount) => CreatureKnowledgeRules.ValidAmount(amount) && amount <= remaining;
        internal static bool AllowedFaction(Character.Faction faction) => faction != Character.Faction.Players
            && faction != Character.Faction.PlayerSpawned && faction != Character.Faction.TrainingDummy
            && faction != Character.Faction.Boss && faction != Character.Faction.Dverger;
        internal static bool WithinRing(Vector3 center, Vector3 point)
        {
            float distance = CreatureModifierRules.PlanarDistance(center, point);
            return CreatureModifierRules.Finite(point) && distance >= MinRadius && distance <= MaxRadius;
        }
    }

    // One bounded batch after an accepted, saved closure. Use the claiming
    // player's loaded zones: dedicated servers do not necessarily have their
    // terrain or client-added SpawnSystem lists instantiated. Never alter a
    // global spawn table, a native timer, a prefab, or an existing creature.
    internal static class AnomalyHunt
    {
        private delegate bool PointCheck(SpawnSystem system, SpawnSystem.SpawnData row, ref Vector3 point);
        private delegate float LevelChance(Vector3 point, SpawnSystem.SpawnData row);
        private static readonly FieldInfo Instances = AccessTools.Field(typeof(SpawnSystem), "m_instances");
        private static PointCheck checkPoint;
        private static LevelChance levelChance;
        private static bool warnedSpawnFailure;
        private sealed class Candidate
        {
            internal SpawnSystem System;
            internal SpawnSystem.SpawnData Row;
            internal double Weight;
        }

        private static bool BindNative()
        {
            if (checkPoint != null && levelChance != null) return true;
            var point = AccessTools.Method(typeof(SpawnSystem), "IsSpawnPointGood",
                new[] { typeof(SpawnSystem.SpawnData), typeof(Vector3).MakeByRefType() });
            var level = AccessTools.Method(typeof(SpawnSystem), "GetLevelUpChance",
                new[] { typeof(Vector3), typeof(SpawnSystem.SpawnData) });
            if (Instances == null || point == null || level == null) return false;
            checkPoint = (PointCheck)Delegate.CreateDelegate(typeof(PointCheck), point);
            levelChance = (LevelChance)Delegate.CreateDelegate(typeof(LevelChance), level);
            return true;
        }

        private static bool RowEligible(SpawnSystem.SpawnData row)
        {
            if (row == null || !row.m_enabled || row.m_devDisabled || !row.m_prefab || row.m_maxSpawned <= 0
                || !CreatureModifierRules.Finite(row.m_spawnChance) || row.m_spawnChance <= 0
                || !CreatureModifierRules.Finite(row.m_spawnInterval) || row.m_spawnInterval <= 0
                || !string.IsNullOrEmpty(row.m_requiredPersistentEvent)) return false;
            if (!string.IsNullOrEmpty(row.m_requiredGlobalKey) && !ZoneSystem.instance.GetGlobalKey(row.m_requiredGlobalKey)) return false;
            if (row.m_requiredEnvironments?.Count > 0 && (!EnvMan.instance || !EnvMan.instance.IsEnvironment(row.m_requiredEnvironments))) return false;
            if (!(row.m_spawnAtDay && EnvMan.IsDay() || row.m_spawnAtNight && EnvMan.IsNight())) return false;
            var creature = row.m_prefab.GetComponent<Character>();
            // Inspect the prefab without calling instance-only AI/ZDO getters.
            return creature && !(creature is Player) && !creature.IsBoss()
                && AnomalyHuntRules.AllowedFaction(creature.m_faction) && row.m_prefab.GetComponent<MonsterAI>()
                && row.m_prefab.GetComponent<ZNetView>() && ZNetScene.instance.GetPrefab(row.m_prefab.name);
        }

        private static List<Candidate> Candidates(Vector3 center)
        {
            var result = new List<Candidate>();
            var seen = new HashSet<SpawnSystem.SpawnData>();
            if (!(Instances.GetValue(null) is List<SpawnSystem> systems)) return result;
            foreach (var system in systems)
            {
                if (!system || CreatureModifierRules.PlanarDistance(center, system.transform.position) > 180f
                    || system.m_spawnLists == null) continue;
                foreach (var list in system.m_spawnLists)
                {
                    if (!list || list.m_spawners == null) continue;
                    foreach (var row in list.m_spawners)
                    {
                        if (!seen.Add(row) || !RowEligible(row)) continue;
                        // Relative natural rate, not the normal cooldown or
                        // population cap: this deliberately forces extra spawns.
                        double weight = Math.Max(.000001, Math.Min(100.0, row.m_spawnChance)
                            / Math.Max(1.0, row.m_spawnInterval));
                        result.Add(new Candidate { System = system, Row = row, Weight = weight });
                    }
                }
            }
            return result;
        }

        private static Candidate Choose(List<Candidate> rows, Heightmap.Biome biome, System.Random random)
        {
            double total = 0;
            foreach (var candidate in rows) if ((candidate.Row.m_biome & biome) != 0) total += candidate.Weight;
            if (total <= 0) return null;
            double roll = random.NextDouble() * total;
            foreach (var candidate in rows)
                if ((candidate.Row.m_biome & biome) != 0 && (roll -= candidate.Weight) <= 0) return candidate;
            return null;
        }

        private static bool SafePoint(Vector3 center, ref Vector3 point, Candidate candidate, List<Vector3> used)
        {
            var zone = ZoneSystem.instance;
            if (!zone.IsZoneLoaded(point) || !Heightmap.FindHeightmap(point)
                || !checkPoint(candidate.System, candidate.Row, ref point)
                || !AnomalyHuntRules.WithinRing(center, point)
                || Player.IsPlayerInRange(point, AnomalyHuntRules.MinRadius)
                || EffectArea.IsPointInsideArea(point, EffectArea.Type.PlayerBase, 8f)
                || EffectArea.IsPointInsideArea(point, EffectArea.Type.NoMonsters, 8f)
                || zone.IsBlocked(point)) return false;
            foreach (var other in used)
                if (CreatureModifierRules.PlanarDistance(other, point) < AnomalyHuntRules.Separation) return false;
            // Do not spawn on top of existing creatures even if the native
            // natural table allows it. Avoid overlap with this batch as well.
            foreach (var creature in Character.GetAllCharacters())
                if (creature && !creature.IsDead() && Vector3.Distance(creature.transform.position, point) < 5f) return false;
            return true;
        }

        private static bool Spawn(Candidate candidate, Vector3 point, int amount, ManualLogSource log)
        {
            var row = candidate.Row;
            GameObject created = null;
            bool accepted = false;
            try
            {
                // Spawn offsets and level roll use the installed game's row
                // semantics; no generic creature replaces the registered prefab.
                float offset = row.m_groundOffset + UnityEngine.Random.Range(0f, Mathf.Max(0f, row.m_groundOffsetRandom));
                if (!CreatureModifierRules.Finite(offset)) return false;
                Vector3 spawn = point + Vector3.up * offset;
                created = Object.Instantiate(row.m_prefab, spawn, Quaternion.identity);
                var creature = created.GetComponent<Character>();
                var view = created.GetComponent<ZNetView>();
                if (!creature || !view || !view.IsValid() || !view.IsOwner() || creature.IsDead()
                    || creature.IsBoss() || creature.IsTamed() || !(created.GetComponent<MonsterAI>())
                    || !AnomalyHuntRules.AllowedFaction(creature.m_faction)
                    || CreatureModifierRules.IsModified(CreatureModifierSystem.Flags(creature))) return false;

                if (row.m_levelUpMinCenterDistance <= 0 || spawn.magnitude > row.m_levelUpMinCenterDistance)
                {
                    int level = Mathf.Clamp(row.m_minLevel, 1, 100);
                    int maximum = Mathf.Clamp(row.m_maxLevel, level, 100);
                    float chance = levelChance(spawn, row);
                    while (level < maximum && UnityEngine.Random.Range(0f, 100f) <= chance) level++;
                    if (level > 1) creature.SetLevel(level);
                }
                // A hunt is not a raid or a forced aggro command. In particular
                // its night-spawned creatures should not disappear at sunrise.
                created.GetComponent<MonsterAI>().SetDespawnInDay(false);
                if (!CreatureModifierSystem.TrySet(creature, CreatureModifier.Shifted, true, amount)) return false;
                var zdo = view.GetZDO();
                accepted = zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Knowledge, 0) == amount
                    && CreatureKnowledgeRules.ValidReceipt(zdo.GetString(SorceryZdoKeys.CreatureModifiers.KnowledgeReceipt, ""));
                return accepted;
            }
            catch (Exception error)
            {
                if (!warnedSpawnFailure) { warnedSpawnFailure = true; log.LogWarning("[AnomalyHunt] Spawn failed: " + error.Message); }
                return false;
            }
            finally
            {
                // Only remove an object created in this call, never a native
                // spawn or a pre-existing actor. No loot on failed assignment.
                if (created && !accepted)
                {
                    var view = created.GetComponent<ZNetView>();
                    if (view && view.IsValid() && view.IsOwner() && ZNetScene.instance) ZNetScene.instance.Destroy(created);
                    else if (!view || !view.IsValid()) Object.Destroy(created);
                }
            }
        }

        internal static void SpawnBatch(Player player, Vector3 center, int seed, ManualLogSource log)
        {
            try
            {
                if (!PlayerAuthority.IsLocalOwner(player) || !CreatureModifierRules.Finite(center)
                    || CreatureModifierRules.PlanarDistance(player.transform.position, center) > 35f
                    || !ZoneSystem.instance || !ZNetScene.instance || WorldGenerator.instance == null
                    || !EnvMan.instance || SpawnSystem.m_nospawn || !CreatureKnowledgeRewards.Ready || !BindNative())
                { log.LogWarning("[AnomalyHunt] No ready local spawn context for the accepted closure."); return; }

                var generator = WorldGenerator.instance;
                var biome = generator.GetBiome(center);
                int budget = AnomalyHuntRules.Budget(biome), remaining = budget;
                var rows = Candidates(center);
                var used = new List<Vector3>();
                var random = new System.Random(seed ^ 0x215A997);
                // First prefer the anomaly biome, then allow valid adjacent
                // biomes if a border/terrain prevents filling the budget.
                for (int attempt = 0; rows.Count > 0 && remaining > 0
                    && attempt < AnomalyHuntRules.MaximumAttempts && used.Count < AnomalyHuntRules.MaximumCreatures; attempt++)
                {
                    double angle = random.NextDouble() * Math.PI * 2;
                    float radius = Mathf.Lerp(AnomalyHuntRules.MinRadius, AnomalyHuntRules.MaxRadius, (float)random.NextDouble());
                    var point = center + new Vector3((float)Math.Cos(angle) * radius, 0, (float)Math.Sin(angle) * radius);
                    point.y = generator.GetHeight(point.x, point.z);
                    if (!CreatureModifierRules.Finite(point)) continue;
                    var pointBiome = generator.GetBiome(point);
                    if (attempt < AnomalyHuntRules.MaximumAttempts / 2 && pointBiome != biome) continue;
                    int amount = CreatureKnowledgeRules.BiomeReward((int)pointBiome);
                    if (!AnomalyHuntRules.Fits(remaining, amount)) continue;
                    var chosen = Choose(rows, pointBiome, random);
                    if (chosen == null || !SafePoint(center, ref point, chosen, used)) continue;
                    if (generator.GetBiome(point) != pointBiome) continue;
                    if (!Spawn(chosen, point, amount, log)) continue;
                    remaining -= amount;
                    used.Add(point);
                }
                log.LogInfo("[AnomalyHunt] " + biome + ": spawned " + used.Count + " creatures, "
                    + (budget - remaining) + "/" + budget + " knowledge budget"
                    + (remaining > 0 ? "; no further safe eligible spawn within bounded search" : ""));
            }
            catch (Exception error) { log.LogWarning("[AnomalyHunt] Batch interrupted: " + error); }
        }
    }
}
