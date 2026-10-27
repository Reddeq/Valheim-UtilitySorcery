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
