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
    internal sealed class SorceryDust : IDisposable
    {
        private readonly ManualLogSource logger;
        private bool registered;
        private readonly EarlyProgressionItemIcons icons;
        private static ResourceProgressionService progression;
        internal SorceryDust(ManualLogSource logger, ResourceProgressionService resources)
        {
            progression = resources;
            this.logger = logger;
            icons = new EarlyProgressionItemIcons(logger);
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            if (registered) return;
            try
            {
                var item = new CustomItem(SorceryPrefabIds.Items.SorceryDust, "BarleyFlour", new ItemConfig
                {
                    Name = SorceryLocalizationKeys.Items.SorceryDustName,
                    Description = SorceryLocalizationKeys.Items.SorceryDustDescription,
                    Amount = 1,
                    Enabled = true,
                    CraftingStation = "piece_workbench",
                    MinStationLevel = 1,
                    Requirements = new[] { new RequirementConfig("TrophyGreydwarfShaman", 1) }
                });
                var shared = item.ItemDrop.m_itemData.m_shared;
                var icon = icons.Resolve(SorceryPrefabIds.Items.SorceryDust);
                if (icon) shared.m_icons = new[] { icon };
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
                if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Jotunn rejected Sorcery Dust.");
                registered = true;
                logger.LogInfo("Registered Sorcery Dust: workbench recipe using one Greydwarf Shaman trophy.");
            }
            catch (Exception exception) { logger.LogError("Sorcery Dust registration failed: " + exception); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose()
        {
            progression = null;
            icons.Dispose();
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
        }
        // There is no public consumption veto. This existing narrow hook lets the
        // awakening transaction reject repeated use without native food effects or item loss.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumeHook
        {
            private static bool Prefix(Player __instance, Inventory inventory, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab == null || item.m_dropPrefab.name != SorceryPrefabIds.Items.SorceryDust) return true;
                __result = inventory == __instance.GetInventory() && progression != null && progression.Awaken(__instance, item);
                return false;
            }
        }
    }
}
