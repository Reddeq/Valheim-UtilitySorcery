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
        private readonly BlinkTeleport teleport = new BlinkTeleport();
        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            ModConstants.BlinkId, ModConstants.BlinkNameToken, ModConstants.BlinkDescriptionToken,
            new AbilityParameterDefinition(ModConstants.AllowAirBlinkParameter, ModConstants.AirBlinkNameToken));

        public BlinkAbility(ModConfig config, SorceryPersistence progression, ManualLogSource logger, BlinkEffectsSystem effects = null)
        {
            this.config = config;
            this.effects = effects;
            this.progression = progression;
            this.logger = logger;
            resolver = new BlinkTargetResolver(config);
        }

        public AbilityCastSettings GetCastSettings(AbilityContext context) => new AbilityCastSettings(
            BlinkBalance.Interpolate(context.Skills.GetLevel(context.Player), config.BlinkBaseEitrCost.Value,
                config.BlinkMinEitrCost.Value), config.BlinkCooldown.Value, config.BlinkSkillGain.Value);

        public AbilityResult Validate(AbilityContext context)
        {
            var range = BlinkBalance.Interpolate(context.Skills.GetLevel(context.Player),
                config.BlinkBaseDistance.Value, config.BlinkMaxDistance.Value);
            var target = resolver.Resolve(context.Player, range,
                progression.AllowsAirBlink(context.Player));
            if (!target.Success)
            {
                if (config.EnableDebugLogging.Value) logger.LogDebug("Blink target rejected: " + target.FailureReason);
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            }
            // Prepared state belongs to this single invocation, never to the shared ability.
            var origin = context.Player.transform.position;
            context.PreparedExecution = () =>
            {
                var result = teleport.Execute(context.Player, origin, target.Destination);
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
