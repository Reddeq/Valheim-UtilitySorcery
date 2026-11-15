using ReddeqsUtilitySorcery.Localization;
using System;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Items;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine.Rendering;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamPotion : IDisposable
    {
        private readonly ManualLogSource log;
        private StatusEffect effect;
        private readonly EarlyProgressionItemVisuals visuals;
        private Sprite icon;
        internal static ItemConfig Recipe() => new ItemConfig
        {
            Name = SorceryLocalizationKeys.Items.DreamPotionName, Description = SorceryLocalizationKeys.Items.DreamPotionDescription,
            Amount = 1, Enabled = true, CraftingStation = null,
            Requirements = new[] { new RequirementConfig(SorceryPrefabIds.Items.TremblingDust, 1),
                new RequirementConfig("Mushroom", 1), new RequirementConfig("Honey", 1) }
        };
        internal DreamPotion(ManualLogSource log, SorceryEffectRegistry effects)
        {
            this.log = log;
            visuals = new EarlyProgressionItemVisuals(log, effects);
            DreamConfiguration.DirectoryPath = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "UtilitySorcery", "Dreams");
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            try
            {
                DreamFragments.Register();
                var item = new CustomItem(SorceryPrefabIds.Items.DreamPotion, "MeadHealthMinor", Recipe());
                var shared = item.ItemDrop.m_itemData.m_shared;
                effect = ScriptableObject.CreateInstance<StatusEffect>();
                effect.name = SorceryPrefabIds.Effects.Dreaming; effect.m_name = SorceryLocalizationKeys.Effects.DreamingName;
                effect.m_tooltip = SorceryLocalizationKeys.Effects.DreamingDescription;
                effect.m_icon = shared.m_icons[0]; effect.m_ttl = DreamSettings.PotionDuration;
                if (!ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(effect, false))) throw new InvalidOperationException("Dream effect registration rejected.");
                shared.m_consumeStatusEffect = effect;
                shared.m_food = 0; shared.m_foodStamina = 0; shared.m_foodEitr = 0;
                shared.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
                shared.m_maxStackSize = 10; shared.m_weight = 0.2f; shared.m_value = 0;
                shared.m_questItem = false; shared.m_useDurability = false;
                visuals.Apply(item.ItemPrefab, SorceryPrefabIds.Items.DreamPotion);
                if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Dream potion registration rejected.");
                RenderIcon(item);
                log.LogInfo("[Dream] Registered potion and Drowsiness with an inventory crafting recipe.");
            }
            catch (Exception error) { log.LogError("[Dream] Item registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        private void RenderIcon(CustomItem item)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || ZNet.instance && ZNet.instance.IsDedicated()) return;
            // Render the recoloured model, bypassing stale icons cached for this ID.
            var request = new RenderManager.RenderRequest(item.ItemPrefab) { UseCache = false };
            try
            {
                icon = RenderManager.Instance.Render(request);
                if (!icon) throw new InvalidOperationException("Potion model render returned no sprite.");
                item.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
                if (effect) effect.m_icon = icon;
            }
            catch (Exception error) { log.LogWarning("[Dream] Potion icon render failed; native icon retained: " + error); }
        }
        private static void DestroyIcon(Sprite sprite)
        {
            var texture = sprite.texture; UnityEngine.Object.Destroy(sprite);
            if (texture) UnityEngine.Object.Destroy(texture);
        }
        public void Dispose()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            visuals.Dispose(); if (icon) DestroyIcon(icon);
        }
        // Native inventory/SE ownership is client-side in Valheim. Guard admission
        // without duplicating the native animation/removal pipeline.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class Consumption
        {
            private static bool Prefix(Player __instance, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab?.name != SorceryPrefabIds.Items.DreamPotion) return true;
                var manager = DreamRunManager.Current;
                if (manager && manager.CanConsume(__instance)) return true;
                __result = false;
                return false;
            }
        }
    }
    internal static class DreamBedPatch
    {
        [HarmonyPatch(typeof(Bed), nameof(Bed.GetHoverText))]
        private static class ResumeHint
        {
            private static void Postfix(ref string __result)
            {
                if (DreamRunManager.Current?.CanResume == true)
                    __result = DreamInteractionPrompt.ResumeBed(__result, SorceryLocalization.Translate(SorceryLocalizationKeys.Dreams.Resume));
            }
        }
        // Bed.Interact changes spawn ownership/point before sleeping. There is no
        // public event before those mutations, so intercept only our status effect.
        [HarmonyPatch(typeof(Bed), nameof(Bed.Interact))]
        private static class Interaction
        {
            private static bool Prefix(Bed __instance, Humanoid human, bool repeat, ref bool __result)
            {
                if (repeat || !(human is Player player) || !PlayerAuthority.IsLocalOwner(player)) return true;
                var manager = DreamRunManager.Current;
                if (!manager || !manager.CanResume && !player.GetSEMan().HaveStatusEffect(SorceryPrefabIds.Effects.Dreaming.GetStableHashCode())) return true;
                if (!manager.RequestBed(__instance, player)) return true;
                __result = false;
                return false;
            }
        }
    }
}
