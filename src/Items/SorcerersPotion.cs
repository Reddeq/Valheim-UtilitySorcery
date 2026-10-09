using System;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class SorcerersPotion : IDisposable
    {
        private static SorcerersPotion active;
        private readonly ManualLogSource logger;
        private readonly SorceryUI ui;
        private bool registered;
        private bool consuming;
        private int lastConsumeFrame = -1;
        internal SorcerersPotion(ManualLogSource logger, SorceryUI ui)
        {
            this.logger = logger;
            this.ui = ui;
            active = this;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            if (registered) return;
            try
            {
                var item = new CustomItem(ModConstants.SorcerersPotionPrefab, "MeadHealthMinor", new ItemConfig
                {
                    Name = ModConstants.PotionNameToken,
                    Description = ModConstants.PotionDescriptionToken,
                    Amount = 1,
                    Enabled = true,
                    CraftingStation = string.Empty,
                    MinStationLevel = 1,
                    Requirements = new[] { new RequirementConfig("Resin", 1, 0, false), new RequirementConfig("Dandelion", 1, 0, false) }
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
                logger.LogInfo("Registered Sorcerer's Potion: inventory recipe 1 Resin + 1 Dandelion.");
            }
            catch (Exception exception) { logger.LogError("Sorcerer's Potion registration failed: " + exception); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        private bool Consume(Player player, Inventory inventory, ItemDrop.ItemData item)
        {
            if (consuming || lastConsumeFrame == Time.frameCount || !ui || !ui.CanOpen(player)
                || inventory != player.GetInventory() || !inventory.ContainsItem(item) || item.m_stack < 1) return false;
            consuming = true;
            lastConsumeFrame = Time.frameCount;
            try
            {
                // Open first: UI failure never consumes a potion. The synchronous native removal
                // follows only after owner/inventory validation; no RPC or deferred second event.
                if (!ui.Open(player)) return false;
                if (inventory.RemoveOneItem(item)) return true;
                ui.Close();
                logger.LogError("Sorcerer's Potion could not be removed from the validated inventory.");
                return false;
            }
            catch (Exception exception)
            {
                ui.Close();
                logger.LogError("Sorcerer's Potion use failed: " + exception);
                return false;
            }
            finally { consuming = false; }
        }
        public void Dispose()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            if (active == this) active = null;
        }
        // The native consumption callback has no public item-use event and requires food
        // or a vanilla status effect. Intercept only our potion, retaining UseItem animation
        // and effects, while preventing inherited healing/cooldown and duplicate removals.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumeHook
        {
            private static bool Prefix(Player __instance, Inventory inventory, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab == null || item.m_dropPrefab.name != ModConstants.SorcerersPotionPrefab) return true;
                __result = active != null && PlayerAuthority.IsLocalOwner(__instance) && active.Consume(__instance, inventory, item);
                return false;
            }
        }
    }
}
