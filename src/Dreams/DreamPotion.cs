using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamPotion : IDisposable
    {
        private readonly DreamConfig config;
        private readonly ManualLogSource log;
        internal DreamPotion(DreamConfig config, ManualLogSource log)
        {
            this.config = config; this.log = log;
            var l = LocalizationManager.Instance.GetLocalization();
            l.AddTranslation("English", new Dictionary<string, string>
            {
                [DreamIds.PotionName] = "Dream potion", [DreamIds.PotionDescription] = "Drink, then use your bed to enter a magical dream.",
                [DreamIds.EffectName] = "Drowsiness", [DreamIds.Exit] = "Wake up", [DreamIds.Busy] = "The dream is busy. Try again later.",
                [DreamIds.Failed] = "The dream could not be reached. Recovering to a safe place.", [DreamIds.Invalid] = "You cannot enter a dream here.",
                [DreamIds.Active] = "You have entered a dream.", [DreamIds.Returned] = "You have awakened.", [DreamIds.Denied] = "Dream development commands are disabled on this server."
            });
            l.AddTranslation("Russian", new Dictionary<string, string>
            {
                [DreamIds.PotionName] = "Сонное зелье", [DreamIds.PotionDescription] = "Выпейте и используйте свою кровать, чтобы попасть в магическое сновидение.",
                [DreamIds.EffectName] = "Сонливость", [DreamIds.Exit] = "Пробудиться", [DreamIds.Busy] = "Сновидение занято. Попробуйте позже.",
                [DreamIds.Failed] = "Не удалось попасть в сновидение. Выполняется безопасное возвращение.", [DreamIds.Invalid] = "Здесь нельзя войти в сновидение.",
                [DreamIds.Active] = "Вы вошли в сновидение.", [DreamIds.Returned] = "Вы пробудились.", [DreamIds.Denied] = "Отладочные команды сновидений отключены на сервере."
            });
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            try
            {
                var item = new CustomItem(DreamIds.Potion, "MeadHealthMinor", new ItemConfig
                {
                    Name = DreamIds.PotionName, Description = DreamIds.PotionDescription, Amount = 1, Enabled = true,
                    CraftingStation = "", MinStationLevel = 1, Requirements = new[] { new RequirementConfig("Resin", 1, 0, false) }
                });
                var shared = item.ItemDrop.m_itemData.m_shared;
                var effect = ScriptableObject.CreateInstance<StatusEffect>();
                effect.name = DreamIds.Effect; effect.m_name = DreamIds.EffectName;
                effect.m_tooltip = DreamIds.PotionDescription;
                effect.m_icon = shared.m_icons[0]; effect.m_ttl = config.Duration.Value;
                if (!ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(effect, false))) throw new InvalidOperationException("Dream effect registration rejected.");
                shared.m_consumeStatusEffect = effect;
                shared.m_food = 0; shared.m_foodStamina = 0; shared.m_foodEitr = 0;
                shared.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
                shared.m_maxStackSize = 10; shared.m_weight = 0.2f; shared.m_value = 0;
                shared.m_questItem = false; shared.m_useDurability = false;
                if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Dream potion registration rejected.");
                log.LogInfo("[Dream] Registered potion and Drowsiness; inventory recipe: 1 Resin.");
            }
            catch (Exception error) { log.LogError("[Dream] Potion registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose() => PrefabManager.OnVanillaPrefabsAvailable -= Register;
        // Native inventory/SE ownership is client-side in Valheim. Observe successful
        // native consumption, rather than duplicating its animation/removal pipeline.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class Consumption
        {
            private static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
            {
                if (__result && item?.m_dropPrefab && item.m_dropPrefab.name == DreamIds.Potion)
                    DreamManager.Current?.PotionConsumed(__instance);
            }
        }
    }
    internal static class DreamBedPatch
    {
        // Bed.Interact changes spawn ownership/point before sleeping. There is no
        // public event before those mutations, so intercept only our status effect.
        [HarmonyPatch(typeof(Bed), nameof(Bed.Interact))]
        private static class Interaction
        {
            private static bool Prefix(Bed __instance, Humanoid human, bool repeat, ref bool __result)
            {
                if (repeat || !(human is Player player) || !PlayerAuthority.IsLocalOwner(player)
                    || !player.GetSEMan().HaveStatusEffect(DreamIds.Effect.GetStableHashCode())) return true;
                if (DreamManager.Current == null || !DreamManager.Current.RequestBed(__instance, player)) return true;
                __result = false;
                return false;
            }
        }
    }
}
