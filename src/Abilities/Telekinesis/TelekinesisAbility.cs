using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisAbility : IUtilityAbility
    {
        private readonly TelekinesisConfig config;
        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            AbilityIds.Telekinesis, SorceryLocalizationKeys.Abilities.TelekinesisName, SorceryLocalizationKeys.Abilities.TelekinesisDescription,
            new AbilityParameterDefinition(ModifierIds.Impulse, SorceryLocalizationKeys.Modifiers.ImpulseName, SorceryLocalizationKeys.Modifiers.ImpulseDescription),
            new AbilityParameterDefinition(ModifierIds.Recall, SorceryLocalizationKeys.Modifiers.RecallName, SorceryLocalizationKeys.Modifiers.RecallDescription),
            new AbilityParameterDefinition(ModifierIds.QuickThrow, SorceryLocalizationKeys.Modifiers.QuickThrowName, SorceryLocalizationKeys.Modifiers.QuickThrowDescription),
            new AbilityParameterDefinition(ModifierIds.Suspension, SorceryLocalizationKeys.Modifiers.SuspensionName, SorceryLocalizationKeys.Modifiers.SuspensionDescription),
            new AbilityParameterDefinition(ModifierIds.Push, SorceryLocalizationKeys.Modifiers.PushName, SorceryLocalizationKeys.Modifiers.PushDescription),
            new AbilityParameterDefinition(ModifierIds.Pull, SorceryLocalizationKeys.Modifiers.PullName, SorceryLocalizationKeys.Modifiers.PullDescription),
            new AbilityParameterDefinition(ModifierIds.WaterWard, SorceryLocalizationKeys.Modifiers.WaterWardName, SorceryLocalizationKeys.Modifiers.WaterWardDescription));
        internal TelekinesisAbility(TelekinesisConfig config) { this.config = config; }
        internal AbilityResult QuickThrow(AbilityContext context) => QuickThrowService.Current!=null
            ?QuickThrowService.Current.Begin(context,config):AbilityResult.Failed(AbilityFailure.Rejected);

        internal AbilityResult PreviewTarget(Player player, out TelekinesisTargetAdapter target)
        {
            target = null;
            if (!config.Enabled.Value) return AbilityResult.Failed(AbilityFailure.Rejected);
            if (!TelekinesisNetworkManager.Current || !TelekinesisNetworkManager.Current.Ready)
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (!Input.SorceryInput.AllowsGameplayInput)
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var level = AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis);
            var cost = AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis).Drain * UnityEngine.Time.fixedDeltaTime;
            if (Concentration.ConcentrationService.Current?.CanSpend(player, cost) != true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            return TelekinesisTargeting.Resolve(player, config.Range(level), out target);
        }

        public AbilityResult Validate(AbilityContext context)
        {
            if (context.StartSession == null) return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var result = PreviewTarget(context.Player, out var target);
            if (!result.Success) return result;
            var existingLease = TelekinesisNetworkManager.Locked(target.View.GetZDO().m_uid);
            context.PreparedExecution = () =>
            {
                if (!target.CanRequest(context.Player))
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (existingLease != null && (!SuspensionService.Current || !SuspensionService.Current.CanReclaim(context.Player, existingLease.Id)))
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                context.StartSession(new TelekinesisSession(context, config, target, existingLease?.Id));
                return AbilityResult.Succeeded();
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
