using System;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Dreams;
using BepInEx;
using Jotunn.Managers;
using Jotunn.Utils;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Blink;
using ReddeqsUtilitySorcery.Progression;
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
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private SorceryInput input;
        private BlinkEffectsSystem blinkEffects;
        private SorcerersMark mark;
        private SorcerersPotion potion;
        private DreamManager dreams;
        private DreamPotion dreamPotion;
        private SorceryUI sorceryUI;
        private SorceryFocusVisualAssets focusVisualAssets;

        private void Awake()
        {
            Logger.LogInfo("Initializing " + ModConstants.PluginName + " " + ModConstants.PluginVersion);
            try
            {
                var config = new ModConfig(Config);
                var dreamConfig = new DreamConfig(Config);
                dreams = gameObject.AddComponent<DreamManager>();
                dreams.Initialize(dreamConfig, Logger);
                dreamPotion = new DreamPotion(dreamConfig, Logger);
                CommandManager.Instance.AddConsoleCommand(new DreamDebugCommands());
                var abilities = new AbilityRegistry(message => Logger.LogError(message));
                blinkEffects = new BlinkEffectsSystem(config, Logger, abilities);
                LocalizationLoader.Register();
                var skills = UtilitySorcerySkill.Register();
                var focuses = new SorceryFocusRegistry();
                focuses.Register(ModConstants.SorcerersMarkPrefab,
                    () => new SorceryFocusStats(config.SorcerersMarkEitrBonus.Value),
                    new SorceryFocusVisualDefinition(ModConstants.SorcerersMarkVisualPrefab,
                        // The T1 component applies configurable floating offset and size.
                        Vector3.zero, Vector3.zero, Vector3.one));
                var equipment = new SorceryEquipmentService(focuses);
                focusVisualAssets = new SorceryFocusVisualAssets(Logger, Config);
                SorceryEquipmentHooks.Install(equipment, focuses, focusVisualAssets, Logger);
                mark = new SorcerersMark(Logger);

                var progression = new SorceryPersistence(Logger);
                abilities.Register(new BlinkAbility(config, progression, Logger, blinkEffects));
                if (config.DebugAbilityCount.Value > 0) abilities.Register(new DebugAbility(false, Logger));
                if (config.DebugAbilityCount.Value > 1) abilities.Register(new DebugAbility(true, Logger));
                if (config.EnableDebugCommands.Value)
                    CommandManager.Instance.AddConsoleCommand(new DebugSkillCommand(skills, Logger, progression));

                // Headless servers register content/hooks, but never initialize local input.
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                    && !(ZNet.instance && ZNet.instance.IsDedicated()))
                {
                    sorceryUI = gameObject.AddComponent<SorceryUI>();
                    sorceryUI.Initialize(progression, abilities, new SorceryMarkService(progression, skills, Logger), Logger);
                    input = gameObject.AddComponent<SorceryInput>();
                    input.Initialize(config, abilities, skills, equipment, progression, Logger);
                }
                potion = new SorcerersPotion(Logger, sorceryUI);
                Logger.LogInfo("Registered " + ModConstants.SkillId + "; abilities=" + abilities.OrderedIds.Count);
            }
            catch (Exception exception)
            {
                Shutdown();
                enabled = false;
                Logger.LogError("Utility Sorcery initialization failed: " + exception);
            }
        }

        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            if (input)
            {
                input.enabled = false;
                Destroy(input);
            }
            if (sorceryUI) { sorceryUI.Close(); Destroy(sorceryUI); }
            potion?.Dispose();
            dreamPotion?.Dispose();
            if (dreams) { dreams.enabled = false; Destroy(dreams); }
            SorceryEquipmentHooks.Uninstall();
            blinkEffects?.Dispose();
            mark?.Dispose();
            focusVisualAssets?.Dispose();
        }
    }
}
