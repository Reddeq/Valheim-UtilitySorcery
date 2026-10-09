using System.Collections.Generic;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Localization
{
    internal static class ProgressionLocalization
    {
        internal static void Register()
        {
            var localization = LocalizationManager.Instance.GetLocalization();
            localization.AddTranslation("English", new Dictionary<string, string>
            {
                [ModConstants.PotionNameToken] = "Sorcerer's Potion",
                [ModConstants.PotionDescriptionToken] = "Is it wise to overuse it?",
                [SorceryText.Title] = "SORCERY TRANCE",
                [SorceryText.Abilities] = "Abilities",
                [SorceryText.Slots] = "Ability slots — click to change assignment",
                [SorceryText.Slot] = "Slot",
                [SorceryText.Empty] = "Empty",
                [SorceryText.Learned] = "Learned",
                [SorceryText.Unlearned] = "Not learned",
                [SorceryText.LearnFree] = "Learn for free",
                [SorceryText.Settings] = "Ability settings",
                [SorceryText.Back] = "Back",
                [SorceryText.Close] = "Close (Esc)",
                [SorceryText.On] = "ON",
                [SorceryText.Off] = "OFF",
                [SorceryText.OpenTier] = "Unlocked Mark tier",
                [SorceryText.GetMark] = "Acquire Mark",
                [SorceryText.Free] = "First Mark: free",
                [SorceryText.Cost] = "Cost: −10% of total Utility Sorcery skill progress",
                [SorceryText.Confirm] = "Confirm acquisition and pay",
                [SorceryText.InventoryFull] = "Inventory full. No progress was spent.",
                [SorceryText.MarkReceived] = "Sorcerer's Mark added to your inventory.",
                [SorceryText.Unavailable] = "Action unavailable. Check character state and mod log.",
                [SorceryText.Active] = "active"
            });
            localization.AddTranslation("Russian", new Dictionary<string, string>
            {
                [ModConstants.PotionNameToken] = "Зелье колдуна",
                [ModConstants.PotionDescriptionToken] = "Стоит ли им злоупотреблять?",
                [SorceryText.Title] = "КОЛДОВСКОЙ ТРАНС",
                [SorceryText.Abilities] = "Способности",
                [SorceryText.Slots] = "Слоты способностей — нажмите для смены назначения",
                [SorceryText.Slot] = "Слот",
                [SorceryText.Empty] = "Пусто",
                [SorceryText.Learned] = "Изучен",
                [SorceryText.Unlearned] = "Не изучен",
                [SorceryText.LearnFree] = "Изучить бесплатно",
                [SorceryText.Settings] = "Настройки способности",
                [SorceryText.Back] = "Назад",
                [SorceryText.Close] = "Закрыть (Esc)",
                [SorceryText.On] = "ВКЛ",
                [SorceryText.Off] = "ВЫКЛ",
                [SorceryText.OpenTier] = "Открытый уровень Метки",
                [SorceryText.GetMark] = "Получить метку",
                [SorceryText.Free] = "Первая Метка: бесплатно",
                [SorceryText.Cost] = "Стоимость: −10% общего прогресса навыка Прикладного колдовства",
                [SorceryText.Confirm] = "Подтвердить получение и оплатить",
                [SorceryText.InventoryFull] = "Инвентарь заполнен. Прогресс не списан.",
                [SorceryText.MarkReceived] = "Метка колдуна добавлена в инвентарь.",
                [SorceryText.Unavailable] = "Действие недоступно. Проверьте состояние персонажа и журнал мода.",
                [SorceryText.Active] = "активен"
            });
        }
    }
}
