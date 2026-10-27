using System;
using System.Linq;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Dreams;
using BepInEx;
using Jotunn.Managers;
using Jotunn.Utils;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Creatures;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Debugging;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Skills;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Items;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery
{
    [BepInPlugin(ModConstants.PluginGuid, ModConstants.PluginName, ModConstants.PluginVersion)]
    [BepInDependency(Jotunn.Main.ModGuid, "2.30.2")]
    [BepInDependency(ModConstants.AzuEpiGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private SorceryInput input;
        private SorceryEffectSystem sorceryEffects;
        private TelekinesisNetworkManager telekinesisNetwork;
        private ShiftEffectsSystem shiftEffects;
        private DefensiveShiftService defensiveShifts;
        private SorcerersMark mark;
        private AzuEpiBridge azuEpi;
        private SorcerersPotion potion;
        private DreamManager dreams;
        private DreamPotion dreamPotion;
        private SorceryUI sorceryUI;
        private Audio.TranceAudioController tranceAudio;
        private ProgressionDebugNetwork progressionDebug;
        private SorceryFocusVisualAssets focusVisualAssets;
        private ConfigReloadService configReload;
        private EarlyProgressionItems earlyItems;
        private RunicDeerContent runicDeer;
        private RunicDeerDebug deerDebug;
        private RunicBearContent runicBear;
        private RunicBearDebug bearDebug;

        private void Awake()
        {
            Logger.LogInfo("Initializing " + ModConstants.PluginName + " " + ModConstants.PluginVersion);
            try
            {
                var config = new ModConfig(Config);
                var earlyConfig = new EarlyProgressionConfig(Config);
                var deerConfig = new RunicDeerConfig(Config);
                var bearConfig = new RunicBearConfig(Config);
                AbilityEffectEvents.Log = Logger;
                var effectSettings = new SorceryEffectConfig(Config);
                var effectRegistry = new SorceryEffectRegistry();
                effectRegistry.Register(AbilityIds.Shift, new AbilityEffectDefinition(new Color(164f/255f,117f/255f,1f), new Color(0.8f,0.65f,1f), new Color(0.9f,0.8f,1f), SorceryAssets.Textures.ShiftRune));
                effectRegistry.Register(AbilityIds.Telekinesis, new AbilityEffectDefinition(new Color(85f/255f,207f/255f,1f), new Color(0.1f,0.35f,1f), new Color(0.8f,0.95f,1f), SorceryAssets.Textures.TelekinesisRune));
                SorceryLocalization.Initialize(Logger);
                var dreamConfig = new DreamConfig(Config);
                dreams = gameObject.AddComponent<DreamManager>();
                dreams.Initialize(dreamConfig, Logger);
                dreamPotion = new DreamPotion(dreamConfig, Logger);
                var abilities = new AbilityRegistry(message => Logger.LogError(message));
                shiftEffects = new ShiftEffectsSystem(config, Logger, abilities);
                var skills = UtilitySorcerySkill.Register();
                var focuses = new SorceryFocusRegistry();
                focuses.Register(SorceryPrefabIds.Items.SorcerersMark,
                    () => new SorceryFocusStats(config.SorcerersMarkEitrBonus.Value),
                    new SorceryFocusVisualDefinition(SorceryPrefabIds.World.SorcerersMarkVisual,
                        // The T1 component applies configurable floating offset and size.
                        Vector3.zero, Vector3.zero, Vector3.one));
                var equipment = new SorceryEquipmentService(focuses);
                var progression = new SorceryPersistence(Logger);
                var defenseConfig = new DefensiveShiftConfig(Config);
                defensiveShifts = new DefensiveShiftService(defenseConfig, config, skills, equipment, progression, shiftEffects, Logger);
                focusVisualAssets = new SorceryFocusVisualAssets(Logger, Config, progression, effectRegistry, effectSettings);
                focusVisualAssets.Runes.Register(AbilityIds.Shift, effectRegistry.Resolve(AbilityIds.Shift).RuneResource);
                focusVisualAssets.Runes.Register(AbilityIds.Telekinesis, effectRegistry.Resolve(AbilityIds.Telekinesis).RuneResource);
                SorceryEquipmentHooks.Install(equipment, focuses, focusVisualAssets, Logger);
                mark = new SorcerersMark(Logger);
                azuEpi = new AzuEpiBridge(equipment, Logger);

                var offensiveConfig = new OffensiveShiftConfig(Config);
                abilities.Register(new ShiftAbility(config, progression, Logger, shiftEffects, offensiveConfig));
                var telekinesisConfig = new TelekinesisConfig(Config);
                telekinesisNetwork = gameObject.AddComponent<TelekinesisNetworkManager>();
                telekinesisNetwork.Initialize(telekinesisConfig, Logger);
                abilities.Register(new TelekinesisAbility(telekinesisConfig));
                if (config.DebugAbilityCount.Value > 0) abilities.Register(new DebugAbility(false, Logger));
                if (config.DebugAbilityCount.Value > 1) abilities.Register(new DebugAbility(true, Logger));
                var access = new TranceAccessService(progression, config);
                var progressionService = new ProgressionService(progression, abilities, config);
                var resources = new ResourceProgressionService(progression, progressionService, access, earlyConfig, Logger);
                foreach (var id in new[] { ModifierIds.ActiveDefensiveShift, ModifierIds.PassiveDefensiveShift })
                    resources.Register(new ResourceProgressionService.Requirement
                    {
                        Ability = AbilityIds.Shift, Modifier = id, Item = SorceryPrefabIds.Items.ShiftRuneHide,
                        Amount = id == ModifierIds.ActiveDefensiveShift ? () => defenseConfig.ActiveDefensiveShiftUnlockCost.Value
                            : () => defenseConfig.PassiveDefensiveShiftUnlockCost.Value,
                        Prerequisite = data => SorceryProgression.FindAbility(data, AbilityIds.Shift) != null
                    });
                resources.Register(new ResourceProgressionService.Requirement
                {
                    Ability = AbilityIds.Shift, Modifier = ModifierIds.OffensiveShift, Item = SorceryPrefabIds.Items.ShiftRuneHide,
                    Amount = () => offensiveConfig.UnlockCost.Value,
                    Prerequisite = data => SorceryProgression.FindAbility(data, AbilityIds.Shift) != null
                });
                earlyItems = new EarlyProgressionItems(earlyConfig, Logger, effectRegistry, focusVisualAssets.Runes);
                runicDeer = new RunicDeerContent(deerConfig, Logger, shiftEffects);
                runicBear = new RunicBearContent(bearConfig, Logger, effectRegistry, () => config.DebugMode.Value);
                deerDebug = gameObject.AddComponent<RunicDeerDebug>();
                deerDebug.Initialize(config, runicDeer);
                bearDebug = gameObject.AddComponent<RunicBearDebug>();
                bearDebug.Initialize(config, runicBear);
                progressionDebug = gameObject.AddComponent<ProgressionDebugNetwork>();
                progressionDebug.Initialize(config, progressionService, Logger);
                CommandManager.Instance.AddConsoleCommand(new DebugSkillCommand(skills, Logger, progression, progressionService,
                    () => config.EnableDebugCommands.Value));

                // Headless servers register content/hooks, but never initialize local input.
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                    && !(ZNet.instance && ZNet.instance.IsDedicated()))
                {
                    sorceryEffects = gameObject.AddComponent<SorceryEffectSystem>();
                    sorceryEffects.Initialize(effectSettings, effectRegistry, Logger);
                    sorceryUI = gameObject.AddComponent<SorceryUI>();
                    sorceryUI.Initialize(progression, abilities, new SorceryMarkService(progression, skills, Logger), access, progressionService, resources, Logger, effectRegistry);
                    tranceAudio = gameObject.AddComponent<Audio.TranceAudioController>();
                    tranceAudio.Initialize(sorceryUI, Config, Logger);
                    input = gameObject.AddComponent<SorceryInput>();
                    input.Initialize(config, abilities, skills, equipment, progression, sorceryUI, Logger);
                }
                potion = new SorcerersPotion(Logger, resources);
                configReload = new ConfigReloadService(Config, Logger, changed =>
                {
                    if (sorceryUI) sorceryUI.RefreshConfiguration();
                    if (changed.Contains(config.SorcerersMarkEitrBonus.Definition)) equipment.Recalculate(Player.m_localPlayer);
                    if (changed.Contains(dreamConfig.Duration.Definition)) dreamPotion.ApplyConfiguration();
                    if (changed.Any(key => key.Section == SorceryConfigSections.SorcerersMarkVisual)) focusVisualAssets.ApplyConfiguration();
                    if (changed.Any(key => key.Section == SorceryConfigSections.Food)) earlyItems.ApplyConfiguration();
                    if (changed.Any(key => key.Section == SorceryConfigSections.RunicDeer)) runicDeer.ApplyConfiguration();
                    if (changed.Any(key => key.Section == SorceryConfigSections.RunicBear)) runicBear.ApplyConfiguration();
                });
                CommandManager.Instance.AddConsoleCommand(new ConfigReloadCommand(configReload, deerDebug, bearDebug));
                Logger.LogInfo("Registered " + ModConstants.SkillId + "; abilities=" + abilities.OrderedIds.Count);
            }
            catch (Exception exception)
            {
                Shutdown();
                enabled = false;
                Logger.LogError("Utility Sorcery initialization failed: " + exception);
            }
        }

        private void Start()
        {
            SorceryLocalization.Refresh();
            azuEpi?.Refresh();
        }

        private void OnDestroy() => Shutdown();
        private void Update() => configReload?.Tick();

        private void Shutdown()
        {
            configReload?.Dispose();
            if (input)
            {
                input.enabled = false;
                Destroy(input);
            }
            if (tranceAudio) { tranceAudio.enabled = false; Destroy(tranceAudio); }
            if (sorceryUI) { sorceryUI.Close(); Destroy(sorceryUI); }
            if (progressionDebug) { progressionDebug.enabled = false; Destroy(progressionDebug); }
            potion?.Dispose();
            earlyItems?.Dispose();
            runicDeer?.Dispose();
            runicBear?.Dispose();
            if (bearDebug) { bearDebug.enabled = false; Destroy(bearDebug); }
            if (deerDebug) { deerDebug.enabled = false; Destroy(deerDebug); }
            dreamPotion?.Dispose();
            if (dreams) { dreams.enabled = false; Destroy(dreams); }
            azuEpi?.Dispose();
            TelekinesisImpactHandler.StopAll();
            if (telekinesisNetwork) { telekinesisNetwork.Shutdown(); Destroy(telekinesisNetwork); }
            if (sorceryEffects) { sorceryEffects.Shutdown(); Destroy(sorceryEffects); }
            AbilityEffectEvents.Log = null;
            OffensiveShiftFacing.Clear();
            defensiveShifts?.Dispose();
            defensiveShifts = null;
            SorceryEquipmentHooks.Uninstall();
            shiftEffects?.Dispose();
            mark?.Dispose();
            focusVisualAssets?.Dispose();
            SorceryLocalization.Shutdown();
        }
    }
}
