using System;
using BepInEx.Logging;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class EarlyProgressionItems : IDisposable
    {
        private readonly EarlyProgressionConfig config;
        private readonly ManualLogSource log;
        private CustomItem food;
        private readonly MarkRuneManager runes;
        private Sprite telekinesisIcon;
        internal EarlyProgressionItems(EarlyProgressionConfig config, ManualLogSource log, MarkRuneManager runes)
        { this.config = config; this.log = log; this.runes = runes; PrefabManager.OnVanillaPrefabsAvailable += Register; }
        private void Register()
        {
            try
            {
                Add(EarlyProgressionIds.Antler, "HardAntler", EarlyProgressionIds.AntlerName, EarlyProgressionIds.AntlerDescription, null);
                Add(EarlyProgressionIds.Claw, "WolfFang", EarlyProgressionIds.ClawName, EarlyProgressionIds.ClawDescription, null);
                var hide = Add(EarlyProgressionIds.TelekinesisHide, "BjornHide", EarlyProgressionIds.TelekinesisHideName, EarlyProgressionIds.TelekinesisHideDescription,
                    new ItemConfig { Enabled = true, CraftingStation = config.RuneHideStation.Value, MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("BjornHide", 1), new RequirementConfig(EarlyProgressionIds.Claw, 1) } });
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    var texture = runes.Resolve(TelekinesisIds.Ability);
                    if (texture)
                    {
                        telekinesisIcon = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f);
                        hide.ItemDrop.m_itemData.m_shared.m_icons = new[] { telekinesisIcon };
                    }
                }
                Add(EarlyProgressionIds.RuneHide, "DeerHide", EarlyProgressionIds.HideName, EarlyProgressionIds.HideDescription,
                    new ItemConfig { Enabled = true, CraftingStation = config.RuneHideStation.Value, MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("DeerHide", 1), new RequirementConfig(EarlyProgressionIds.Antler, 1) } });
                food = Add(EarlyProgressionIds.Food, "CookedDeerMeat", EarlyProgressionIds.FoodName, EarlyProgressionIds.FoodDescription,
                    new ItemConfig { Enabled = true, CraftingStation = "piece_cauldron", MinStationLevel = 1, Amount = 1,
                        Requirements = new[] { new RequirementConfig("CookedDeerMeat", 1), new RequirementConfig(EarlyProgressionIds.Antler, 1) } });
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
            if (id != EarlyProgressionIds.Food)
            {
                item.ItemDrop.m_itemData.m_shared.m_maxStackSize = 50;
                item.ItemDrop.m_itemData.m_shared.m_questItem = false;
            }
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
        { PrefabManager.OnVanillaPrefabsAvailable -= Register; if (telekinesisIcon) UnityEngine.Object.Destroy(telekinesisIcon); }
    }
}
