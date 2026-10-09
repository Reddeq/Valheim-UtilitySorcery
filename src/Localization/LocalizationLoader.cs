using System.Collections.Generic;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Localization
{
    internal static class LocalizationLoader
    {
        public static void Register()
        {
            ProgressionLocalization.Register();
            var localization = LocalizationManager.Instance.GetLocalization();
            localization.AddTranslation("English", new Dictionary<string, string>
            {
                [ModConstants.MarkNameToken] = "Sorcerer's Mark",
                [ModConstants.MarkDescriptionToken] = "It burns a little.",
                [ModConstants.FocusNameToken] = "Sorcerer's Mark",
                [ModConstants.FocusRequiredToken] = "It won't work.",
                [ModConstants.FocusEitrToken] = "Maximum Eitr: +$1",
                [ModConstants.SkillNameToken] = "Utility Sorcery",
                [ModConstants.SkillDescriptionToken] = "Sorcery for solving practical problems.",
                [ModConstants.BlinkNameToken] = "Shift",
                [ModConstants.BlinkDescriptionToken] = "Teleportation in the direction you are looking.",
                [ModConstants.AirBlinkNameToken] = "Air Shift",
                [ModConstants.AirBlinkDescriptionToken] = "Allows teleportation into the air."
            });
            localization.AddTranslation("Russian", new Dictionary<string, string>
            {
                [ModConstants.MarkNameToken] = "Метка колдуна",
                [ModConstants.MarkDescriptionToken] = "Немного жжется.",
                [ModConstants.FocusNameToken] = "Метка колдуна",
                [ModConstants.FocusRequiredToken] = "Не выходит.",
                [ModConstants.FocusEitrToken] = "Максимум Эйтра: +$1",
                [ModConstants.SkillNameToken] = "Прикладное колдовство",
                [ModConstants.SkillDescriptionToken] = "Колдовство для решения практических задач.",
                [ModConstants.BlinkNameToken] = "Сдвиг",
                [ModConstants.BlinkDescriptionToken] = "Телепортация в направлении взгляда.",
                [ModConstants.AirBlinkNameToken] = "Воздушный сдвиг",
                [ModConstants.AirBlinkDescriptionToken] = "Позволяет переместиться в воздух."
            });
        }
    }
}
