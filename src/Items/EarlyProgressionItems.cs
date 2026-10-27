using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Core;
using System;
using BepInEx.Logging;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Equipment;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class EarlyProgressionItems : IDisposable
    {
        private readonly EarlyProgressionConfig config;
        private readonly ManualLogSource log;
        private CustomItem food;
        private readonly EarlyProgressionItemIcons icons;
        private readonly EarlyProgressionItemVisuals visuals;
        internal EarlyProgressionItems(EarlyProgressionConfig config, ManualLogSource log, SorceryEffectRegistry effects, MarkRuneManager runes)
        { this.config = config; this.log = log; icons = new EarlyProgressionItemIcons(log); visuals = new EarlyProgressionItemVisuals(log, effects, runes); PrefabManager.OnVanillaPrefabsAvailable += Register; }
        private void Register()
        {
            try
            {
                Add(SorceryPrefabIds.Items.RunicAntler, "HardAntler", SorceryLocalizationKeys.Items.RunicAntlerName, SorceryLocalizationKeys.Items.RunicAntlerDescription, null);
                Add(SorceryPrefabIds.Items.RunicClaw, "WolfFang", SorceryLocalizationKeys.Items.RunicClawName, SorceryLocalizationKeys.Items.RunicClawDescription, null);
                Add(SorceryPrefabIds.Items.TelekinesisRuneHide, "BjornHide", SorceryLocalizationKeys.Items.TelekinesisRuneHideName, SorceryLocalizationKeys.Items.TelekinesisRuneHideDescription,
                    new ItemConfig { Enabled = true, CraftingStation = config.RuneHideStation.Value, MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("BjornHide", 1), new RequirementConfig(SorceryPrefabIds.Items.RunicClaw, 1) } });
                Add(SorceryPrefabIds.Items.BlinkRuneHide, "DeerHide", SorceryLocalizationKeys.Items.BlinkRuneHideName, SorceryLocalizationKeys.Items.BlinkRuneHideDescription,
                    new ItemConfig { Enabled = true, CraftingStation = config.RuneHideStation.Value, MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("DeerHide", 1), new RequirementConfig(SorceryPrefabIds.Items.RunicAntler, 1) } });
                food = Add(SorceryPrefabIds.Items.RunicVenison, "CookedDeerMeat", SorceryLocalizationKeys.Items.RunicVenisonName, SorceryLocalizationKeys.Items.RunicVenisonDescription,
                    new ItemConfig { Enabled = true, CraftingStation = "piece_cauldron", MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("CookedDeerMeat", 1), new RequirementConfig(SorceryPrefabIds.Items.RunicAntler, 1) } });
                ApplyConfiguration();
            }
            catch (Exception error) { log.LogError("Early progression item registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        private CustomItem Add(string id, string source, string name, string description, ItemConfig recipe)
        {
            if (!PrefabManager.Instance.GetPrefab(source)) throw new InvalidOperationException("Vanilla ingredient/model prefab unavailable: " + source);
            recipe = recipe ?? new ItemConfig { Enabled = false, Requirements = Array.Empty<RequirementConfig>() };
            recipe.Name = name; recipe.Description = description;
            var item = new CustomItem(id, source, recipe);
            if (id != SorceryPrefabIds.Items.RunicVenison)
            {
                item.ItemDrop.m_itemData.m_shared.m_maxStackSize = 50;
                item.ItemDrop.m_itemData.m_shared.m_questItem = false;
            }
            var icon = icons.Resolve(id);
            if (icon) item.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
            visuals.Apply(item.ItemPrefab, id);
            if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Item registration rejected: " + id);
            return item;
        }
        internal void ApplyConfiguration()
        {
            if (food == null) return;
            var shared = food.ItemDrop.m_itemData.m_shared;
            shared.m_food = config.FoodHealth.Value; shared.m_foodStamina = config.FoodStamina.Value;
            shared.m_foodEitr = config.FoodEitr.Value; shared.m_foodBurnTime = config.FoodDuration.Value;
        }
        public void Dispose()
        { PrefabManager.OnVanillaPrefabsAvailable -= Register; icons.Dispose(); visuals.Dispose(); }
    }
}
