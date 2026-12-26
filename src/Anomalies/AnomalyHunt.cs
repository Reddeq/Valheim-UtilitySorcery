using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal static class AnomalyHuntRules
    {
        // Nine same-biome creatures fill the budget. A bounded larger cap
        // allows for lower-value adjacent biomes without an unlimited swarm.
        internal const int MaximumAttempts = 576, MaximumCreatures = 18;
        internal const int BudgetUnits = 9;
        internal const float MinRadius = 40f, MaxRadius = 120f, RetryRadius = 160f, Separation = 20f;
        internal static int Budget(Heightmap.Biome biome) => BudgetUnits * CreatureKnowledgeRules.BiomeReward((int)biome);
        internal static Vector3 Center(AnomalyHuntState hunt) => new Vector3(hunt.x, hunt.y, hunt.z);
        // Finish the original site while the hunter remains nearby. If that
        // area is left behind/unloaded, carry the *unspent* budget forward
        // into the hunter's next loaded region in the same world.
        internal static Vector3 SearchCenter(AnomalyHuntState hunt, Vector3 player) =>
            CreatureModifierRules.PlanarDistance(Center(hunt), player) <= 150f ? Center(hunt) : player;
        internal static Vector3 Position(HuntSpawnPoint point) => new Vector3(point.x, point.y, point.z);
        internal static bool ValidPending(AnomalyHuntState hunt) =>
            hunt != null && CreatureKnowledgeRules.ValidReceipt(hunt.receipt)
            && CreatureModifierRules.Finite(Center(hunt)) && hunt.budget > 0 && hunt.budget <= 1024
            && hunt.remaining > 0 && hunt.remaining <= hunt.budget && hunt.spawned != null
            && hunt.spawned.Count <= hunt.budget - hunt.remaining
            && hunt.spawned.TrueForAll(point => point != null && CreatureModifierRules.Finite(Position(point)));

        internal static bool Enqueue(PlayerSorceryData data, string receipt, long world, Vector3 center, Heightmap.Biome biome)
        {
            var hunt = new AnomalyHuntState { receipt = receipt, world = world, x = center.x, y = center.y, z = center.z,
                budget = Budget(biome), remaining = Budget(biome), biome = (int)biome };
            if (!ValidPending(hunt)) return false;
            data.pendingAnomalyHunts ??= new List<AnomalyHuntState>();
            if (data.pendingAnomalyHunts.Exists(value => value.receipt == receipt)) return false;
            data.pendingAnomalyHunts.Add(hunt);
            return true;
        }

        // Debit only after a fully instantiated, tagged creature is verified.
        // Match the exact prior balance so a stale attempt cannot overspend.
        internal static bool RecordSpawn(PlayerSorceryData data, string receipt, int expected, int amount, Vector3 point)
        {
            var hunt = data?.pendingAnomalyHunts?.Find(value => value.receipt == receipt);
            if (!ValidPending(hunt) || hunt.remaining != expected || !Fits(expected, amount)
                || !CreatureModifierRules.Finite(point)) return false;
            hunt.remaining -= amount;
            if (hunt.remaining == 0)
            {
                data.pendingAnomalyHunts.Remove(hunt);
                if (data.pendingAnomalyHunts.Count == 0) data.pendingAnomalyHunts = null;
            }
            else hunt.spawned.Add(new HuntSpawnPoint { x = point.x, y = point.y, z = point.z });
            return true;
        }
        internal static bool Fits(int remaining, int amount) => CreatureKnowledgeRules.ValidAmount(amount) && amount <= remaining;
        internal static bool AllowedFaction(Character.Faction faction) => faction != Character.Faction.Players
            && faction != Character.Faction.PlayerSpawned && faction != Character.Faction.TrainingDummy
            && faction != Character.Faction.Boss && faction != Character.Faction.Dverger;
        internal static bool WithinRing(Vector3 center, Vector3 point, float maximum = MaxRadius)
        {
            float distance = CreatureModifierRules.PlanarDistance(center, point);
            return CreatureModifierRules.Finite(point) && distance >= MinRadius && distance <= maximum;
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

        private static bool SafePoint(Vector3 center, ref Vector3 point, Candidate candidate, List<Vector3> used, float maximum)
        {
            var zone = ZoneSystem.instance;
            if (!zone.IsZoneLoaded(point) || !Heightmap.FindHeightmap(point)
                || !checkPoint(candidate.System, candidate.Row, ref point)
                || !AnomalyHuntRules.WithinRing(center, point, maximum)
                || Player.IsPlayerInRange(point, AnomalyHuntRules.MinRadius)
                || EffectArea.IsPointInsideArea(point, EffectArea.Type.PlayerBase, 8f)
                || EffectArea.IsPointInsideArea(point, EffectArea.Type.NoMonsters, 8f)
                || zone.IsBlocked(point)) return false;
            foreach (var other in used)
                if (CreatureModifierRules.PlanarDistance(other, point) < AnomalyHuntRules.Separation) return false;
            // Do not spawn on top of existing creatures even if the native
            // natural table allows it. Avoid overlap with this batch as well.
            foreach (var creature in Character.GetAllCharacters())
                if (creature && !creature.IsDead()
                    && CreatureModifierRules.PlanarDistance(creature.transform.position, point) <
                    (CreatureModifierRules.IsModified(CreatureModifierSystem.Flags(creature)) ? AnomalyHuntRules.Separation : 5f)) return false;
            return true;
        }

        private static bool Spawn(Candidate candidate, Vector3 point, int amount, Func<bool> commit, ManualLogSource log)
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
                if (!CreatureModifierSystem.TrySet(creature, CreatureModifierRules.Choose(UnityEngine.Random.Range(0, 2)), true, amount)) return false;
                var zdo = view.GetZDO();
                accepted = zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Knowledge, 0) == amount
                    && CreatureKnowledgeRules.ValidReceipt(zdo.GetString(SorceryZdoKeys.CreatureModifiers.KnowledgeReceipt, ""))
                    && commit();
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

        internal static void SpawnPending(Player player, SorceryPersistence persistence, long world, ManualLogSource log, int rotation = 0, string preferredReceipt = null)
        {
            try
            {
                if (!PlayerAuthority.IsLocalOwner(player) || !ZoneSystem.instance || !ZNetScene.instance
                    || WorldGenerator.instance == null || !EnvMan.instance || SpawnSystem.m_nospawn
                    || !CreatureKnowledgeRewards.Ready || !BindNative()) return;
                var pending = persistence.Snapshot(player)?.pendingAnomalyHunts;
                if (pending == null) return;
                var available = pending.FindAll(value => AnomalyHuntRules.ValidPending(value) && value.world == world);
                if (available.Count == 0) return;
                var hunt = preferredReceipt != null ? available.Find(value => value.receipt == preferredReceipt)
                    : available[(int)((uint)rotation % (uint)available.Count)];
                if (hunt == null) return;
                var center = AnomalyHuntRules.SearchCenter(hunt, player.transform.position);
                var generator = WorldGenerator.instance;
                var biome = generator.GetBiome(center);
                int budget = hunt.budget, remaining = hunt.remaining, before = remaining;
                var rows = Candidates(center);
                // Previous waves may have died or wandered away. Reserve only
                // current batch points and keep live anomalous mobs separated;
                // permanently reserving a dead creature's position would starve retries.
                var used = new List<Vector3>();
                var random = new System.Random(Guid.NewGuid().GetHashCode());
                int spawnedNow = 0;
                // Immediate closure gets a larger bounded pass; following
                // retry ticks round-robin jobs with much lower per-tick work.
                int attempts = preferredReceipt != null ? AnomalyHuntRules.MaximumAttempts : 96;
                int spawnLimit = preferredReceipt != null ? AnomalyHuntRules.MaximumCreatures : 4;
                // First prefer the anomaly biome, then allow valid adjacent
                // biomes if a border/terrain prevents filling the budget.
                for (int attempt = 0; rows.Count > 0 && remaining > 0
                    && attempt < attempts && spawnedNow < spawnLimit; attempt++)
                {
                    double angle = random.NextDouble() * Math.PI * 2;
                    float maximum = attempt < attempts / 2
                        ? AnomalyHuntRules.MaxRadius : AnomalyHuntRules.RetryRadius;
                    float radius = Mathf.Lerp(AnomalyHuntRules.MinRadius, maximum, (float)random.NextDouble());
                    var point = center + new Vector3((float)Math.Cos(angle) * radius, 0, (float)Math.Sin(angle) * radius);
                    point.y = generator.GetHeight(point.x, point.z);
                    if (!CreatureModifierRules.Finite(point)) continue;
                    var pointBiome = generator.GetBiome(point);
                    if (attempt < attempts / 2 && pointBiome != biome) continue;
                    int nativeAmount = CreatureKnowledgeRules.BiomeReward((int)pointBiome);
                    // In the preferred biome use normal amounts. If a mixed
                    // biome leaves less than a full award, the final creature
                    // can carry precisely that remainder rather than lose it.
                    int amount = attempt < attempts / 2
                        ? nativeAmount : Math.Min(nativeAmount, remaining);
                    if (!AnomalyHuntRules.Fits(remaining, amount)) continue;
                    var chosen = Choose(rows, pointBiome, random);
                    if (chosen == null || !SafePoint(center, ref point, chosen, used, maximum)) continue;
                    if (generator.GetBiome(point) != pointBiome) continue;
                    int expected = remaining;
                    var committedPoint = point;
                    if (!Spawn(chosen, point, amount, () => persistence.Update(player, data =>
                        AnomalyHuntRules.RecordSpawn(data, hunt.receipt, expected, amount, committedPoint)), log)) continue;
                    remaining -= amount;
                    used.Add(point);
                    spawnedNow++;
                }
                if (remaining != before)
                    log.LogInfo("[AnomalyHunt] " + biome + ": spawned " + spawnedNow + " creatures, "
                        + (budget - remaining) + "/" + budget + " knowledge budget"
                        + (remaining > 0 ? "; remaining budget saved for retry" : ""));
            }
            catch (Exception error) { log.LogWarning("[AnomalyHunt] Batch interrupted: " + error); }
        }
    }
}
