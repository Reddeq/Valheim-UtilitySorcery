using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Audio;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicDeerContent : IDisposable
    {
        internal static RunicDeerContent Current { get; private set; }
        internal readonly RunicDeerConfig Config;
        internal readonly ManualLogSource Log;
        internal readonly ShiftEffectsSystem ShiftEffects;
        internal readonly SorceryParticles Particles;
        internal readonly SorceryAudioRegistry Audio;
        internal CustomCreature Creature { get; private set; }
        internal RunicDeerContent(RunicDeerConfig config, ManualLogSource log, ShiftEffectsSystem shiftEffects)
        {
            Config = config; Log = log; ShiftEffects = shiftEffects; Current = this;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Particles = new SorceryParticles(log); Audio = new SorceryAudioRegistry(log);
                var assembly = typeof(RunicDeerContent).Assembly;
                Audio.Register(SorceryAudioIds.RunicDeerAmbient,
                    assembly.GetManifestResourceInfo(SorceryAssets.Audio.RunicDeerAmbient) != null ? SorceryAssets.Audio.RunicDeerAmbient : null,
                    pcm => TranceAudioLoop.Prepare(pcm.Samples, pcm.Channels, pcm.SampleRate, 0.08f));
                Audio.Register(SorceryAudioIds.RunicDeerShift, assembly.GetManifestResourceInfo(SorceryAssets.Audio.RunicDeerShift) != null ? SorceryAssets.Audio.RunicDeerShift : null);
            }
            CreatureManager.OnVanillaCreaturesAvailable += Register;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            try
            {
                if (Creature != null) return;
                var antler = PrefabManager.Instance.GetPrefab(SorceryPrefabIds.Items.RunicAntler);
                if (!antler || !PrefabManager.Instance.GetPrefab("Deer")) return;
                var creatureConfig = new CreatureConfig { Name = SorceryLocalizationKeys.Creatures.RunicDeerName };
                creatureConfig.AddSpawnConfig(new SpawnConfig { Name = SorceryPrefabIds.Creatures.RunicDeer, Biome = Heightmap.Biome.BlackForest | Heightmap.Biome.Meadows,
                    WorldSpawnEnabled = Config.Enabled.Value, SpawnChance = Config.SpawnChance.Value, SpawnInterval = Config.SpawnInterval.Value,
                    MaxSpawned = Config.MaxSpawned.Value, MinGroupSize = 1, MaxGroupSize = Config.GroupSize.Value,
                    MinLevel = 1, MaxLevel = 1, HuntPlayer = false, MinAltitude = 0.5f, MaxTilt = 35 });
                var creature = new CustomCreature(SorceryPrefabIds.Creatures.RunicDeer, "Deer", creatureConfig);
                // Jotunn's cloning constructor replaces CreatureConfig.Name with the prefab ID.
                // Restore the token after cloning so each client can localize the display name.
                creature.Prefab.GetComponent<Character>().m_name = SorceryLocalizationKeys.Creatures.RunicDeerName;
                var drops = creature.Prefab.GetComponent<CharacterDrop>();
                drops.m_drops = new List<CharacterDrop.Drop>(drops.m_drops);
                drops.m_drops.Add(new CharacterDrop.Drop { m_prefab = antler, m_amountMin = 1, m_amountMax = 1,
                    m_chance = 1f, m_onePerPlayer = false, m_levelMultiplier = false, m_dontScale = true });
                creature.Prefab.AddComponent<RunicDeerDamageController>();
                creature.Prefab.AddComponent<RunicDeerShift>();
                creature.Prefab.AddComponent<RunicDeerPresentation>();
                if (!CreatureManager.Instance.AddCreature(creature)) throw new InvalidOperationException("Runic Deer registration rejected.");
                Creature = creature;
                Log.LogInfo("Registered " + SorceryPrefabIds.Creatures.RunicDeer + ", native Deer model/stats/AI/drops; natural biomes Black Forest and Meadows.");
            }
            catch (Exception error) { Log.LogError("Runic Deer registration failed: " + error); }
        }
        internal void ApplyConfiguration()
        {
            if (Creature == null) return;
            foreach (var spawn in Creature.Spawns)
            {
                spawn.m_enabled = Config.Enabled.Value; spawn.m_spawnChance = Config.SpawnChance.Value;
                spawn.m_spawnInterval = Config.SpawnInterval.Value; spawn.m_maxSpawned = Config.MaxSpawned.Value;
                spawn.m_groupSizeMax = Config.GroupSize.Value;
            }
        }
        public void Dispose()
        {
            CreatureManager.OnVanillaCreaturesAvailable -= Register;
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            foreach (var deer in RunicDeerDamageController.Instances)
                if (deer) deer.GetComponent<RunicDeerPresentation>()?.Shutdown();
            Particles?.Dispose(); Audio?.Dispose();
            if (Current == this) Current = null;
        }
    }
}
