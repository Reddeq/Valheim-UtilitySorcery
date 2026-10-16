using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Abilities.Blink;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class AbilityUI
    {
        internal static void Render(SorceryUI ui, AbilityDefinition definition, PlayerSorceryData data)
        {
            ui.Label(definition.NameToken, 260, 28);
            ui.Label(definition.DescriptionToken, 205, 18);
            var expanded = definition.Parameters.Count > 3;
            var y = expanded ? 150f : 130f;
            var abilityLearned = SorceryProgression.FindAbility(data, definition.Id) != null;
            foreach (var parameter in definition.Parameters)
            {
                var learned = SorceryProgression.ModifierLearned(data, definition.Id, parameter.Id);
                var enabled = SorceryProgression.Parameter(data, definition.Id, parameter.Id);
                var label = SorceryLocalization.Format(SorceryText.ParameterState,
                    SorceryUI.Localize(parameter.NameToken), SorceryUI.Localize(learned ? (enabled ? SorceryText.On : SorceryText.Off) : SorceryText.Locked));
                if (learned && abilityLearned) ui.Button(label, y, () => ui.ChangeParameter(definition.Id, parameter.Id, !enabled), -100, 420);
                else ui.Label(label, y, 18, -100, 420);
                if (ui.CanManageProgression && (learned || abilityLearned))
                    ui.Button(learned ? SorceryText.RevokeModifier : SorceryText.GrantModifier, y,
                        () => ui.DebugOperation(learned ? DebugProgressionOperation.RevokeModifier : DebugProgressionOperation.UnlockModifier,
                            definition.Id, parameter.Id), 235, 210);
                else if (!learned && abilityLearned && ui.ResourceCost(definition.Id, parameter.Id) > 0)
                    ui.Button(ui.ResourceLabel(definition.Id, parameter.Id), y,
                        () => ui.Purchase(definition.Id, parameter.Id), 235, 210);
                if (parameter.DescriptionToken != null)
                {
                    var defense = DefensiveShiftService.Current?.Config;
                    var description = parameter.DescriptionToken;
                    if (defense != null && parameter.Id == DefensiveShiftIds.Active)
                        description = SorceryLocalization.Format(description, defense.ActiveDefensiveShiftDistance.Value,
                            defense.ActiveDefensiveShiftEitrCostMinSkill.Value, defense.ActiveDefensiveShiftEitrCostMaxSkill.Value);
                    else if (defense != null && parameter.Id == DefensiveShiftIds.Passive)
                        description = SorceryLocalization.Format(description, defense.PassiveDefensiveShiftEitrReserveMinSkill.Value,
                            defense.PassiveDefensiveShiftEitrReserveMaxSkill.Value, defense.PassiveDefensiveShiftMinDistance.Value,
                            System.Math.Max(defense.PassiveDefensiveShiftMinDistance.Value, defense.PassiveDefensiveShiftMaxDistance.Value),
                            defense.PassiveDefensiveShiftCooldown.Value);
                    ui.Label(description, y - (expanded ? 36 : 32), 14);
                    y -= expanded ? 86 : 82;
                }
                else y -= 50;
            }
            if (ui.CanManageProgression)
                ui.Button(abilityLearned ? SorceryText.RevokeAbility : SorceryText.GrantAbility, expanded ? -155 : -130,
                    () => ui.DebugOperation(abilityLearned ? DebugProgressionOperation.RevokeAbility : DebugProgressionOperation.UnlockAbility, definition.Id));
            else if (!abilityLearned && ui.ResourceCost(definition.Id) > 0)
                ui.Button(ui.ResourceLabel(definition.Id), expanded ? -155 : -130, () => ui.Purchase(definition.Id));
            else if (!abilityLearned) ui.Label(SorceryText.Locked, expanded ? -155 : -130);
            ui.Button(SorceryText.Back, expanded ? -205 : -180, ui.Back);
        }
    }
}
