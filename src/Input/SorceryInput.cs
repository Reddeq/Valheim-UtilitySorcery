using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Skills;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Input
{
    [DisallowMultipleComponent]
    internal sealed class SorceryInput : MonoBehaviour
    {
        // Jotunn has no public permissive-shortcut polling API. Its ZInput wrapper
        // calls the strict KeyboardShortcut.IsDown before the GUI gate. Reuse the
        // exact existing GUI/player gate through a cached delegate, with no patch
        // or reflection in Update, while checking gameplay keys permissively.
        private static readonly Func<InputManager, ButtonConfig, bool> TakeInput =
            (Func<InputManager, ButtonConfig, bool>)Delegate.CreateDelegate(
                typeof(Func<InputManager, ButtonConfig, bool>),
                AccessTools.Method(typeof(InputManager), "TakeInput", new[] { typeof(ButtonConfig) }));
        private static readonly Func<KeyCode, bool> KeyDown = key => UnityInput.Current.GetKeyDown(key);
        private static readonly Func<KeyCode, bool> KeyHeld = key => UnityInput.Current.GetKey(key);

        private AbilityRegistry registry;
        private SkillService skills;
        private SorceryEquipmentService equipment;
        private ManualLogSource logger;
        private ButtonConfig useButton;
        private ButtonConfig switchButton;
        private AbilityController controller;
        private Player attachedPlayer;
        private bool debug;
        private ModConfig config;
        private SorceryPersistence progression;

        public void Initialize(ModConfig config, AbilityRegistry abilities, SkillService skillService, SorceryEquipmentService equipmentService, SorceryPersistence persistence, ManualLogSource log)
        {
            if (registry != null) return;
            this.config = config;
            progression = persistence;
            registry = abilities;
            skills = skillService;
            equipment = equipmentService;
            logger = log;
            debug = config.DebugAbilityCount.Value > 0;
            useButton = new ButtonConfig
            {
                Name = ModConstants.UseAbility, ShortcutConfig = config.UseAbility,
                ActiveInGUI = false, ActiveInCustomGUI = false
            };
            switchButton = new ButtonConfig
            {
                Name = ModConstants.SwitchAbility, ShortcutConfig = config.SwitchAbility,
                ActiveInGUI = false, ActiveInCustomGUI = false
            };
            InputManager.Instance.AddButton(ModConstants.PluginGuid, useButton);
            InputManager.Instance.AddButton(ModConstants.PluginGuid, switchButton);
        }

        private void Update()
        {
            if (registry == null) return;
            var localPlayer = Player.m_localPlayer;
            if (!PlayerAuthority.IsLocalOwner(localPlayer)) localPlayer = null;
            if (attachedPlayer != localPlayer || (!controller && localPlayer))
            {
                DetachController();
                if (localPlayer)
                {
                    attachedPlayer = localPlayer;
                    controller = localPlayer.GetComponent<AbilityController>();
                    if (!controller) controller = localPlayer.gameObject.AddComponent<AbilityController>();
                    controller.Initialize(localPlayer, registry, skills, equipment, progression, logger);
                    controller.enabled = true;
                }
            }

            // Dedicated servers, menus and transitions have no usable local player/HUD.
            if (SorceryUI.GameplayBlocked || !localPlayer || !controller || !PlayerAuthority.IsWorldReady
                || ZInput.instance == null || !Hud.instance || !GameCamera.instance)
                return;

            if (IsGameplayButtonDown(switchButton, config.SwitchAbility.Value))
            {
                var result = controller.SelectNextAbility();
                if (debug) logger.LogInfo("[DEBUG] Switch: " + result.Failure + "; selected=" + controller.SelectedAbilityId);
            }
            if (IsGameplayButtonDown(useButton, config.UseAbility.Value))
            {
                var result = controller.UseSelectedAbility();
                if (result.Failure == AbilityFailure.RequiresFocus)
                    localPlayer.Message(MessageHud.MessageType.Center, ModConstants.FocusRequiredToken);
                if (!result.Success && config.EnableDebugLogging.Value) logger.LogDebug("Ability rejected: " + result.Failure);
                if (result.Success && config.EnableDebugLogging.Value)
                    logger.LogDebug("[DEBUG] Cast player=" + localPlayer.GetZDOID()
                        + "; owner=" + localPlayer.GetComponent<ZNetView>().GetZDO().GetOwner()
                        + "; ability=" + controller.SelectedAbilityId
                        + "; successes=" + controller.SuccessfulCastCount
                        + "; xpGrants=" + controller.XpGrantCount
                        + "; spent=" + controller.LastEitrSpent
                        + "; controllers=" + localPlayer.GetComponents<AbilityController>().Length);
                if (debug) logger.LogInfo("[DEBUG] Use: " + result.Failure + "; selected=" + controller.SelectedAbilityId);
            }
        }

        private static bool IsGameplayButtonDown(ButtonConfig button, KeyboardShortcut shortcut) =>
            GameplayShortcut.IsDown(shortcut, KeyDown, KeyHeld) && TakeInput(InputManager.Instance, button);

        private void DetachController()
        {
            if (controller)
            {
                controller.enabled = false;
                // Keep the sole Player-owned instance for a temporary interruption.
                // Player destruction or plugin shutdown performs final cleanup.
            }
            controller = null;
            attachedPlayer = null;
        }

        private void OnDisable() => DetachController();
    }
}
