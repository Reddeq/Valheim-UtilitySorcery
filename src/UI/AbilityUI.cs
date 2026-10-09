using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class AbilityUI
    {
        // All ability settings come from its definition, never from a Blink-specific UI branch.
        internal static void Render(SorceryUI ui, AbilityDefinition definition, PlayerSorceryData data)
        {
            ui.Label(definition.NameToken, 260, 28);
            ui.Label(definition.DescriptionToken, 205, 18);
            var y = 130f;
            if (SorceryProgression.FindAbility(data, definition.Id) != null)
                foreach (var parameter in definition.Parameters)
                {
                    var enabled = SorceryProgression.Parameter(data, definition.Id, parameter.Id);
                    var label = SorceryUI.Localize(parameter.NameToken) + ": "
                        + SorceryUI.Localize(enabled ? SorceryText.On : SorceryText.Off);
                    ui.Button(label, y, () => ui.ChangeParameter(definition.Id, parameter.Id, !enabled));
                    y -= 50;
                }
            else ui.Button(SorceryText.LearnFree, y, () => ui.LearnAbility(definition.Id));
            ui.Button(SorceryText.Back, -180, ui.Back);
        }
    }
}
