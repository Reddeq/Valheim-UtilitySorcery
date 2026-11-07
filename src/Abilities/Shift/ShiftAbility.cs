using ReddeqsUtilitySorcery.Localization;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class ShiftAbility : IUtilityAbility, IAbilityCastSettings
    {
        private readonly ModConfig config;
        private readonly ShiftEffectsSystem effects;
        private readonly SorceryPersistence progression;
        private readonly ManualLogSource logger;
        private readonly ShiftTargetResolver resolver;
        private readonly OffensiveShiftTargetResolver offensive;
        private readonly OffensiveShiftBuffService offensiveBuff;
        private readonly ShiftTeleport teleport = new ShiftTeleport();
        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            AbilityIds.Shift, SorceryLocalizationKeys.Abilities.ShiftName, SorceryLocalizationKeys.Abilities.ShiftDescription,
            new AbilityParameterDefinition(ModifierIds.AirShift, SorceryLocalizationKeys.Modifiers.AirShiftName, SorceryLocalizationKeys.Modifiers.AirShiftDescription),
            new AbilityParameterDefinition(ModifierIds.ActiveDefensiveShift, SorceryLocalizationKeys.Modifiers.ActiveDefensiveShiftName, SorceryLocalizationKeys.Modifiers.ActiveDefensiveShiftDescription),
            new AbilityParameterDefinition(ModifierIds.PassiveDefensiveShift, SorceryLocalizationKeys.Modifiers.PassiveDefensiveShiftName, SorceryLocalizationKeys.Modifiers.PassiveDefensiveShiftDescription),
            new AbilityParameterDefinition(ModifierIds.OffensiveShift, SorceryLocalizationKeys.Modifiers.OffensiveShiftName, SorceryLocalizationKeys.Modifiers.OffensiveShiftDescription));

        public ShiftAbility(ModConfig config, SorceryPersistence progression, ManualLogSource logger, ShiftEffectsSystem effects = null,
            OffensiveShiftConfig offensiveConfig = null, OffensiveShiftBuffService offensiveBuff = null)
        {
            this.config = config;
            this.effects = effects;
            this.progression = progression;
            this.logger = logger;
            this.offensiveBuff = offensiveBuff;
            resolver = new ShiftTargetResolver(config);
            if (offensiveConfig != null) offensive = new OffensiveShiftTargetResolver(offensiveConfig, config);
        }

        public AbilityCastSettings GetCastSettings(AbilityContext context) => new AbilityCastSettings(
            (context.PreparedOffensive ? AbilityBalanceRuntime.Offensive(context.Player)
                : AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift)).Cost, config.ShiftCooldown.Value, config.ShiftSkillGain.Value);

        public AbilityResult Validate(AbilityContext context)
        {
            var range = AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift).Range;
            var allowAir = progression.AllowsAirShift(context.Player);
            // Native Sneak bindings in this Valheim version are Crouch/JoyCrouch.
            // Read held input, not the toggled sneaking pose (which also ends in air).
            var vertical = VerticalShiftRules.Enabled(allowAir, ZInput.GetButton("Crouch") || ZInput.GetButton("JoyCrouch"));
            var height = vertical ? AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift, ModifierIds.AirShift).VerticalHeight : 0;
            var target = ShiftTargetResult.Failed(ShiftFailure.NoSurface);
            UnityEngine.Quaternion? facing = null;
            if (vertical) target = resolver.ResolveVertical(context.Player, height);
            else if (offensive != null && progression.ModifierEnabled(context.Player, AbilityIds.Shift, ModifierIds.OffensiveShift))
            {
                target = offensive.Resolve(context.Player, range, allowAir, out var rotation);
                if (target.Success) facing = rotation;
            }
            if (!vertical && !target.Success) target = resolver.Resolve(context.Player, range, allowAir);
            if (!target.Success)
            {
                if (config.EnableDebugLogging.Value) logger.LogDebug("Shift target rejected: " + target.FailureReason);
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            }
            // Prepared state belongs to this single invocation, never to the shared ability.
            context.PreparedOffensive = facing.HasValue;
            var origin = context.Player.transform.position;
            context.PreparedExecution = () =>
            {
                // A resource reservation may invoke callbacks. Re-resolve the live
                // target immediately before execution; a dead/moved/despawned target
                // falls back inside this same cast, without a second debit/cooldown.
                if (vertical)
                {
                    if (!progression.AllowsAirShift(context.Player)) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                    target = resolver.ResolveVertical(context.Player, height);
                    if (!target.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                }
                else if (facing.HasValue)
                {
                    target = offensive.Resolve(context.Player, range, progression.AllowsAirShift(context.Player), out var rotation);
                    if (target.Success) facing = rotation;
                    else
                    {
                        facing = null;
                        target = resolver.Resolve(context.Player, range, progression.AllowsAirShift(context.Player));
                    }
                    if (!target.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                }
                var result = teleport.Execute(context.Player, origin, target.Destination, facing, preserveFallState: vertical);
                // Execution can still fail/rollback after validation. Publish in the same
                // frame only on success, with the preserved pre-teleport position.
                if (result.Success)
                {
                    if (context.PreparedOffensive && !facing.HasValue)
                    {
                        // A target can disappear after payment. Successful ordinary
                        // fallback owes only the ordinary Shift price.
                        context.RefundedConcentration = AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift, ModifierIds.OffensiveShift).Cost;
                        Concentration.ConcentrationService.Current?.Refund(context.Player, context.RefundedConcentration);
                    }
                    if (facing.HasValue) offensiveBuff?.Grant(context.Player,
                        AbilityBalanceRuntime.Get(context.Player, AbilityIds.Shift, ModifierIds.OffensiveShift).DamageBonusPercent);
                    effects?.Emit(context.Player, origin, context.Player.transform.position, arrivalSound: vertical);
                }
                return result;
            };
            return AbilityResult.Succeeded();
        }

        public AbilityResult Execute(AbilityContext context)
        {
            var execute = context.PreparedExecution;
            context.PreparedExecution = null;
            return execute != null ? execute() : AbilityResult.Failed(AbilityFailure.InvalidTarget);
        }
    }
}
