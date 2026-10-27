using ReddeqsUtilitySorcery.Localization;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Debugging
{
    // Explicitly opt-in no-ops. Never grant XP, consume resources or change the world.
    internal sealed class DebugAbility : IUtilityAbility
    {
        public const string SuccessId = "debug.success";
        public const string RejectedId = "debug.rejected";
        private readonly bool reject;
        private readonly ManualLogSource logger;
        public AbilityDefinition Definition { get; }

        public DebugAbility(bool reject, ManualLogSource logger)
        {
            this.reject = reject;
            this.logger = logger;
            Definition = new AbilityDefinition(reject ? RejectedId : SuccessId,
                SorceryLocalizationKeys.Skills.UtilitySorceryName, SorceryLocalizationKeys.Skills.UtilitySorceryDescription);
        }

        public AbilityResult Validate(AbilityContext context) =>
            reject ? AbilityResult.Failed(AbilityFailure.Rejected) : AbilityResult.Succeeded();

        public AbilityResult Execute(AbilityContext context)
        {
            logger.LogInfo("[DEBUG] Executed no-op ability: " + Definition.Id);
            return AbilityResult.Succeeded();
        }
    }
}
