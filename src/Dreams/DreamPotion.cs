using ReddeqsUtilitySorcery.Localization;
using System;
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
        private StatusEffect effect;
        internal DreamPotion(DreamConfig config, ManualLogSource log)
        {
            this.config = config; this.log = log;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            try
            {
                var item = new CustomItem(SorceryPrefabIds.Items.DreamPotion, "MeadHealthMinor", new ItemConfig
                {
                    Name = SorceryLocalizationKeys.Items.DreamPotionName, Description = SorceryLocalizationKeys.Items.DreamPotionDescription, Amount = 1, Enabled = false
                });
                var shared = item.ItemDrop.m_itemData.m_shared;
                effect = ScriptableObject.CreateInstance<StatusEffect>();
                effect.name = SorceryPrefabIds.Effects.Dreaming; effect.m_name = SorceryLocalizationKeys.Effects.DreamingName;
                effect.m_tooltip = SorceryLocalizationKeys.Items.DreamPotionDescription;
                effect.m_icon = shared.m_icons[0]; effect.m_ttl = config.Duration.Value;
                if (!ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(effect, false))) throw new InvalidOperationException("Dream effect registration rejected.");
                shared.m_consumeStatusEffect = effect;
                shared.m_food = 0; shared.m_foodStamina = 0; shared.m_foodEitr = 0;
                shared.m_itemType = ItemDrop.ItemData.ItemType.Consumable;
                shared.m_maxStackSize = 10; shared.m_weight = 0.2f; shared.m_value = 0;
                shared.m_questItem = false; shared.m_useDurability = false;
                if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Dream potion registration rejected.");
                log.LogInfo("[Dream] Registered potion and Drowsiness without a crafting recipe.");
            }
            catch (Exception error) { log.LogError("[Dream] Potion registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose() => PrefabManager.OnVanillaPrefabsAvailable -= Register;
        // Mutate the registered template only. Already consumed effects retain their timer.
        internal void ApplyConfiguration() { if (effect) effect.m_ttl = config.Duration.Value; }
        // Native inventory/SE ownership is client-side in Valheim. Observe successful
        // native consumption, rather than duplicating its animation/removal pipeline.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class Consumption
        {
            // No public consume veto: old potions must remain items without opening an unfinished dream.
            private static bool Prefix(Player __instance, ItemDrop.ItemData item, ref bool __result)
            {
                if (item?.m_dropPrefab?.name != SorceryPrefabIds.Items.DreamPotion) return true;
                var manager = DreamRunManager.Current;
                if (manager && manager.CanConsume(__instance)) return true;
                __result = false;
                return false;
            }
            private static void Postfix(Player __instance, ItemDrop.ItemData item, bool __result)
            {
                if (__result && item?.m_dropPrefab && item.m_dropPrefab.name == SorceryPrefabIds.Items.DreamPotion)
                    DreamRunManager.Current?.Consumed(__instance);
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
                    __result += "\n[<color=yellow><b>$KEY_Use</b></color>] " + SorceryLocalization.Translate(SorceryLocalizationKeys.Dreams.Resume);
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
