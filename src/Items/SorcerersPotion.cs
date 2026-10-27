using ReddeqsUtilitySorcery.Localization;
using System;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class SorcerersPotion : IDisposable
    {
        private readonly ManualLogSource logger;
        private bool registered;
        private static ResourceProgressionService progression;
        internal SorcerersPotion(ManualLogSource logger, ResourceProgressionService resources)
        {
            progression = resources;
            this.logger = logger;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            if (registered) return;
            try
            {
                var item = new CustomItem(SorceryPrefabIds.Items.SorcerersPotion, "MeadHealthMinor", new ItemConfig
                {
                    Name = SorceryLocalizationKeys.Items.SorcerersPotionName,
                    Description = SorceryLocalizationKeys.Items.SorcerersPotionDescription,
                    Amount = 1,
                    Enabled = true,
                    CraftingStation = "piece_cauldron",
                    MinStationLevel = 1,
                    Requirements = new[] { new RequirementConfig("HardAntler", 1), new RequirementConfig("TrophyDeer", 1),
                        new RequirementConfig("Dandelion", 1), new RequirementConfig("Thistle", 1) }
                });
                var shared = item.ItemDrop.m_itemData.m_shared;
                shared.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
                shared.m_consumeStatusEffect = null;
                shared.m_food = 0;
                shared.m_foodStamina = 0;
                shared.m_foodEitr = 0;
                shared.m_maxStackSize = 10;
                shared.m_weight = 0.2f;
                shared.m_value = 0;
                shared.m_questItem = false;
                shared.m_useDurability = false;
                if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Jotunn rejected Sorcerer's Potion.");
                registered = true;
                logger.LogInfo("Registered Sorcerer's Potion: cauldron awakening recipe.");
            }
            catch (Exception exception) { logger.LogError("Sorcerer's Potion registration failed: " + exception); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose()
        {
            progression = null;
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
        }
        // There is no public consumption veto. Retain the existing narrow hook rather
        // than change the saved item type: returning false also skips native eat effects.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumeHook
        {
            private static bool Prefix(Player __instance, Inventory inventory, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab == null || item.m_dropPrefab.name != SorceryPrefabIds.Items.SorcerersPotion) return true;
                __result = inventory == __instance.GetInventory() && progression != null && progression.Awaken(__instance, item);
                return false;
            }
        }
    }
}
