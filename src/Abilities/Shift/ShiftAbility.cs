using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class ShiftAbility : IUtilityAbility, IAbilityCastSettings
    {
        private readonly ModConfig config;
        private readonly SorceryPersistence progression;
        private readonly ManualLogSource logger;
        private readonly ShiftEffectsSystem effects;
        private readonly ShiftTargetResolver resolver;
        private readonly OffensiveShiftTargetResolver offensive;
        private readonly OffensiveShiftConfig offensiveConfig;
        private readonly OffensiveShiftBuffService offensiveBuff;
        private readonly ShiftTeleport teleport;
        public AbilityDefinition Definition { get; }
        public ShiftAbility(ModConfig config, SorceryPersistence progression, ManualLogSource logger, ShiftEffectsSystem effects = null, OffensiveShiftConfig offensiveConfig = null, OffensiveShiftBuffService offensiveBuff = null)
        {
            this.config = config; this.progression = progression; this.logger = logger; this.effects = effects;
            this.offensiveConfig = offensiveConfig; this.offensiveBuff = offensiveBuff;
            resolver = new ShiftTargetResolver(config);
            if (offensiveConfig != null) offensive = new OffensiveShiftTargetResolver(offensiveConfig, config);
            teleport = new ShiftTeleport();
            Definition = new AbilityDefinition(AbilityIds.Shift, SorceryLocalizationKeys.Abilities.ShiftName, SorceryLocalizationKeys.Abilities.ShiftDescription,
                new AbilityParameterDefinition(ModifierIds.AirShift, SorceryLocalizationKeys.Modifiers.AirShiftName, SorceryLocalizationKeys.Modifiers.AirShiftDescription),
                new AbilityParameterDefinition(ModifierIds.ActiveDefensiveShift, SorceryLocalizationKeys.Modifiers.ActiveDefensiveShiftName, SorceryLocalizationKeys.Modifiers.ActiveDefensiveShiftDescription),
                new AbilityParameterDefinition(ModifierIds.PassiveDefensiveShift, SorceryLocalizationKeys.Modifiers.PassiveDefensiveShiftName, SorceryLocalizationKeys.Modifiers.PassiveDefensiveShiftDescription),
                new AbilityParameterDefinition(ModifierIds.OffensiveShift, SorceryLocalizationKeys.Modifiers.OffensiveShiftName, SorceryLocalizationKeys.Modifiers.OffensiveShiftDescription),
                new AbilityParameterDefinition(ModifierIds.Acceleration, SorceryLocalizationKeys.Modifiers.AccelerationName, SorceryLocalizationKeys.Modifiers.AccelerationDescription));
        }
        public AbilityCastSettings GetCastSettings(AbilityContext context) => new AbilityCastSettings(
            (context.PreparedOffensive ? AbilityBalanceRuntime.Offensive(context.Player) : AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift)).Cost,
            config.ShiftCooldown.Value, config.ShiftSkillGain.Value);

        // Hold-to-aim is offered only while the offensive modifier is learned/enabled and
        // its targeting is on. A tap always casts ordinary Shift regardless of this.
        internal bool AimAvailable(Player player) => offensive != null
            && offensiveConfig.Enabled.Value && offensiveConfig.TargetingEnabled.Value
            && progression.ModifierEnabled(player, AbilityIds.Shift, ModifierIds.OffensiveShift);
        internal float AimHoldSeconds => offensiveConfig?.AimHoldSeconds.Value ?? 0.25f;
        internal AbilityResult StartAim(AbilityContext context)
        {
            if (!AimAvailable(context.Player)) return AbilityResult.Failed(AbilityFailure.Rejected);
            context.StartSession?.Invoke(new OffensiveShiftAimSession(context.Player, offensive, progression, effects));
            return AbilityResult.Succeeded();
        }

        private bool CanPay(Player player, bool offensiveCast = false) => Concentration.ConcentrationService.Current?.CanSpend(player,
            (offensiveCast ? AbilityBalanceRuntime.Offensive(player) : AbilityBalanceRuntime.Get(player, AbilityIds.Shift)).Cost) == true;
        internal bool PreviewOrdinary(Player player) => CanPay(player) && resolver.Resolve(player,
            AbilityBalanceRuntime.Get(player, AbilityIds.Shift).Range, progression.AllowsAirShift(player)).Success;
        internal bool VerticalEnabled(Player player) => progression.AllowsAirShift(player);
        internal bool PreviewVertical(Player player) => VerticalEnabled(player) && CanPay(player)
            && resolver.ResolveVertical(player, AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.AirShift).VerticalHeight).Success;
        internal bool PreviewOffensive(Player player) => AimAvailable(player) && CanPay(player, true)
            && offensive.ResolveAim(player, AbilityBalanceRuntime.Get(player, AbilityIds.Shift).Range, progression.AllowsAirShift(player)).Success;

        public AbilityResult Validate(AbilityContext context)
        {
            var player = context.Player;
            var range = AbilityBalanceRuntime.Get(player, AbilityIds.Shift).Range;
            var allowAir = progression.AllowsAirShift(player);
            if (context.VerticalShiftRequested == true && !allowAir) return AbilityResult.Failed(AbilityFailure.Rejected);
            var vertical = VerticalShiftRules.Enabled(allowAir,
                context.VerticalShiftRequested ?? Input.SorceryInput.VerticalModifierHeld);
            var height = vertical ? AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.AirShift).VerticalHeight : 0;
            var target = ShiftTargetResult.Failed(ShiftFailure.NoSurface);
            Quaternion? facing = null;
            // Only the aim-release commit forces offensive targeting; a plain tap never does.
            var offensiveCommit = context.OffensiveAimCommit && AimAvailable(player);
            if (offensiveCommit)
            {
                var solution = offensive.ResolveAim(player, range, allowAir);
                if (solution.Success)
                {
                    target = ShiftTargetResult.Found(solution.Destination, ShiftDestinationType.Surface);
                    facing = solution.Facing;
                }
            }
            else if (vertical) target = resolver.ResolveVertical(player, height);
            else target = resolver.Resolve(player, range, allowAir);
            if (!target.Success)
            {
                if (config.DebugMode.Value) logger?.LogWarning("Shift target rejected: " + target.FailureReason);
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            }
            var origin = player.transform.position;
            context.PreparedOffensive = offensiveCommit;
            context.PreparedExecution = () =>
            {
                if (offensiveCommit)
                {
                    // Re-resolve live: the target may have died/moved during cost reservation.
                    var solution = offensive.ResolveAim(player, range, progression.AllowsAirShift(player));
                    // A missed commit cancels instead of falling back to ordinary Shift;
                    // the controller refunds the reserved cost and applies no cooldown.
                    if (!solution.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                    var commitResult = teleport.Execute(player, origin, solution.Destination, solution.Facing);
                    if (commitResult.Success)
                    {
                        offensiveBuff?.Grant(player, AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.OffensiveShift).DamageBonusPercent);
                        effects?.Emit(player, origin, player.transform.position, arrivalSound: false);
                        if (offensiveConfig.AutoAttack.Value) TryAutoAttack(player, solution.Target);
                    }
                    return commitResult;
                }
                var destinationType = target.DestinationType;
                var destination = target.Destination;
                if (vertical)
                {
                    var liveHeight = AbilityBalanceRuntime.Get(player, AbilityIds.Shift, ModifierIds.AirShift).VerticalHeight;
                    var live = resolver.ResolveVertical(player, liveHeight);
                    if (!live.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                    destinationType = live.DestinationType;
                    destination = live.Destination;
                }
                else
                {
                    var live = resolver.Resolve(player, range, progression.AllowsAirShift(player));
                    if (!live.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                    destinationType = live.DestinationType;
                    destination = live.Destination;
                }
                var result = teleport.Execute(player, origin, destination, facing, destinationType == ShiftDestinationType.Air);
                if (result.Success) effects?.Emit(player, origin, player.transform.position, arrivalSound: vertical);
                return result;
            };
            return AbilityResult.Succeeded();
        }

        // One melee swing at the target right after the rear teleport. The native attack
        // hooks consume the offensive buff for the bonus. A refused windup (low stamina,
        // stagger, etc.) leaves the buff for a manual swing rather than undoing the teleport.
        private void TryAutoAttack(Player player, Component target)
        {
            if (!(target is Character character) || character.IsDead()) return;
            var weapon = player.GetCurrentWeapon();
            if (weapon?.m_shared?.m_attack == null) return;
            if (!OffensiveShiftRules.Melee(weapon.m_shared.m_attack.m_attackType, weapon.m_shared.m_skillType)) return;
            if (player.IsDead() || player.InAttack() || player.IsBlocking() || player.IsStaggering()) return;
            if (player.GetStamina() < weapon.m_shared.m_attack.m_attackStamina) return;
            var attack = weapon.m_shared.m_attack;
            var strikeOrigin = player.transform.position + Vector3.up * attack.m_attackHeight;
            var colliders = OffensiveShiftGeometry.Collect(character);
            if (OffensiveShiftGeometry.TryAttackPoint(colliders, strikeOrigin, out var point))
            {
                var direction = OffensiveShiftRules.HorizontalAim(strikeOrigin, point);
                if (direction.sqrMagnitude > 0.0001f)
                    player.SetLookDir(direction);
            }
            if (player.StartAttack(character, false))
                OffensiveShiftAttackFollow.Begin(player, character, attack.m_attackRange,
                    offensiveConfig.AttackMagnetism.Value, config.ShiftVfxEnabled.Value,
                    config.DebugMode.Value || config.EnableDebugLogging.Value ? logger : null);
        }

        public AbilityResult Execute(AbilityContext context)
        {
            var prepared = context.PreparedExecution;
            context.PreparedExecution = null;
            return prepared?.Invoke() ?? AbilityResult.Failed(AbilityFailure.InvalidTarget);
        }
    }
}
