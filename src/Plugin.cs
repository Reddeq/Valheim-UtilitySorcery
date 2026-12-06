using System;
using System.Linq;
using ReddeqsUtilitySorcery.Effects;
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
    [BepInDependency(InputHooks.ZenModLibGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private SorceryInput input;
        private SorceryEffectSystem sorceryEffects;
        private TelekinesisNetworkManager telekinesisNetwork;
        private ImpulseService impulse;
        private WeaponProjectileLaunch weaponLaunch;
        private Abilities.Entanglement.EntanglementNativeMelee entanglementMelee;
        private Abilities.Entanglement.EntanglementVisualNetwork entanglementVisuals;
        private Abilities.Entanglement.EntanglementPairNetwork entanglementPairs;
        private RecallVfxNotifications recallVfx;
        private RecallService recall;
        private QuickThrowService quickThrow;
        private SuspensionService suspension;
        private ShiftEffectsSystem shiftEffects;
        private DefensiveShiftService defensiveShifts;
        private OffensiveShiftBuffService offensiveBuff;
        private SorceryAwakeningService awakening;
        private OdinAwakeningEncounter odinEncounter;
        private OdinCircleNetwork odinCircles;
        private Anomalies.AnomalyNetwork anomalyNetwork;
        private Anomalies.AnomalyManager anomalyManager;
        private Effects.AnomalyScreenEffects anomalyScreen;
        private Concentration.ConcentrationService concentration;
        private SorceryDust sorceryDust;
        private SorceryUI sorceryUI;
        private ConcentrationHud concentrationHud;
        private QuickThrowInventoryIndicator quickThrowInventoryIndicator;
        private TranceAssetRegistry skillIcons;
        private Audio.TranceAudioController tranceAudio;
        private Effects.ClairvoyanceScreenEffects clairvoyanceScreen;
        private Effects.ClairvoyanceEyesFx clairvoyanceEyes;
        private Effects.ClairvoyancePerception clairvoyancePerception;
        private ProgressionDebugNetwork progressionDebug;
        private SorcerersMarkVisualAssets markVisualAssets;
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
                CompactConfigMigration.Apply(Config, Logger);
                var config = new ModConfig(Config);
                LocalPresentationSettings.Initialize(config);
                var earlyConfig = new EarlyProgressionConfig(Config);
                var deerConfig = new RunicDeerConfig();
                var bearConfig = new RunicBearConfig();
                AbilityEffectEvents.Log = Logger;
                var effectSettings = new SorceryEffectConfig(Config);
                var effectRegistry = new SorceryEffectRegistry();
                effectRegistry.Register(AbilityIds.Clairvoyance, new AbilityEffectDefinition(new Color(1f,210f/255f,120f/255f), new Color(200f/255f,139f/255f,53f/255f), new Color(1f,241f/255f,201f/255f), SorceryAssets.Textures.ClairvoyanceRune));
                effectRegistry.Register(AbilityIds.Shift, new AbilityEffectDefinition(new Color(164f/255f,117f/255f,1f), new Color(0.8f,0.65f,1f), new Color(0.9f,0.8f,1f), SorceryAssets.Textures.ShiftRune));
                effectRegistry.Register(AbilityIds.Telekinesis, new AbilityEffectDefinition(new Color(85f/255f,207f/255f,1f), new Color(0.1f,0.35f,1f), new Color(0.8f,0.95f,1f), SorceryAssets.Textures.TelekinesisRune));
                effectRegistry.Register(AbilityIds.Entanglement, new AbilityEffectDefinition(new Color(.65f,.85f,1f), new Color(.4f,.7f,1f), Color.white, SorceryAssets.Textures.ShiftRune));
                SorceryLocalization.Initialize(Logger);
                var abilities = new AbilityRegistry(message => Logger.LogError(message));
                shiftEffects = new ShiftEffectsSystem(config, Logger, abilities);
                // Skills reuse the exact ability rune loader, including local overrides.
                // Dedicated servers register native skills without creating UI textures.
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                    && !(ZNet.instance && ZNet.instance.IsDedicated()))
                    skillIcons = new TranceAssetRegistry(Logger, effectRegistry, bakeRuneColors: true);
                var skills = AbilitySkills.Register(skillIcons != null ? skillIcons.Rune : (Func<string, Sprite>)null);
                skills.ExperienceMultiplier = () => config.SkillGainMultiplier.Value;
                var progression = new SorceryPersistence(Logger);
                var levelRules = new LevelProgressionRules(Config);
                AbilityBalanceRuntime.Initialize(progression, skills);
                concentration = gameObject.AddComponent<Concentration.ConcentrationService>();
                concentration.Initialize(progression, Logger);
                concentration.Maximum = progression.MaximumConcentration;
                concentration.Regeneration = progression.ConcentrationRegen;
                awakening = new SorceryAwakeningService(progression);
                var defenseConfig = new DefensiveShiftConfig(Config);
                defensiveShifts = new DefensiveShiftService(defenseConfig, config, skills, awakening, progression, shiftEffects, Logger);
                markVisualAssets = new SorcerersMarkVisualAssets(Logger, Config, progression, effectRegistry, effectSettings);
                markVisualAssets.Runes.Register(AbilityIds.Clairvoyance, effectRegistry.Resolve(AbilityIds.Clairvoyance).RuneResource);
                markVisualAssets.Runes.Register(AbilityIds.Shift, effectRegistry.Resolve(AbilityIds.Shift).RuneResource);
                markVisualAssets.Runes.Register(AbilityIds.Telekinesis, effectRegistry.Resolve(AbilityIds.Telekinesis).RuneResource);
                markVisualAssets.Runes.Register(AbilityIds.Entanglement, effectRegistry.Resolve(AbilityIds.Entanglement).RuneResource);
                SorceryPlayerHooks.Install(awakening, markVisualAssets, Logger, config.EnableGamepadGestures.Value);

                var offensiveConfig = new OffensiveShiftConfig(Config);
                offensiveBuff = new OffensiveShiftBuffService(offensiveConfig,
                    () => skillIcons?.Modifier(AbilityIds.Shift, ModifierIds.OffensiveShift), Logger);
                abilities.Register(new ReddeqsUtilitySorcery.Abilities.Clairvoyance.ClairvoyanceAbility());
                abilities.Register(new ShiftAbility(config, progression, Logger, shiftEffects, offensiveConfig, offensiveBuff));
                var telekinesisConfig = new TelekinesisConfig(Config);
                var quickThrowConfig=new QuickThrowConfig(Config);
                quickThrow=new QuickThrowService(quickThrowConfig,progression);
                var impulseConfig = new ImpulseConfig(Config);
                weaponLaunch = new WeaponProjectileLaunch(Logger);
                try { impulse = new ImpulseService(impulseConfig, progression, skills, Logger); }
                catch (Exception error) { Logger.LogError("Impulse initialization failed; Recall and other abilities remain available: " + error); }
                var recallConfig = new RecallConfig(Config);
                recall = new RecallService(recallConfig, progression, awakening, skills, Logger);
                recallVfx = gameObject.AddComponent<RecallVfxNotifications>();
                telekinesisNetwork = gameObject.AddComponent<TelekinesisNetworkManager>();
                telekinesisNetwork.Initialize(telekinesisConfig, Logger);
                var suspensionConfig = new SuspensionConfig(Config);
                suspension = gameObject.AddComponent<SuspensionService>();
                suspension.Initialize(suspensionConfig, telekinesisConfig, progression, awakening, skills, Logger);
                concentration.RecalculateReservations = (player, pool) =>
                {
                    var total = progression.MaximumConcentration(player);
                    var available = total;
                    defensiveShifts?.ApplyReserve(player, ref available);
                    recall?.ApplyReserve(player, ref available);
                    if (suspension) suspension.ApplyReserve(player, ref available);
                    pool.Configure(total, progression.ConcentrationRegen(player), total - available);
                };
                abilities.Register(new TelekinesisAbility(telekinesisConfig));
                entanglementMelee = new Abilities.Entanglement.EntanglementNativeMelee(Logger);
                Abilities.Entanglement.EntanglementCombatSession.Install(Logger);
                entanglementVisuals = gameObject.AddComponent<Abilities.Entanglement.EntanglementVisualNetwork>();
                entanglementVisuals.Initialize(Logger);
                entanglementPairs = gameObject.AddComponent<Abilities.Entanglement.EntanglementPairNetwork>();
                entanglementPairs.Initialize(Logger, () => config.DebugMode.Value);
                abilities.Register(new Abilities.Entanglement.EntanglementAbility(Logger, () => config.DebugMode.Value));
                if (config.DebugAbilityCount.Value > 0) abilities.Register(new DebugAbility(false, Logger));
                if (config.DebugAbilityCount.Value > 1) abilities.Register(new DebugAbility(true, Logger));
                var access = new TranceAccessService(progression, config);
                var progressionService = new ProgressionService(progression, abilities, config, skills);
                var upgrades = new LevelProgressionService(levelRules, progression, access, progressionService, abilities);
                earlyItems = new EarlyProgressionItems(earlyConfig, Logger, effectRegistry);
                // Legacy creature code is retained for the future modifier system.
                if (RunicCreatureFeature.Enabled)
                {
                    runicDeer = new RunicDeerContent(deerConfig, Logger, shiftEffects);
                    runicBear = new RunicBearContent(bearConfig, Logger, effectRegistry, () => config.DebugMode.Value);
                    deerDebug = gameObject.AddComponent<RunicDeerDebug>();
                    deerDebug.Initialize(config, runicDeer);
                    bearDebug = gameObject.AddComponent<RunicBearDebug>();
                    bearDebug.Initialize(config, runicBear);
                }
                odinCircles = gameObject.AddComponent<OdinCircleNetwork>();
                odinCircles.Initialize(config, Logger);
                anomalyNetwork = gameObject.AddComponent<Anomalies.AnomalyNetwork>();
                anomalyNetwork.Initialize(Config, config, Logger);
                progressionDebug = gameObject.AddComponent<ProgressionDebugNetwork>();
                progressionDebug.Initialize(config, progressionService, Logger);
                CommandManager.Instance.AddConsoleCommand(new DebugSkillCommand(skills, Logger, progression, progressionService,
                    () => config.DebugMode.Value, upgrades));

                // Headless servers register content/hooks, but never initialize local input.
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                    && !(ZNet.instance && ZNet.instance.IsDedicated()))
                {
                    sorceryEffects = gameObject.AddComponent<SorceryEffectSystem>();
                    sorceryEffects.Initialize(effectSettings, effectRegistry, Logger);
                    if (impulse?.Ready == true)
                    {
                        impulse.Visuals = gameObject.AddComponent<ImpulseVfx>();
                        impulse.Visuals.Initialize(Logger, effectRegistry.Resolve(AbilityIds.Telekinesis).Primary);
                    }
                    sorceryUI = gameObject.AddComponent<SorceryUI>();
                    concentrationHud = gameObject.AddComponent<ConcentrationHud>();
                    quickThrowInventoryIndicator = gameObject.AddComponent<QuickThrowInventoryIndicator>();
                    quickThrowInventoryIndicator.Initialize(effectRegistry,Logger);
                    sorceryUI.Initialize(progression, abilities, awakening, access, progressionService, Logger, effectRegistry,
                        new AbilityStatsProvider(skills, config, defenseConfig, offensiveConfig, telekinesisConfig,
                            quickThrowConfig, impulseConfig, recallConfig, suspensionConfig), upgrades, config);
                    tranceAudio = gameObject.AddComponent<Audio.TranceAudioController>();
                    tranceAudio.Initialize(sorceryUI, Config, Logger);
                    clairvoyanceScreen = gameObject.AddComponent<Effects.ClairvoyanceScreenEffects>();
                    clairvoyanceScreen.Initialize(Config, Logger);
                    clairvoyanceEyes = gameObject.AddComponent<Effects.ClairvoyanceEyesFx>();
                    clairvoyanceEyes.Initialize(Config, Logger);
                    clairvoyancePerception = gameObject.AddComponent<Effects.ClairvoyancePerception>();
                    clairvoyancePerception.Initialize(Config, Logger, progression);
                    input = gameObject.AddComponent<SorceryInput>();
                    input.Initialize(config, abilities, skills, awakening, progression, sorceryUI, Logger);
                    odinEncounter = gameObject.AddComponent<OdinAwakeningEncounter>();
                    odinEncounter.Initialize(awakening, config, odinCircles, Logger);
                    anomalyManager = gameObject.AddComponent<Anomalies.AnomalyManager>();
                    anomalyManager.Initialize(anomalyNetwork, progression, abilities, Config, Logger);
                    anomalyScreen=gameObject.AddComponent<Effects.AnomalyScreenEffects>();
                    anomalyScreen.Initialize(Config,Logger);
                }
                sorceryDust = new SorceryDust(Logger);
                configReload = new ConfigReloadService(Config, Logger, changed =>
                {
                    if (sorceryUI) sorceryUI.RefreshConfiguration();
                });
                CommandManager.Instance.AddConsoleCommand(new ConfigReloadCommand(configReload, deerDebug, bearDebug, progressionService));
                CommandManager.Instance.AddConsoleCommand(new CreatureDumpCommand(Logger, () => progressionService.CanDebug(Player.m_localPlayer)));
                Logger.LogInfo("Registered native skills " + SkillIds.Clairvoyance + ", " + SkillIds.Shift + ", " + SkillIds.Telekinesis + "; abilities=" + abilities.OrderedIds.Count);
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
        }

        private void OnDestroy() => Shutdown();
        private void Update() => configReload?.Tick();

        private void Shutdown()
        {
            configReload?.Dispose();
            if (anomalyScreen) { anomalyScreen.enabled=false; Destroy(anomalyScreen); anomalyScreen=null; }
            if (anomalyManager) { anomalyManager.enabled = false; Destroy(anomalyManager); anomalyManager = null; }
            if (anomalyNetwork) { anomalyNetwork.enabled = false; Destroy(anomalyNetwork); anomalyNetwork = null; }
            if (odinEncounter) { odinEncounter.enabled = false; Destroy(odinEncounter); odinEncounter = null; }
            if (odinCircles) { odinCircles.enabled = false; Destroy(odinCircles); odinCircles = null; }
            if (input)
            {
                input.enabled = false;
                Destroy(input);
            }
            if (clairvoyancePerception) { clairvoyancePerception.enabled = false; Destroy(clairvoyancePerception); clairvoyancePerception = null; }
            if (clairvoyanceEyes) { clairvoyanceEyes.enabled = false; Destroy(clairvoyanceEyes); clairvoyanceEyes = null; }
            if (clairvoyanceScreen) { clairvoyanceScreen.enabled = false; Destroy(clairvoyanceScreen); clairvoyanceScreen = null; }
            if (tranceAudio) { tranceAudio.enabled = false; Destroy(tranceAudio); }
            if (sorceryUI) { sorceryUI.Close(); Destroy(sorceryUI); }
            if (concentrationHud) { Destroy(concentrationHud); concentrationHud = null; }
            if (quickThrowInventoryIndicator) { DestroyImmediate(quickThrowInventoryIndicator); quickThrowInventoryIndicator = null; }
            if (progressionDebug) { progressionDebug.enabled = false; Destroy(progressionDebug); }
            sorceryDust?.Dispose();
            earlyItems?.Dispose();
            runicDeer?.Dispose();
            runicBear?.Dispose();
            if (bearDebug) { bearDebug.enabled = false; Destroy(bearDebug); }
            if (deerDebug) { deerDebug.enabled = false; Destroy(deerDebug); }
            TelekinesisImpactHandler.StopAll();
            impulse?.Dispose();
            recall?.Dispose();
            recall = null;
            quickThrow?.Dispose();quickThrow=null;
            if (suspension) { suspension.Shutdown(); Destroy(suspension); }
            if (recallVfx) { recallVfx.enabled=false; Destroy(recallVfx); }
            Abilities.Entanglement.EntanglementCombatSession.Uninstall();
            if (entanglementPairs) { entanglementPairs.enabled = false; Destroy(entanglementPairs); entanglementPairs = null; }
            if (entanglementVisuals) { entanglementVisuals.enabled = false; Destroy(entanglementVisuals); entanglementVisuals = null; }
            entanglementMelee?.Dispose(); entanglementMelee = null;
            weaponLaunch?.Dispose();
            weaponLaunch = null;
            impulse = null;
            if (telekinesisNetwork) { telekinesisNetwork.Shutdown(); Destroy(telekinesisNetwork); }
            if (sorceryEffects) { sorceryEffects.Shutdown(); Destroy(sorceryEffects); }
            AbilityEffectEvents.Log = null;
            OffensiveShiftFacing.Clear();
            Effects.OffensiveShiftPhantom.Dispose();
            OffensiveShiftAttackFollow.Shutdown();
            offensiveBuff?.Dispose();
            offensiveBuff = null;
            defensiveShifts?.Dispose();
            defensiveShifts = null;
            SorceryPlayerHooks.Uninstall();
            if (concentration) { DestroyImmediate(concentration); concentration = null; }
            awakening?.Dispose();
            awakening = null;
            AbilityBalanceRuntime.Shutdown();
            shiftEffects?.Dispose();
            markVisualAssets?.Dispose();
            skillIcons?.Dispose();
            skillIcons = null;
            SorceryLocalization.Shutdown();
            LocalPresentationSettings.Clear();
        }
    }
}
