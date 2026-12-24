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
        // Use the physical mouse API for standard buttons (including the two side
        // buttons), not the keyboard-key route. Share the same readers with Trance.
        internal static readonly Func<KeyCode, bool> KeyDown = key =>
        {
            int button = GameplayShortcut.MouseButtonIndex(key);
            return button >= 0 && button <= 4 ? UnityInput.Current.GetMouseButtonDown(button)
                : UnityInput.Current.GetKeyDown(key);
        };
        internal static readonly Func<KeyCode, bool> KeyHeld = key =>
        {
            int button = GameplayShortcut.MouseButtonIndex(key);
            return button >= 0 && button <= 4 ? UnityInput.Current.GetMouseButton(button)
                : UnityInput.Current.GetKey(key);
        };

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
        private readonly GamepadAbilityGesture gamepadGesture = new GamepadAbilityGesture();
        private string gestureAbility;
        private KeyboardShortcut gestureShortcut;
        private IAbilitySession gestureSession;
        private bool gestureUsesSuspension, gestureGamepad, shiftGestureGamepad, gestureTapOnly, gestureAllowsPush;
        internal static bool AllowsGameplayInput => current && current.attachedPlayer && current.controller
            && PlayerAuthority.IsLocalOwner(current.attachedPlayer) && PlayerAuthority.IsWorldReady
            && ZInput.instance != null && Hud.instance && GameCamera.instance && !SorceryUI.GameplayBlocked && !OdinRitual.BlocksInput
            && !current.attachedPlayer.InPlaceMode() && !Hud.IsPieceSelectionVisible() && !Hud.InRadial()
            && TakeInput(InputManager.Instance, current.useButton);
        internal static bool AllowsAbilityInput => AllowsGameplayInput && Application.isFocused
            && AbilityInputState.CanCast(current.attachedPlayer);
        // Private world encounters are interactions, not deliberate casts.
        internal static bool AllowsWorldInteraction => AllowsGameplayInput && Application.isFocused
            && AbilityInputState.CanInteract(current.attachedPlayer);
        // The preview reads the same physical modifiers as the input routes; no commands are consumed.
        internal static bool PullModifierHeld => KeyHeld(KeyCode.LeftShift) || KeyHeld(KeyCode.RightShift);
        internal static bool VerticalModifierHeld => ZInput.instance != null
            && (ZInput.GetButton("Crouch") || ZInput.GetButton("JoyCrouch"));
        internal static bool GamepadContext => ZInput.instance != null && ZInput.IsGamepadActive();
        internal static bool GamepadAlternateAvailable => current && current.gamepadGesture.AlternateAvailable;
        internal static bool CapturesScroll => AllowsAbilityInput && current.controller.CapturesScroll;
        internal static bool CapturesHeldInteraction => AllowsAbilityInput && current.controller.CapturesInteraction;
        internal static bool CapturesInteraction => current && current.controller
            && (current.controller.CapturesInteraction ? CapturesHeldInteraction
                : AllowsWorldInteraction && (OdinAwakeningEncounter.CapturesInteraction(current.attachedPlayer)
                    || Anomalies.AnomalyManager.CapturesInteraction(current.attachedPlayer)));
        internal static GamepadAbilityButton SampleGamepad()
        {
            var input = ZInput.instance;
            if (!current || input == null) return GamepadAbilityButton.None;
            var held = GamepadAbilityInput.ReadHeld(input);
            var block = GamepadAbilityInput.IsHeld(input, GamepadAbilityInput.Block);
            var enabled = InputHooks.GamepadEnabled && ZInput.IsGamepadActive() && AllowsAbilityInput
                && !current.HasGestureFrom(gamepad: false);
            current.gamepadGesture.Sample(held, block, enabled, enabled ? current.controller.SelectedAbilityId : null);
            return current.gamepadGesture.Captured;
        }
        internal static void UseInteraction()
        {
            if (!CapturesInteraction) return;
            // A held object owns the interaction press until launch/release.
            // Nearby anomaly/awakening prompts must not steal a throw.
            if (CapturesHeldInteraction) { current.controller.Interact(); return; }
            if (!AllowsWorldInteraction) return;
            if (OdinAwakeningEncounter.TryInteract(current.attachedPlayer)) return;
            Anomalies.AnomalyManager.TryInteract(current.attachedPlayer);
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
            SampleGamepad();
            AbilityInteractionInput.PollKeyboard();
            if (!gamepadGesture.ModifierHeld) CancelGamepadUse();
            if (!AllowsGameplayInput || !Application.isFocused)
            { CancelPendingInput(); return; }

            var usePressed = IsGameplayButtonDown(useButton, config.UseAbility.Value);
            // IsSitting covers ground and furniture seats. G is reserved for Trance
            // while seated; no cast, ability selection or queued gesture may follow.
            if (localPlayer.IsSitting())
            {
                CancelPendingInput();
                if (usePressed && trance && AbilityInputState.CanEnterTrance(localPlayer)) trance.Open(localPlayer);
                return;
            }

            // Gate the entire dispatch, not just hold gestures. Never replay a
            // tap/release/alternate command after an incapacitating animation.
            var quickInputAllowed = AllowsAbilityInput;
            if (!quickInputAllowed) { CancelPendingInput(); return; }

            var gamepadCommands = gamepadGesture.TakeCommands();
            if (IsGameplayButtonDown(switchButton, config.SwitchAbility.Value) || (gamepadCommands & GamepadAbilityButton.Switch) != 0)
            {
                CancelGamepadUse();
                gamepadCommands = GamepadAbilityButton.None;
                gesture.Cancel();controller.CancelQuickThrow();
                var result = controller.SelectNextAbility();
                if (debug) logger.LogInfo("[DEBUG] Switch: " + result.Failure + "; selected=" + controller.SelectedAbilityId);
            }
            if ((gamepadCommands & GamepadAbilityButton.Alternate) != 0 && quickInputAllowed)
            {
                CancelGamepadUse();
                controller.NoteContextActivity();
                RouteGamepadAlternate();
                return;
            }
            if (HasGestureFrom(gamepad: true)) usePressed = false;
            else if (usePressed) gamepadGesture.CancelUse(); // Keyboard wins simultaneous fresh use presses.
            var useGamepad = !usePressed && (gamepadCommands & GamepadAbilityButton.Use) != 0;
            usePressed |= useGamepad;
            if (usePressed && quickInputAllowed) controller.NoteContextActivity();
            // Pull remains an immediate keyboard chord. Push shares the primary tap/hold
            // gesture with Quick Throw, just as on gamepad: never cast it on key-down.
            var pullPressed = usePressed && !useGamepad && PullModifierHeld;
            if (pullPressed && quickInputAllowed && !controller.HasSession && controller.TryCreatureForce(true))
            { gesture.Cancel(); gestureSession = null; return; }
            // Offensive Shift aim: tap casts ordinary Shift, hold aims, release commits or
            // cancels. Kept separate from the telekinesis gesture so Quick Throw/suspension
            // routing is untouched (quick.Available is false unless Telekinesis is selected).
            if (controller.OffensiveAimActive)
            {
                if (!quickInputAllowed) controller.CancelOffensiveAim();
                else if (!UseHeld(shiftGestureGamepad)) controller.ReleaseOffensiveAim();
                usePressed = false;
                shiftGesture.Reset();
            }
            else if (quickInputAllowed)
            {
                var canAim = controller.OffensiveAimAvailable;
                var gamepadShift = controller.SelectedAbilityId == AbilityIds.Shift && (useGamepad || shiftGestureGamepad && shiftGesture.Active);
                if (!canAim && !gamepadShift) shiftGesture.Reset();
                else if (usePressed)
                {
                    shiftGestureGamepad = useGamepad;
                    shiftGesture.Press(Time.realtimeSinceStartup, controller.OffensiveAimHoldSeconds, canAim);
                    usePressed = false;
                }
                var shiftAction = shiftGesture.Active
                    ? shiftGesture.Tick(UseHeld(shiftGestureGamepad), UseModifiersHeld(shiftGestureGamepad), Time.realtimeSinceStartup)
                    : AbilityGestureAction.None;
                if (shiftAction == AbilityGestureAction.Hold)
                {
                    if (shiftGestureGamepad) gamepadGesture.CommitHold();
                    controller.StartOffensiveAim();
                    shiftGesture.Reset();
                }
                else if (shiftAction == AbilityGestureAction.Tap)
                {
                    usePressed = true;
                    useGamepad = shiftGestureGamepad;
                }
            }
            else shiftGesture.Reset();
            if(controller.QuickThrowAiming)
            {
                if(!UseModifiersHeld(gestureGamepad) || !gestureGamepad&&!gestureShortcut.Equals(config.UseAbility.Value))
                { controller.CancelQuickThrow(); gesture.Cancel(); }
                else if(!UseHeld(gestureGamepad))controller.ReleaseQuickThrow();
                usePressed=false;
            }
            var quick=Abilities.Telekinesis.QuickThrowService.Current;
            var suspension=Abilities.Telekinesis.SuspensionService.Current;
            var suspensionAvailable=suspension&&suspension.Available(localPlayer);
            var quickAvailable = quick?.Available(localPlayer) == true;
            var gamepadTelekinesis = useGamepad && controller.SelectedAbilityId == AbilityIds.Telekinesis;
            var pushAvailable = quickInputAllowed && !controller.HasSession
                && controller.SelectedAbilityId == AbilityIds.Telekinesis
                && AbilityBalanceRuntime.CreatureForceAvailable(localPlayer, ModifierIds.Push);
            if(gesture.Pending&&(gestureAbility!=controller.SelectedAbilityId
                ||(!gestureTapOnly&&(gestureUsesSuspension?!suspensionAvailable:!quickAvailable))
                ||(gestureTapOnly&&!gestureGamepad&&!pushAvailable)
                ||!gestureGamepad&&!gestureShortcut.Equals(config.UseAbility.Value)||gestureSession!=null&&!ReferenceEquals(gestureSession,controller.ActiveSession)))gesture.Cancel();
            if(usePressed&&quickInputAllowed&&(suspensionAvailable||quickAvailable||gamepadTelekinesis||pushAvailable&&!pullPressed))
            {
                gestureAbility=controller.SelectedAbilityId;gestureShortcut=config.UseAbility.Value;
                gestureGamepad = useGamepad;
                gestureTapOnly = !suspensionAvailable && !quickAvailable;
                gestureAllowsPush = (useGamepad || !pullPressed) && !controller.HasSession;
                gestureSession=controller.ActiveSession;
                gestureUsesSuspension=suspensionAvailable&&(controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession
                    ||suspension.HasAimed(localPlayer)||!quickAvailable);
                gesture.Press(Time.realtimeSinceStartup,gestureUsesSuspension?suspension.Config.ActivationHoldSeconds.Value:quick?.Config.HoldThreshold.Value ?? 0f,
                    !gestureTapOnly && (suspensionAvailable&&controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession||!controller.HasSession));
                usePressed=false;
            }
            var action=gesture.Active?gesture.Tick(UseHeld(gestureGamepad),UseModifiersHeld(gestureGamepad),Time.realtimeSinceStartup):AbilityGestureAction.None;
            if(!gesture.Active)gestureSession=null;
            if(action==AbilityGestureAction.Hold)
            {
                if (gestureGamepad) gamepadGesture.CommitHold();
                var holdAction=Abilities.Telekinesis.SuspensionRules.HoldAction(suspensionAvailable,
                    controller.ActiveSession is Abilities.Telekinesis.TelekinesisSession,controller.HasSession,
                    suspensionAvailable&&!controller.HasSession&&suspension.HasAimed(localPlayer),quickAvailable);
                if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.Suspend)controller.SuspendHeld();
                else if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.Release)suspension.ReleaseAimed(localPlayer);
                else if(holdAction==Abilities.Telekinesis.SuspensionHoldAction.QuickThrow)controller.UseQuickThrow();
            }
            if (usePressed||action==AbilityGestureAction.Tap)
            {
                var gamepadCast = action == AbilityGestureAction.Tap ? gestureGamepad : useGamepad;
                // A committed hold (even a failed throw) never produces Tap on release.
                if (action == AbilityGestureAction.Tap && gestureAllowsPush && quickInputAllowed
                    && !controller.HasSession && controller.TryCreatureForce(false)) return;
                var result = gamepadCast ? controller.UseGamepadAbility() : controller.UseSelectedAbility();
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

        private bool HasGestureFrom(bool gamepad) => gesture.Active && gestureGamepad == gamepad
            || (shiftGesture.Active || controller.OffensiveAimActive) && shiftGestureGamepad == gamepad;

        private bool UseHeld(bool gamepad) => gamepad ? gamepadGesture.UseHeld : KeyHeld(config.UseAbility.Value.MainKey);
        private bool UseModifiersHeld(bool gamepad) => gamepad ? gamepadGesture.ModifierHeld
            : GameplayShortcut.ModifiersHeld(config.UseAbility.Value, KeyHeld);

        private void RouteGamepadAlternate()
        {
            if (controller.SelectedAbilityId == AbilityIds.Shift && !controller.HasSession)
                controller.UseGamepadAbility(verticalShift: true);
            else if (controller.SelectedAbilityId == AbilityIds.Telekinesis && !controller.HasSession)
                controller.TryCreatureForce(pull: true);
        }

        private void CancelGamepadUse()
        {
            gamepadGesture.CancelUse();
            if (gestureGamepad) { if(controller && controller.QuickThrowAiming)controller.CancelQuickThrow(); gesture.Reset(); gestureSession = null; }
            if (shiftGestureGamepad) { shiftGesture.Reset(); if (controller) controller.CancelOffensiveAim(); }
        }

        private void CancelPendingInput()
        {
            CancelGamepadUse();
            gamepadGesture.TakeCommands();
            gesture.Reset();
            shiftGesture.Reset();
            gestureSession = null;
            if (controller) controller.InterruptInput();
        }

        private void DetachController()
        {
            CancelPendingInput();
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
        private void OnApplicationFocus(bool focused)
        { if (!focused) CancelPendingInput(); }
        private void OnDestroy() { if (current == this) current = null; }
    }
}
