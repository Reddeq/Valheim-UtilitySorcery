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
        internal SorceryDust(ManualLogSource logger)
        {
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
                    Enabled = false,
                    Requirements = Array.Empty<RequirementConfig>()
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
                logger.LogInfo("Registered legacy Sorcery Dust without a crafting recipe.");
            }
            catch (Exception exception) { logger.LogError("Sorcery Dust registration failed: " + exception); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose()
        {
            icons.Dispose();
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
        }
        // Retain the old consumable prefab safely, without item loss or awakening.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumeHook
        {
            private static bool Prefix(Player __instance, Inventory inventory, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab == null || item.m_dropPrefab.name != SorceryPrefabIds.Items.SorceryDust) return true;
                __result = false; // Legacy item remains loadable, but cannot awaken magic.
                return false;
            }
        }
    }
}
