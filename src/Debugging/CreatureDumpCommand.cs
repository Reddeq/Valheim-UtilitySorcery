using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Entities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Debugging
{
    // Local, read-only snapshot of registered prefabs, not of spawned instances.
    internal sealed class CreatureDumpCommand : ConsoleCommand
    {
        private readonly ManualLogSource logger;
        private readonly Func<bool> enabled;
        public override string Name => "us_dump_creatures";
        public override string Help => "Export registered creature prefab masses and combat data to a local CSV.";
        internal CreatureDumpCommand(ManualLogSource logger, Func<bool> enabled) { this.logger = logger; this.enabled = enabled; }

        public override void Run(string[] args)
        {
            if (enabled?.Invoke() != true) return;
            if (args.Length != 0) { Print(Help); return; }
            var scene = ZNetScene.instance;
            if (!scene) { Print("Enter a world before exporting creature prefabs."); return; }
            try
            {
                // Include dictionary-only registrations by other mods as well as the native list.
                var prefabs = new HashSet<GameObject>(scene.m_prefabs.Where(p => p));
                if (AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs")?.GetValue(scene)
                    is Dictionary<int, GameObject> named)
                {
                    foreach (var prefab in named.Values)
                        if (prefab) prefabs.Add(prefab);
                }
                else logger.LogWarning("Creature dump: named prefab registry unavailable; using the scene prefab list only.");

                var rows = new List<string> { "prefab,name_token,display_name,faction,base_health,rigidbody_mass,rigidbody_kinematic,collider_type,capsule_height,capsule_radius,capsule_direction,monster_ai,animal_ai,stagger_when_blocked,stagger_damage_factor,force_candidate,force_exclusion,push_max_distance,pull_max_distance,push_cost_skill_0,pull_cost_skill_0" };
                int failures = 0;
                foreach (var prefab in prefabs.OrderBy(p => p.name, StringComparer.Ordinal))
                {
                    try
                    {
                        var character = prefab.GetComponent<Character>();
                        if (!character) continue;
                        var body = character.GetComponent<Rigidbody>();
                        var capsule = character.GetComponent<CapsuleCollider>();
                        var collider = capsule ? (Collider)capsule : character.GetComponent<Collider>();
                        var monster = character.GetComponent<MonsterAI>() != null;
                        var animal = character.GetComponent<AnimalAI>() != null;
                        var mass = body ? body.mass : 0f;
                        var exclusion = Exclusion(character is Player, character.m_faction == Character.Faction.Boss,
                            monster, body != null, body && body.isKinematic, mass, prefab.name);
                        var token = character.m_name ?? "";
                        var localized = global::Localization.instance?.Localize(token) ?? token;
                        rows.Add(Row(prefab.name, token, localized, character.m_faction.ToString(),
                            Number(character.m_health), body ? Number(mass) : "", body ? Flag(body.isKinematic) : "",
                            collider ? collider.GetType().Name : "", capsule ? Number(capsule.height) : "",
                            capsule ? Number(capsule.radius) : "", capsule ? capsule.direction.ToString(CultureInfo.InvariantCulture) : "",
                            Flag(monster), Flag(animal), Flag(character.m_staggerWhenBlocked), Number(character.m_staggerDamageFactor),
                            Flag(exclusion.Length == 0), exclusion,
                            body && CreatureForceRules.Distance(false, mass) > 0 ? Number(CreatureForceRules.Distance(false, mass)) : "",
                            body && CreatureForceRules.Distance(true, mass) > 0 ? Number(CreatureForceRules.Distance(true, mass)) : "",
                            exclusion.Length == 0 ? Number(CreatureForceRules.Cost(Abilities.AbilityBalance.Calculate(Core.AbilityIds.Telekinesis, Core.ModifierIds.Push, 0, 0).Cost, mass)) : "",
                            exclusion.Length == 0 ? Number(CreatureForceRules.Cost(Abilities.AbilityBalance.Calculate(Core.AbilityIds.Telekinesis, Core.ModifierIds.Pull, 0, 0).Cost, mass)) : ""));
                    }
                    catch (Exception error)
                    {
                        failures++;
                        logger.LogWarning("Creature dump skipped " + prefab.name + ": " + error.Message);
                    }
                }
                var directory = Path.Combine(Paths.ConfigPath, "UtilitySorcery");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "creatures_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + ".csv");
                File.WriteAllLines(path, rows, new UTF8Encoding(true));
                Print("Creature dump: " + (rows.Count - 1) + " prefabs, " + failures + " skipped. " + path);
            }
            catch (Exception error)
            {
                logger.LogError("Creature dump failed: " + error);
                Print("Creature dump failed: " + error.Message);
            }
        }

        // Only structural eligibility; hostility, taming, live Rigidbody state,
        // ownership, range, wards and cooldowns are checked by the actual cast.
        internal static string Exclusion(bool player, bool boss, bool monster, bool hasBody, bool kinematic, float mass, string prefab = null)
        {
            if (CreatureForceRules.TrainingDummy(prefab)) return "training_dummy";
            if (player) return "player";
            if (boss) return "boss_faction";
            if (!monster) return "no_monster_ai";
            if (!hasBody) return "no_root_rigidbody";
            if (kinematic) return "kinematic_prefab";
            if (CreatureForceRules.Distance(false, mass) <= 0) return "invalid_mass";
            return "";
        }

        internal static string Number(float value) => float.IsNaN(value) || float.IsInfinity(value)
            ? "" : value.ToString("R", CultureInfo.InvariantCulture);
        private static string Flag(bool value) => value ? "true" : "false";
        internal static string Row(params string[] fields) => string.Join(",", fields.Select(s =>
            "\"" + (s ?? "").Replace("\"", "\"\"") + "\""));
        private void Print(string message)
        {
            logger.LogInfo(message);
            if (Console.instance) Console.instance.Print(message);
        }
    }
}
