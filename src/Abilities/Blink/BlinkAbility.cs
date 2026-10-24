using BepInEx.Logging;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class BlinkAbility : IUtilityAbility, IAbilityCastSettings
    {
        private readonly ModConfig config;
        private readonly BlinkEffectsSystem effects;
        private readonly SorceryPersistence progression;
        private readonly ManualLogSource logger;
        private readonly BlinkTargetResolver resolver;
        private readonly OffensiveShiftTargetResolver offensive;
        private readonly BlinkTeleport teleport = new BlinkTeleport();
        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            ModConstants.BlinkId, ModConstants.BlinkNameToken, ModConstants.BlinkDescriptionToken,
            new AbilityParameterDefinition(ModConstants.AllowAirBlinkParameter, ModConstants.AirBlinkNameToken, ModConstants.AirBlinkDescriptionToken),
            new AbilityParameterDefinition(DefensiveShiftIds.Active, DefensiveShiftIds.ActiveName, DefensiveShiftIds.ActiveDescription),
            new AbilityParameterDefinition(DefensiveShiftIds.Passive, DefensiveShiftIds.PassiveName, DefensiveShiftIds.PassiveDescription),
            new AbilityParameterDefinition(OffensiveShiftConfig.Id, OffensiveShiftConfig.Name, OffensiveShiftConfig.Description));

        public BlinkAbility(ModConfig config, SorceryPersistence progression, ManualLogSource logger, BlinkEffectsSystem effects = null,
            OffensiveShiftConfig offensiveConfig = null)
        {
            this.config = config;
            this.effects = effects;
            this.progression = progression;
            this.logger = logger;
            resolver = new BlinkTargetResolver(config);
            if (offensiveConfig != null) offensive = new OffensiveShiftTargetResolver(offensiveConfig, config);
        }

        public AbilityCastSettings GetCastSettings(AbilityContext context) => new AbilityCastSettings(
            BlinkBalance.Interpolate(context.Skills.GetLevel(context.Player), config.BlinkBaseEitrCost.Value,
                config.BlinkMinEitrCost.Value), config.BlinkCooldown.Value, config.BlinkSkillGain.Value);

        public AbilityResult Validate(AbilityContext context)
        {
            var range = BlinkBalance.Interpolate(context.Skills.GetLevel(context.Player),
                config.BlinkBaseDistance.Value, config.BlinkMaxDistance.Value);
            var allowAir = progression.AllowsAirBlink(context.Player);
            var target = BlinkTargetResult.Failed(BlinkFailure.NoSurface);
            UnityEngine.Quaternion? facing = null;
            if (offensive != null && progression.ModifierEnabled(context.Player, ModConstants.BlinkId, OffensiveShiftConfig.Id))
            {
                target = offensive.Resolve(context.Player, range, allowAir, out var rotation);
                if (target.Success) facing = rotation;
            }
            if (!target.Success) target = resolver.Resolve(context.Player, range, allowAir);
            if (!target.Success)
            {
                if (config.EnableDebugLogging.Value) logger.LogDebug("Blink target rejected: " + target.FailureReason);
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            }
            // Prepared state belongs to this single invocation, never to the shared ability.
            var origin = context.Player.transform.position;
            context.PreparedExecution = () =>
            {
                // A resource reservation may invoke callbacks. Re-resolve the live
                // target immediately before execution; a dead/moved/despawned target
                // falls back inside this same cast, without a second debit/cooldown.
                if (facing.HasValue)
                {
                    target = offensive.Resolve(context.Player, range, progression.AllowsAirBlink(context.Player), out var rotation);
                    if (target.Success) facing = rotation;
                    else
                    {
                        facing = null;
                        target = resolver.Resolve(context.Player, range, progression.AllowsAirBlink(context.Player));
                    }
                    if (!target.Success) return AbilityResult.Failed(AbilityFailure.InvalidTarget);
                }
                var result = teleport.Execute(context.Player, origin, target.Destination, facing);
                // Execution can still fail/rollback after validation. Publish in the same
                // frame only on success, with the preserved pre-teleport position.
                if (result.Success) effects?.Emit(context.Player, origin, context.Player.transform.position);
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
