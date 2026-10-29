using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Core;
using System;
using BepInEx.Logging;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class EarlyProgressionItems : IDisposable
    {
        private readonly EarlyProgressionConfig config;
        private readonly ManualLogSource log;
        private CustomItem food;
        private readonly EarlyProgressionItemIcons icons;
        private readonly EarlyProgressionItemVisuals visuals;
        internal EarlyProgressionItems(EarlyProgressionConfig config, ManualLogSource log, SorceryEffectRegistry effects)
        { this.config = config; this.log = log; icons = new EarlyProgressionItemIcons(log); visuals = new EarlyProgressionItemVisuals(log, effects); PrefabManager.OnVanillaPrefabsAvailable += Register; }
        private void Register()
        {
            try
            {
                Add(SorceryPrefabIds.Items.RunicAntler, "HardAntler", SorceryLocalizationKeys.Items.RunicAntlerName, SorceryLocalizationKeys.Items.RunicAntlerDescription, null);
                Add(SorceryPrefabIds.Items.RunicClaw, "WolfFang", SorceryLocalizationKeys.Items.RunicClawName, SorceryLocalizationKeys.Items.RunicClawDescription, null);
                Add(SorceryPrefabIds.Items.WeightlessDust, "BarleyFlour", SorceryLocalizationKeys.Items.WeightlessDustName, SorceryLocalizationKeys.Items.WeightlessDustDescription,
                    new ItemConfig { Enabled = true, CraftingStation = "piece_workbench", MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig(SorceryPrefabIds.Items.RunicClaw, 1), new RequirementConfig(SorceryPrefabIds.Items.SorceryDust, 1) } });
                Add(SorceryPrefabIds.Items.TremblingDust, "BarleyFlour", SorceryLocalizationKeys.Items.TremblingDustName, SorceryLocalizationKeys.Items.TremblingDustDescription,
                    new ItemConfig { Enabled = true, CraftingStation = "piece_workbench", MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig(SorceryPrefabIds.Items.RunicAntler, 1), new RequirementConfig(SorceryPrefabIds.Items.SorceryDust, 1) } });
                food = Add(SorceryPrefabIds.Items.TremblingNeckTail, "NeckTailGrilled", SorceryLocalizationKeys.Items.TremblingNeckTailName, SorceryLocalizationKeys.Items.TremblingNeckTailDescription,
                    new ItemConfig { Enabled = true, CraftingStation = "piece_cauldron", MinStationLevel = 1, Amount = 4,
                        Requirements = new[] { new RequirementConfig("NeckTailGrilled", 4), new RequirementConfig(SorceryPrefabIds.Items.TremblingDust, 1) } });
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
            if (id != SorceryPrefabIds.Items.TremblingNeckTail)
            {
                item.ItemDrop.m_itemData.m_shared.m_maxStackSize = 50;
                item.ItemDrop.m_itemData.m_shared.m_questItem = false;
            }
            // The new food model must not change the existing food's weight.
            if (id == SorceryPrefabIds.Items.TremblingNeckTail)
                item.ItemDrop.m_itemData.m_shared.m_weight = 1f;
            if (id == SorceryPrefabIds.Items.TremblingDust || id == SorceryPrefabIds.Items.WeightlessDust)
            {
                // The flour prefab supplies only the sack; preserve the learning material's stats.
                item.ItemDrop.m_itemData.m_shared.m_itemType = ItemDrop.ItemData.ItemType.Material;
                item.ItemDrop.m_itemData.m_shared.m_weight = 1f;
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
