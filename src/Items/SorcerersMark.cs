using ReddeqsUtilitySorcery.Localization;
using System;
using BepInEx.Logging;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class SorcerersMark : IDisposable
    {
        // Temporary appearance only; gameplay classification is the stable registered ID.
        private const string VisualPrefab = "Amber";
        private readonly ManualLogSource logger;
        private bool registered;
        private readonly SorcerersMarkIcon icon = new SorcerersMarkIcon();
        public SorcerersMark(ManualLogSource logger)
        {
            this.logger = logger;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }

        private void Register()
        {
            if (registered) return;
            try
            {
                var item = new CustomItem(SorceryPrefabIds.Items.SorcerersMark, VisualPrefab, new ItemConfig
                {
                    Name = SorceryLocalizationKeys.Items.SorcerersMarkName,
                    Description = SorceryLocalizationKeys.Items.SorcerersMarkDescription,
                    Amount = 1,
                    Enabled = true,
                    CraftingStation = string.Empty,
                    RepairStation = string.Empty,
                    MinStationLevel = 1,
                    Requirements = Array.Empty<RequirementConfig>()
                });
                var shared = item.ItemDrop.m_itemData.m_shared;
                var inventoryIcon = icon.Create(logger);
                if (inventoryIcon) shared.m_icons = new[] { inventoryIcon };
                shared.m_itemType = ItemDrop.ItemData.ItemType.Misc;
                shared.m_maxStackSize = 1;
                shared.m_maxQuality = 1;
                shared.m_weight = 0.1f;
                shared.m_value = 0; // Do not inherit Amber trading value from the visual placeholder.
                shared.m_questItem = false;
                shared.m_teleportable = true;
                shared.m_useDurability = false;
                shared.m_equipDuration = 0f;
                shared.m_equipStatusEffect = null;
                shared.m_setStatusEffect = null;
                if (!ItemManager.Instance.AddItem(item))
                    throw new InvalidOperationException("Jotunn rejected " + SorceryPrefabIds.Items.SorcerersMark);
                registered = true;
                PrefabManager.OnVanillaPrefabsAvailable -= Register;
                logger.LogInfo("Registered " + SorceryPrefabIds.Items.SorcerersMark + "; Tier 1 acquisition through Sorcery progression UI.");
            }
            catch (Exception exception)
            {
                PrefabManager.OnVanillaPrefabsAvailable -= Register;
                icon.Dispose();
                logger.LogError("Sorcerer's Mark registration failed: " + exception);
            }
        }

        public void Dispose()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            icon.Dispose();
        }
    }
}
