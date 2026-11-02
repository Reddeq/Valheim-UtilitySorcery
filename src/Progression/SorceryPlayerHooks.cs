using System;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class SorceryPlayerHooks
    {
        private static Harmony harmony;
        private static SorceryAwakeningService awakening;
        private static SorcerersMarkVisualAssets assets;
        private static ManualLogSource logger;
        internal static void Install(SorceryAwakeningService service, SorcerersMarkVisualAssets visuals, ManualLogSource log)
        {
            awakening = service; assets = visuals; logger = log;
            harmony = new Harmony(ModConstants.PluginGuid);
            harmony.PatchAll(typeof(SorceryPlayerHooks).Assembly);
        }
        internal static void Uninstall()
        {
            harmony?.UnpatchSelf(); harmony = null;
            foreach (var visual in UnityEngine.Object.FindObjectsByType<SorcerersMarkVisualController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            { visual.enabled = false; UnityEngine.Object.Destroy(visual); }
            foreach (var controller in UnityEngine.Object.FindObjectsByType<AbilityController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            { controller.enabled = false; UnityEngine.Object.Destroy(controller); }
            awakening = null; assets = null; logger = null;
        }
        private static void Attach(Player player)
        {
            if (!player || awakening == null || player.GetComponent<SorcerersMarkVisualController>()
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || ZNet.instance && ZNet.instance.IsDedicated()) return;
            SorcerersMarkVisualController controller = null;
            try
            {
                controller = player.gameObject.AddComponent<SorcerersMarkVisualController>();
                controller.Initialize(player, awakening, assets, logger);
            }
            catch (Exception error)
            {
                if (controller) { controller.enabled = false; UnityEngine.Object.Destroy(controller); }
                logger?.LogWarning("Permanent Mark visual initialization failed; gameplay is unaffected: " + error);
            }
        }
        // Keep the existing character-selection preview without inventory flags.
        [HarmonyPatch(typeof(FejdStartup), "SetupCharacterPreview")]
        private static class Preview
        {
            private static void Postfix(FejdStartup __instance) => Attach(__instance.GetPreviewPlayer());
        }
        // No public character-created event exists. Reuse the narrow native lifecycle hook.
        [HarmonyPatch(typeof(Humanoid), "Start")]
        private static class PlayerStarted
        {
            private static void Postfix(Humanoid __instance)
            { if (__instance is Player player) { awakening?.Recalculate(player); Attach(player); } }
        }
        // Native food updates overwrite maximum Eitr. There is no public additive
        // max-Eitr hook: sum the permanent bonus once, then reserve from that sum.
        [HarmonyPatch(typeof(Player), "GetTotalFoodValue")]
        private static class FoodEitr
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance, ref float eitr)
            {
                if (awakening != null) eitr += awakening.GetMarkEitrBonus(__instance);
                Abilities.Shift.DefensiveShiftService.Current?.ApplyReserve(__instance, ref eitr);
                Abilities.Telekinesis.RecallService.Current?.ApplyReserve(__instance, ref eitr);
                Abilities.Telekinesis.SuspensionService.Current?.ApplyReserve(__instance, ref eitr);
            }
        }
        // Loading restores current Eitr later than custom data/food. Defer explicit
        // recalculation until it completes; a failed load must not change resources.
        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class Load
        {
            private static void Prefix(Player __instance) => awakening?.BeginLoad(__instance);
            private static Exception Finalizer(Player __instance, Exception __exception)
            { awakening?.EndLoad(__instance, __exception == null); return __exception; }
        }
        // Covers loads performed before Player becomes the local owner and respawn.
        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static class Spawn
        {
            private static void Postfix(Player __instance)
            { awakening?.Recalculate(__instance); Attach(__instance); }
        }
    }
}
