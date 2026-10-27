using ReddeqsUtilitySorcery.Localization;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicBearContent : IDisposable
    {
        internal static RunicBearContent Current { get; private set; }
        internal readonly RunicBearConfig Config;
        internal readonly ManualLogSource Log;
        internal readonly SorceryParticles Particles;
        internal readonly SorceryAudioRegistry Audio;
        internal readonly AbilityEffectDefinition Palette;
        internal readonly Func<bool> DebugEnabled;
        internal CustomCreature Creature, SleepingCreature;
        internal GameObject Stone;
        private readonly Dictionary<Material, Material> stoneMaterials = new Dictionary<Material, Material>();
        private bool invalidDistancesLogged;
        internal RunicBearContent(RunicBearConfig config, ManualLogSource log, SorceryEffectRegistry effects, Func<bool> debugEnabled)
        {
            Config = config; Log = log; Current = this; DebugEnabled = debugEnabled;
            Palette = effects.Resolve(AbilityIds.Telekinesis);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Particles = new SorceryParticles(log); Audio = new SorceryAudioRegistry(log);
                Audio.Register(SorceryAudioIds.RunicBearCastStart, SorceryAssets.Audio.TelekinesisGrab);
                Audio.Register(SorceryAudioIds.RunicBearCastHold, SorceryAssets.Audio.TelekinesisLoop);
                Audio.Register(SorceryAudioIds.RunicBearLaunch, SorceryAssets.Audio.TelekinesisThrow);
                Audio.Register(SorceryAudioIds.RunicBearHit);
            }
            CreatureManager.OnVanillaCreaturesAvailable += Register;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
            ApplyConfiguration();
        }
        private void Register()
        {
            if (Creature != null) return;
            var claw = PrefabManager.Instance.GetPrefab(SorceryPrefabIds.Items.RunicClaw);
            if (!claw || !PrefabManager.Instance.GetPrefab("Bjorn") || !PrefabManager.Instance.GetPrefab(RunicBearIds.NativeSleeping)) return;
            try
            {
                Creature = Create(SorceryPrefabIds.Creatures.RunicBear, "Bjorn", claw);
                SleepingCreature = Create(SorceryPrefabIds.Creatures.RunicBearSleeping, RunicBearIds.NativeSleeping, claw);
                // Copy only the native resource's mesh/renderers, never ItemDrop, collider or ZNetView.
                var nativeStone = PrefabManager.Instance.GetPrefab("Stone");
                if (nativeStone)
                {
                    Stone = new GameObject(SorceryPrefabIds.World.RunicBearStone); Stone.SetActive(false);
                    Stone.transform.SetParent(Creature.Prefab.transform.parent, false);
                    foreach (var renderer in nativeStone.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var filter = renderer.GetComponent<MeshFilter>(); if (!filter || !filter.sharedMesh) continue;
                        var child = new GameObject("NativeStoneMesh"); child.transform.SetParent(Stone.transform, false);
                        var scale = StoneRingRules.StoneRadius / Mathf.Max(0.001f, filter.sharedMesh.bounds.extents.magnitude);
                        child.transform.localScale = Vector3.one * scale;
                        child.transform.localPosition = -filter.sharedMesh.bounds.center * scale;
                        child.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                        var materials = renderer.sharedMaterials;
                        for (var i = 0; i < materials.Length; i++) materials[i] = BrightStoneMaterial(materials[i]);
                        child.AddComponent<MeshRenderer>().sharedMaterials = materials;
                    }
                }
                Log.LogInfo("Registered Runic Bear from Bjorn/Bjorn_sleeping; native stats, attacks, sleep and drops retained.");
            }
            catch (Exception error) { Log.LogError("Runic Bear registration failed: " + error); }
        }
        private Material BrightStoneMaterial(Material original)
        {
            if (!original) return original;
            if (stoneMaterials.TryGetValue(original, out var cached)) return cached;
            // Clone once per native material; ordinary Stone resources retain their original appearance.
            var material = new Material(original);
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.Lerp(Color.white, Palette.Primary, 0.35f));
            if (material.HasProperty("_EmissionColor"))
            {
                material.SetColor("_EmissionColor", Palette.Primary * 1.5f);
                material.EnableKeyword("_EMISSION");
            }
            stoneMaterials.Add(original, material); return material;
        }
        private static CustomCreature Create(string id, string source, GameObject claw)
        {
            var creature = new CustomCreature(id, source, new CreatureConfig { Name = SorceryLocalizationKeys.Creatures.RunicBearName });
            // Jotunn's cloning constructor replaces CreatureConfig.Name with the prefab ID.
            // Restore the token after cloning so each client can localize the display name.
            creature.Prefab.GetComponent<Character>().m_name = SorceryLocalizationKeys.Creatures.RunicBearName;
            var drops = creature.Prefab.GetComponent<CharacterDrop>();
            drops.m_drops = new List<CharacterDrop.Drop>(drops.m_drops);
            drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = claw, m_amountMin = 1, m_amountMax = 1, m_chance = 1,
                m_onePerPlayer = false, m_levelMultiplier = false, m_dontScale = true });
            creature.Prefab.AddComponent<RunicBearCombat>();
            creature.Prefab.AddComponent<RunicBearPresentation>();
            if (!CreatureManager.Instance.AddCreature(creature)) throw new InvalidOperationException("Creature registration rejected: " + id);
            return creature;
        }
        // Reusable by a future den respawn system. It must own the existing native spawner;
        // resetting native spawn connections or resurrecting visited bears is deliberately absent.
        internal GameObject SelectSleepingPrefab(CreatureSpawner spawner, Location location)
        {
            if (!Config.Enabled.Value || SleepingCreature == null || !location
                || Utils.GetPrefabName(location.gameObject) != RunicBearIds.Cave
                || WorldGenerator.instance == null || WorldGenerator.instance.GetBiome(ZoneSystem.GetZonePos(ZoneSystem.GetZone(location.transform.position))) != Heightmap.Biome.BlackForest) return null;
            var view = spawner.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return null;
            var zdo = view.GetZDO(); var roll = zdo.GetInt(SorceryZdoKeys.RunicBear.SpawnRoll, 0);
            if (roll == 0) { roll = UnityEngine.Random.value * 100 < Config.SpawnChance.Value ? 2 : 1; zdo.Set(SorceryZdoKeys.RunicBear.SpawnRoll, roll); }
            return roll == 2 ? SleepingCreature.Prefab : null;
        }
        internal void Trace(string message) { if (DebugEnabled()) Log.LogInfo("Runic Bear: " + message); }
        internal void ApplyConfiguration()
        {
            if (!Config.ValidDistances && !invalidDistancesLogged)
                Log.LogWarning("RunicBear: StoneRingMaxDistance must exceed StoneRingMinDistance; attack disabled until corrected.");
            invalidDistancesLogged = !Config.ValidDistances;
        }
        public void Dispose()
        {
            CreatureManager.OnVanillaCreaturesAvailable -= Register; PrefabManager.OnVanillaPrefabsAvailable -= Register;
            foreach (var bear in new List<RunicBearCombat>(RunicBearCombat.Instances)) if (bear) bear.Shutdown();
            TelekineticBindings.ShutdownAll();
            Particles?.Dispose(); Audio?.Dispose(); if (Stone) UnityEngine.Object.Destroy(Stone);
            foreach (var material in stoneMaterials.Values) if (material) UnityEngine.Object.Destroy(material);
            stoneMaterials.Clear();
            if (Current == this) Current = null;
        }
    }

    // CreatureSpawner has no public pre-spawn hook. Substitute only this instance for the
    // duration of native Spawn, preserving its ZDO connection, spawn limits and wake logic.
    [HarmonyPatch(typeof(CreatureSpawner), "Spawn")]
    internal static class RunicBearCaveSpawn
    {
        private static void Prefix(CreatureSpawner __instance, Location ___m_location, out GameObject __state)
        {
            __state = __instance.m_creaturePrefab;
            if (!__state || __state.name != RunicBearIds.NativeSleeping) return;
            var replacement = RunicBearContent.Current?.SelectSleepingPrefab(__instance, ___m_location);
            if (replacement) __instance.m_creaturePrefab = replacement;
        }
        private static Exception Finalizer(CreatureSpawner __instance, GameObject __state, Exception __exception)
        { __instance.m_creaturePrefab = __state; return __exception; }
    }
}
