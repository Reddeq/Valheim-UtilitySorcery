using ReddeqsUtilitySorcery.Localization;
using System;
using BepInEx.Logging;
using UnityEngine;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal static class SorceryEquipmentHooks
    {
        internal static SorceryEquipmentService Service { get; private set; }
        private static Harmony harmony;
        private static SorceryFocusRegistry definitions;
        private static SorceryFocusVisualAssets visualAssets;
        private static ManualLogSource logger;
        internal static ManualLogSource Logger => logger;

        internal static void Install(SorceryEquipmentService service, SorceryFocusRegistry registry,
            SorceryFocusVisualAssets assets, ManualLogSource log)
        {
            Service = service;
            definitions = registry;
            visualAssets = assets;
            logger = log;
            harmony = new Harmony(ModConstants.PluginGuid);
            harmony.PatchAll(typeof(SorceryEquipmentHooks).Assembly);
        }

        internal static void Uninstall()
        {
            harmony?.UnpatchSelf();
            harmony = null;
            // Teardown only, never a frame-loop search. Detach callbacks before deferred
            // Unity destruction so surviving Players cannot keep an obsolete service alive.
            foreach (var slot in UnityEngine.Object.FindObjectsByType<SorceryFocusSlot>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                slot.Detach();
                UnityEngine.Object.Destroy(slot);
            }
            foreach (var visual in UnityEngine.Object.FindObjectsByType<SorceryFocusVisualController>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                visual.enabled = false;
                UnityEngine.Object.Destroy(visual);
            }
            foreach (var controller in UnityEngine.Object.FindObjectsByType<AbilityController>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                controller.enabled = false;
                UnityEngine.Object.Destroy(controller);
            }
            Service = null;
            definitions = null;
            visualAssets = null;
            logger = null;
        }

        // Humanoid.Start has no public creation event. This narrow lifecycle hook runs
        // for local and remote Players after Awake, without patching any Update method.
        private static void AttachVisualController(Player player)
        {
            if (!player || Service == null || player.GetComponent<SorceryFocusVisualController>()) return;
            SorceryFocusVisualController controller = null;
            try
            {
                controller = player.gameObject.AddComponent<SorceryFocusVisualController>();
                controller.Initialize(player, Service, definitions, visualAssets, logger);
            }
            catch (Exception exception)
            {
                if (controller)
                {
                    controller.enabled = false;
                    UnityEngine.Object.Destroy(controller);
                }
                logger?.LogWarning("Focus visual initialization failed; gameplay is unaffected: " + exception);
            }
        }

        // Fejd explicitly disables ZNetView initialization. Its Load still calls
        // EquipInventoryItems, which clears flags on failure; retain existing Focus
        // flags only within this synchronous preview load, without granting authority.
        private static int previewSetupDepth;
        [HarmonyPatch(typeof(FejdStartup), "SetupCharacterPreview")]
        private static class CharacterPreview
        {
            private static void Prefix() => ++previewSetupDepth;
            private static void Postfix(FejdStartup __instance) => AttachVisualController(__instance.GetPreviewPlayer());
            private static Exception Finalizer(Exception __exception)
            {
                --previewSetupDepth;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(Humanoid), "Start")]
        private static class PlayerVisualLifecycle
        {
            private static void Postfix(Humanoid __instance)
            {
                if (__instance is Player player) AttachVisualController(player);
            }
        }

        // Vanilla ItemType/slot switches have no public extension hooks. Only registered
        // Focus items are intercepted; ordinary equipment retains its complete native flow.
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.IsEquipable))]
        private static class Equipable
        {
            private static void Postfix(ItemDrop.ItemData __instance, ref bool __result)
            {
                if (Service != null && Service.TryGetStats(__instance, out _)) __result = true;
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.EquipItem))]
        private static class Equip
        {
            private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item, ref bool __result)
            {
                if (Service == null || !Service.TryGetStats(item, out _)) return true;
                if (previewSetupDepth > 0 && __instance is Player preview
                    && (!preview.GetComponent<ZNetView>() || !preview.GetComponent<ZNetView>().IsValid())
                    && item.m_equipped && preview.GetInventory().ContainsItem(item))
                    __result = true;
                else __result = __instance is Player player && Service.EquipFocus(player, item);
                return false;
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UnequipItem))]
        private static class Unequip
        {
            private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item)
            {
                if (Service == null || !Service.TryGetStats(item, out _)) return true;
                if (__instance is Player player) Service.UnequipFocus(player, item);
                return false;
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.IsItemEquiped))]
        private static class Equipped
        {
            private static void Postfix(Humanoid __instance, ItemDrop.ItemData item, ref bool __result)
            {
                if (Service != null && Service.TryGetStats(item, out _))
                    __result = __instance is Player player && Service.GetSorceryFocus(player) == item;
            }
        }

        // Native food calculation overwrites maximum Eitr periodically. Add the current
        // definition's bonus here, once per fresh calculation, rather than accumulating it.
        [HarmonyPatch(typeof(Player), "GetTotalFoodValue")]
        private static class FoodEitr
        {
            // Reserve from the completed food/equipment sum after ordinary bonus
            // postfixes; repeated native calculations always start with fresh totals.
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance, ref float eitr)
            {
                if (Service != null) eitr += Service.GetMaxEitrBonus(__instance);
                Abilities.Blink.DefensiveShiftService.Current?.ApplyReserve(__instance, ref eitr);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class Load
        {
            private static void Prefix(Player __instance, out SorceryFocusSlot __state)
            {
                __state = Service?.Slot(__instance);
                __state?.BeginLoad();
            }
            private static Exception Finalizer(SorceryFocusSlot __state, Exception __exception)
            {
                // Pair with the exact slot whose load began, even if ownership changed.
                if (__state) __state.EndLoad();
                return __exception;
            }
        }

        // OnSpawned also covers loads before the character becomes the local owner.
        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static class SpawnRecovery
        {
            private static void Postfix(Player __instance) => Service?.RecoverInventory(__instance);
        }

        // Death/drop routines enumerate only vanilla slots. Follow their own decision
        // to unequip equipment so retained-equipment world modifiers remain effective.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UnequipAllItems))]
        private static class UnequipAll
        {
            private static void Postfix(Humanoid __instance)
            {
                if (__instance is Player player) Service?.UnequipFocus(player);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.UnequipDeathDropItems))]
        private static class DeathDrop
        {
            private static void Postfix(Player __instance) => Service?.UnequipFocus(__instance);
        }

        // A Focus uses a neutral Misc item type. Label its purpose and live configured stat
        // in the native tooltip rather than introducing a new inventory UI.
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
            new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
        private static class Tooltip
        {
            private static void Postfix(ItemDrop.ItemData item, ref string __result)
            {
                if (Service == null || !Service.TryGetStats(item, out var stats)) return;
                __result += "\n\n" + global::Localization.instance.Localize(SorceryLocalizationKeys.Equipment.SorceryFocusName)
                    + "\n" + ReddeqsUtilitySorcery.Localization.SorceryLocalization.Format(SorceryLocalizationKeys.Equipment.FocusEitrBonus, stats.MaxEitrBonus);
            }
        }
    }
}
