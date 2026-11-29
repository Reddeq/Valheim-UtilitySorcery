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
        private SorceryAwakeningService awakening;
        private ManualLogSource logger;
        private ButtonConfig useButton;
        private ButtonConfig switchButton;
        private AbilityController controller;
        private Player attachedPlayer;
        private bool debug;
        private ModConfig config;
        private SorceryPersistence progression;
        private SorceryUI trance;
        private static SorceryInput current;
        private readonly AbilityHoldGesture gesture = new AbilityHoldGesture();
        private readonly AbilityHoldGesture shiftGesture = new AbilityHoldGesture();
        private string gestureAbility;
        private KeyboardShortcut gestureShortcut;
        private IAbilitySession gestureSession;
        private bool gestureUsesSuspension;
        internal static bool AllowsGameplayInput => current && current.attachedPlayer && current.controller
            && PlayerAuthority.IsLocalOwner(current.attachedPlayer) && PlayerAuthority.IsWorldReady
            && ZInput.instance != null && Hud.instance && GameCamera.instance && !SorceryUI.GameplayBlocked && !OdinRitual.BlocksInput
            && !current.attachedPlayer.InPlaceMode() && !Hud.IsPieceSelectionVisible() && !Hud.InRadial()
            && TakeInput(InputManager.Instance, current.useButton);
        internal static bool CapturesScroll => AllowsGameplayInput && current.controller.CapturesScroll;
        internal static bool CapturesInteraction => AllowsGameplayInput && (OdinAwakeningEncounter.CapturesInteraction(current.attachedPlayer) || Anomalies.AnomalyManager.CapturesInteraction(current.attachedPlayer) || current.controller.CapturesInteraction);
        internal static void UseInteraction()
        {
            if (!CapturesInteraction) return;
            if (OdinAwakeningEncounter.TryInteract(current.attachedPlayer)) return;
            if (Anomalies.AnomalyManager.TryInteract(current.attachedPlayer)) return;
            current.controller.Interact();
        }

        public void Initialize(ModConfig config, AbilityRegistry abilities, SkillService skillService, SorceryAwakeningService awakeningService, SorceryPersistence persistence, SorceryUI tranceUI, ManualLogSource log)
        {
            if (registry != null) return;
            current = this;
            this.config = config;
            progression = persistence;
            trance = tranceUI;
            registry = abilities;
            skills = skillService;
            awakening = awakeningService;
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
                    controller.Initialize(localPlayer, registry, skills, awakening, progression, logger);
                    controller.enabled = true;
                }
            }

            // Dedicated servers, menus and transitions have no usable local player/HUD.
            if (OdinRitual.BlocksInput || SorceryUI.GameplayBlocked || !localPlayer || !controller || !PlayerAuthority.IsWorldReady
                || ZInput.instance == null || !Hud.instance || !GameCamera.instance)
            { gesture.Cancel();controller?.CancelQuickThrow();return; }

            var usePressed = IsGameplayButtonDown(useButton, config.UseAbility.Value);
            // Route before selection/focus/resource checks, including an uninitiated player.
            // IsSitting uses Valheim's animation tag for both ground and furniture seats.
            if (usePressed && localPlayer.IsSitting())
            {
                gesture.Cancel();
                if (trance) trance.Open(localPlayer);
                return; // A rejected trance attempt must never fall through to casting.
            }

            if (IsGameplayButtonDown(switchButton, config.SwitchAbility.Value))
            {
                gesture.Cancel();controller.CancelQuickThrow();
                var result = controller.SelectNextAbility();
                if (debug) logger.LogInfo("[DEBUG] Switch: " + result.Failure + "; selected=" + controller.SelectedAbilityId);
            }
            var quickInputAllowed=AllowsGameplayInput&&Application.isFocused&&!localPlayer.IsDead()
                &&!localPlayer.IsTeleporting()&&!localPlayer.InCutscene()&&!localPlayer.IsAttached();
            if(!quickInputAllowed){gesture.Cancel();controller.CancelQuickThrow();}
            // Route creature casts before the existing tap/hold gesture. Shift+use is exclusive.
            if (usePressed && quickInputAllowed && !controller.HasSession && controller.TryCreatureForce(
                KeyHeld(KeyCode.LeftShift) || KeyHeld(KeyCode.RightShift)))
            { gesture.Cancel(); gestureSession = null; return; }
            // Offensive Shift aim: tap casts ordinary Shift, hold aims, release commits or
            // cancels. Kept separate from the telekinesis gesture so Quick Throw/suspension
            // routing is untouched (quick.Available is false unless Telekinesis is selected).
            if (controller.OffensiveAimActive)
            {
                if (!quickInputAllowed) controller.CancelOffensiveAim();
                else if (!KeyHeld(config.UseAbility.Value.MainKey)) controller.ReleaseOffensiveAim();
                usePressed = false;
                shiftGesture.Reset();
            }
            else if (quickInputAllowed && controller.OffensiveAimAvailable)
            {
                if (usePressed)
                {
                    shiftGesture.Press(Time.realtimeSinceStartup, controller.OffensiveAimHoldSeconds);
                    usePressed = false;
                }
                var shiftAction = shiftGesture.Active
                    ? shiftGesture.Tick(KeyHeld(config.UseAbility.Value.MainKey), GameplayShortcut.ModifiersHeld(config.UseAbility.Value, KeyHeld), Time.realtimeSinceStartup)
                    : AbilityGestureAction.None;
                if (shiftAction == AbilityGestureAction.Hold)
                {
                    controller.StartOffensiveAim();
                    shiftGesture.Reset();
                }
                else if (shiftAction == AbilityGestureAction.Tap) usePressed = true;
            }
            else shiftGesture.Reset();
            var quick=Abilities.Telekinesis.QuickThrowService.Current;
            var suspension=Abilities.Telekinesis.SuspensionService.Current;
            var suspensionAvailable=suspension&&suspension.Available(localPlayer);
            if(gesture.Pending&&(gestureAbility!=controller.SelectedAbilityId
                ||(gestureUsesSuspension?!suspensionAvailable:quick?.Available(localPlayer)!=true)
                ||!gestureShortcut.Equals(config.UseAbility.Value)||gestureSession!=null&&!ReferenceEquals(gestureSession,controller.ActiveSession)))gesture.Cancel();
            if(usePressed&&quickInputAllowed&&(suspensionAvailable||quick?.Available(localPlayer)==true))
            {
                gestureAbility=controller.SelectedAbilityId;gestureShortcut=config.UseAbility.Value;
                gestureSession=controller.ActiveSession;
                gestureUsesSuspension=suspensionAvailable&&(controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession
                    ||suspension.HasAimed(localPlayer)||quick?.Available(localPlayer)!=true);
                gesture.Press(Time.realtimeSinceStartup,gestureUsesSuspension?suspension.Config.ActivationHoldSeconds.Value:quick.Config.HoldThreshold.Value,
                    suspensionAvailable&&controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession||!controller.HasSession);
                usePressed=false;
            }
            var action=gesture.Active?gesture.Tick(KeyHeld(config.UseAbility.Value.MainKey),
                GameplayShortcut.ModifiersHeld(config.UseAbility.Value,KeyHeld),Time.realtimeSinceStartup):AbilityGestureAction.None;
            if(!gesture.Active)gestureSession=null;
            if(action==AbilityGestureAction.Hold)
            {
                var holdAction=Abilities.Telekinesis.SuspensionRules.HoldAction(suspensionAvailable,
                    controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession,controller.HasSession,
                    suspensionAvailable&&!controller.HasSession&&suspension.HasAimed(localPlayer),quick?.Available(localPlayer)==true);
                if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.Suspend)controller.SuspendHeld();
                else if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.Release)suspension.ReleaseAimed(localPlayer);
                else if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.QuickThrow)controller.UseQuickThrow();
            }
            if (usePressed||action==AbilityGestureAction.Tap)
            {
                var result = controller.UseSelectedAbility();
                if (!result.Success && config.EnableDebugLogging.Value) logger.LogDebug("Ability rejected: " + result.Failure);
                if (result.Success && config.EnableDebugLogging.Value)
                    logger.LogDebug("[DEBUG] Cast player=" + localPlayer.GetZDOID()
                        + "; owner=" + localPlayer.GetComponent<ZNetView>().GetZDO().GetOwner()
                        + "; ability=" + controller.SelectedAbilityId
                        + "; successes=" + controller.SuccessfulCastCount
                        + "; xpGrants=" + controller.XpGrantCount
                        + "; spent=" + controller.LastConcentrationSpent
                        + "; controllers=" + localPlayer.GetComponents<AbilityController>().Length);
                if (debug) logger.LogInfo("[DEBUG] Use: " + result.Failure + "; selected=" + controller.SelectedAbilityId);
            }
            if (CapturesScroll)
            {
                var scroll = ZInput.GetMouseScrollWheel();
                if (scroll != 0f) controller.Scroll(Mathf.Sign(scroll));
            }
        }

        private static bool IsGameplayButtonDown(ButtonConfig button, KeyboardShortcut shortcut) =>
            GameplayShortcut.IsDown(shortcut, KeyDown, KeyHeld) && TakeInput(InputManager.Instance, button);

        private void DetachController()
        {
            gesture.Reset();
            gestureSession=null;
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
        private void OnApplicationFocus(bool focused) { if(!focused){gesture.Cancel();controller?.CancelQuickThrow();} }
        private void OnDestroy() { if (current == this) current = null; }
    }
}
