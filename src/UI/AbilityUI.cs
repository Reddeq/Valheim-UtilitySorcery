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
                var text=SorceryLocalization.Format(parameter.DescriptionToken,quick.HoldThreshold.Value,quick.SearchRadius.Value,quick.Cost(0),quick.Cost(100),quick.Power(0),quick.Power(100),quick.SkillGain.Value);
                if(quick.PreLaunchLiftEnabled.Value)text+=" "+SorceryLocalization.Translate(SorceryLocalizationKeys.Modifiers.QuickThrowLiftDescription);
                if(quick.TargetAssistEnabled.Value)text+=" "+SorceryLocalization.Translate(quick.PredictionEnabled.Value
                    ?SorceryLocalizationKeys.Modifiers.QuickThrowPredictionDescription:SorceryLocalizationKeys.Modifiers.QuickThrowAssistDescription);
                if(quick.TargetAssistEnabled.Value&&quick.SteeringEnabled.Value)text+=" "+SorceryLocalization.Translate(SorceryLocalizationKeys.Modifiers.QuickThrowSteeringDescription);
                if(quick.TargetAssistEnabled.Value&&quick.NearMissAssistEnabled.Value)text+=" "+SorceryLocalization.Format(SorceryLocalizationKeys.Modifiers.QuickThrowNearMissDescription,
                    System.Math.Min(quick.NearMissTolerance.Value,quick.NearMissMaxTolerance.Value));
                return text;
            }
            if (parameter.Id == ModifierIds.Recall && Abilities.Telekinesis.RecallService.Current != null)
                return SorceryLocalization.Format(parameter.DescriptionToken, Abilities.Telekinesis.RecallService.Current.Config.EitrReserve.Value,
                    Abilities.Telekinesis.RecallService.Current.Config.Speed(0), Abilities.Telekinesis.RecallService.Current.Config.Speed(100),
                    Abilities.Telekinesis.RecallService.Current.Config.SkillGain.Value);
            var impulse = Abilities.Telekinesis.ImpulseService.Current?.Config;
            if (impulse != null && parameter.Id == ModifierIds.Impulse)
                return SorceryLocalization.Format(parameter.DescriptionToken, impulse.Velocity(0), impulse.Velocity(100), impulse.DamageMultiplier(0), impulse.DamageMultiplier(100),
                    impulse.Cost(0), impulse.Cost(100), impulse.SkillGain.Value);
            var offensive = OffensiveShiftBuffService.Current?.Config;
            if (offensive != null && parameter.Id == ModifierIds.OffensiveShift)
                return SorceryLocalization.Format(parameter.DescriptionToken, offensive.BuffDuration.Value,
                    offensive.DamageBonusAtSkill0.Value, offensive.DamageBonusAtSkill100.Value);
            var config = DefensiveShiftService.Current?.Config;
            if (config != null && parameter.Id == ModifierIds.ActiveDefensiveShift)
                return SorceryLocalization.Format(parameter.DescriptionToken, config.ActiveDefensiveShiftDistance.Value,
                    config.ActiveDefensiveShiftEitrCostMinSkill.Value, config.ActiveDefensiveShiftEitrCostMaxSkill.Value);
            if (config != null && parameter.Id == ModifierIds.PassiveDefensiveShift)
                return SorceryLocalization.Format(parameter.DescriptionToken, config.PassiveDefensiveShiftEitrReserve.Value,
                    config.PassiveDefensiveShiftMinDistance.Value,
                    System.Math.Max(config.PassiveDefensiveShiftMinDistance.Value, config.PassiveDefensiveShiftMaxDistance.Value),
                    config.PassiveDefensiveShiftCooldownMinSkill.Value, config.PassiveDefensiveShiftCooldownMaxSkill.Value);
            return parameter.DescriptionToken;
        }
    }
}
