using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class AbilityUI
    {
        internal static string Description(AbilityParameterDefinition parameter)
        {
            var quick=Abilities.Telekinesis.QuickThrowService.Current?.Config;
            if(quick!=null&&parameter.Id==ModifierIds.QuickThrow)
            {
                var text=SorceryLocalization.Format(parameter.DescriptionToken,quick.HoldThreshold.Value,quick.SearchRadius.Value,quick.EitrCost.Value);
                if(quick.PreLaunchLiftEnabled.Value)text+=" "+SorceryLocalization.Translate(SorceryLocalizationKeys.Modifiers.QuickThrowLiftDescription);
                if(quick.TargetAssistEnabled.Value)text+=" "+SorceryLocalization.Translate(quick.PredictionEnabled.Value
                    ?SorceryLocalizationKeys.Modifiers.QuickThrowPredictionDescription:SorceryLocalizationKeys.Modifiers.QuickThrowAssistDescription);
                if(quick.TargetAssistEnabled.Value&&quick.SteeringEnabled.Value)text+=" "+SorceryLocalization.Translate(SorceryLocalizationKeys.Modifiers.QuickThrowSteeringDescription);
                if(quick.TargetAssistEnabled.Value&&quick.NearMissAssistEnabled.Value)text+=" "+SorceryLocalization.Format(SorceryLocalizationKeys.Modifiers.QuickThrowNearMissDescription,
                    System.Math.Min(quick.NearMissTolerance.Value,quick.NearMissMaxTolerance.Value));
                return text;
            }
            if (parameter.Id == ModifierIds.Recall && Abilities.Telekinesis.RecallService.Current != null)
                return SorceryLocalization.Format(parameter.DescriptionToken, Abilities.Telekinesis.RecallService.Current.Config.EitrReserve.Value);
            var impulse = Abilities.Telekinesis.ImpulseService.Current?.Config;
            if (impulse != null && parameter.Id == ModifierIds.Impulse)
                return SorceryLocalization.Format(parameter.DescriptionToken, (impulse.VelocityMultiplier.Value - 1) * 100,
                    (impulse.DirectDamageMultiplier.Value - 1) * 100, impulse.EitrCost.Value);
            var config = DefensiveShiftService.Current?.Config;
            if (config != null && parameter.Id == ModifierIds.ActiveDefensiveShift)
                return SorceryLocalization.Format(parameter.DescriptionToken, config.ActiveDefensiveShiftDistance.Value,
                    config.ActiveDefensiveShiftEitrCostMinSkill.Value, config.ActiveDefensiveShiftEitrCostMaxSkill.Value);
            if (config != null && parameter.Id == ModifierIds.PassiveDefensiveShift)
                return SorceryLocalization.Format(parameter.DescriptionToken, config.PassiveDefensiveShiftEitrReserveMinSkill.Value,
                    config.PassiveDefensiveShiftEitrReserveMaxSkill.Value, config.PassiveDefensiveShiftMinDistance.Value,
                    System.Math.Max(config.PassiveDefensiveShiftMinDistance.Value, config.PassiveDefensiveShiftMaxDistance.Value),
                    config.PassiveDefensiveShiftCooldown.Value);
            return parameter.DescriptionToken;
        }
    }
}
