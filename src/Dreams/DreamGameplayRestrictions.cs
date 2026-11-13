using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamGameplayRestrictionRules
    {
        internal static bool Active(bool localPlayer, bool dreamInventory, bool switching, bool transition)
            => localPlayer && (dreamInventory || switching || transition);

        // A previously open full map stays closed on return; a hidden minimap stays hidden.
        internal static Minimap.MapMode ReturnMode(Minimap.MapMode previous)
            => previous == Minimap.MapMode.Large ? Minimap.MapMode.Small : previous;

        internal static bool MayUpdateMap(bool active, bool initialized) => !active || !initialized;

        internal static int InventoryGroup(int index, int count, bool cycling, bool containerOpen)
        {
            if (cycling)
            {
                if (index == 0 && !containerOpen) index = count - 1;
                index = (index + count) % count;
            }
            else index = System.Math.Max(0, System.Math.Min(index, count - 1));
            // Installed vanilla groups: container, player, character info, recipes.
            // Avoid returning zero on a wrap without a container: native code
            // normalizes the argument again and would send zero back to recipes.
            return index == 3 || cycling && !containerOpen && index == 0 ? 1 : index;
        }
    }

    internal static class DreamGameplayRestrictions
    {
        private static readonly AccessTools.FieldRef<InventoryGui, float> CraftTimer = AccessTools.FieldRefAccess<InventoryGui, float>("m_craftTimer");
        private static readonly AccessTools.FieldRef<InventoryGui, bool> MultiCrafting = AccessTools.FieldRefAccess<InventoryGui, bool>("m_multiCrafting");
        private static readonly AccessTools.FieldRef<InventoryGui, bool> TouchCrafting = AccessTools.FieldRefAccess<InventoryGui, bool>("m_touchMultiCrafting");
        private static readonly AccessTools.FieldRef<InventoryGui, bool> HoldingCraft = AccessTools.FieldRefAccess<InventoryGui, bool>("m_currentlyHoldingOnCraftButton");
        private static readonly AccessTools.FieldRef<InventoryGui, int> ActiveGroup = AccessTools.FieldRefAccess<InventoryGui, int>("m_activeGroup");
        private static readonly System.Action<InventoryGui, int, bool> SetGroup = AccessTools.MethodDelegate<System.Action<InventoryGui, int, bool>>(
            AccessTools.Method(typeof(InventoryGui), "SetActiveGroup", new[] { typeof(int), typeof(bool) }));
        private static readonly AccessTools.FieldRef<Minimap, int> HiddenMapFrames = AccessTools.FieldRefAccess<Minimap, int>("m_hiddenFrames");
        private static readonly AccessTools.FieldRef<Minimap, int> ShownMapFrames = AccessTools.FieldRefAccess<Minimap, int>("m_shownFrames");
        private static Minimap map;
        private static Minimap.MapMode previousMode;
        private static bool previousSmallVisible;
        private static InventoryGui inventory;
        private static readonly List<(GameObject target, bool visible)> hidden = new List<(GameObject, bool)>();
        private static readonly string[] CraftingPanels = { "TabsButtons", "RecipeList", "Decription", "topic", "TitlePanel", "station_icon", "Level" };

        internal static bool ActiveFor(Player player)
        {
            if (!player || player != Player.m_localPlayer) return false;
            var context = DreamCharacterContext.Current;
            var transition = DreamRunManager.Current?.Teleport;
            return DreamGameplayRestrictionRules.Active(true, DreamCharacterContext.IsDreamInventory(player),
                context != null && ReferenceEquals(context.Player, player) && context.Switching,
                transition != null && transition.Protected && transition.Player == player);
        }
        private static bool Active => ActiveFor(Player.m_localPlayer);

        // Called synchronously at context/transition boundaries. UI hooks also cover
        // HUD recreation, native UI refreshes and input-layout changes during a dream.
        internal static void Refresh()
        {
            bool active = Active;
            RefreshMap(Minimap.instance, active);
            RefreshInventory(InventoryGui.instance, active);
        }

        private static void RefreshMap(Minimap current, bool active)
        {
            if (map && (!active || map != current))
            {
                map.SetMapMode(DreamGameplayRestrictionRules.ReturnMode(previousMode));
                if (map.m_mode == Minimap.MapMode.Small && !previousSmallVisible && map.m_smallRoot)
                    map.m_smallRoot.SetActive(false);
            }
            if (!active || map != current) map = null;
            if (!active || !current) return;
            if (!map)
            {
                map = current;
                previousMode = current.m_mode;
                previousSmallVisible = current.m_mode == Minimap.MapMode.Large || current.m_smallRoot && current.m_smallRoot.activeSelf;
            }
            if (current.m_mode != Minimap.MapMode.None) current.SetMapMode(Minimap.MapMode.None);
            // SetMapMode returns early when the mode already matches. Explicitly
            // hide roots too, in case a HUD refresh has reactivated either one.
            if (current.m_smallRoot && current.m_smallRoot.activeSelf) current.m_smallRoot.SetActive(false);
            if (current.m_largeRoot && current.m_largeRoot.activeSelf) current.m_largeRoot.SetActive(false);
            // IsOpen also checks the native close debounce. Update is paused here,
            // so finish that debounce now or an entry with the map open locks input.
            HiddenMapFrames(current) = 3;
            ShownMapFrames(current) = 0;
        }

        private static void Hide(GameObject target)
        {
            if (!target) return;
            bool captured = false;
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i].target == target) { captured = true; break; }
            if (!captured) hidden.Add((target, target.activeSelf));
            if (target.activeSelf) target.SetActive(false);
        }
        private static void RefreshInventory(InventoryGui current, bool active)
        {
            if (!active || inventory != current)
            {
                foreach (var entry in hidden)
                    if (entry.target) entry.target.SetActive(entry.visible);
                hidden.Clear(); inventory = null;
            }
            if (!active || !current) return;
            if (!inventory)
            {
                inventory = current;
                // AzuEPI puts equipment slots under m_crafting. Keep that root and
                // hide only vanilla panels (names verified in the installed prefab).
                if (current.m_crafting)
                    foreach (var name in CraftingPanels)
                    {
                        var panel = current.m_crafting.Find(name);
                        if (panel) Hide(panel.gameObject);
                    }
                // Field references also follow vanilla controls reparented by mods.
                if (current.m_recipeListRoot) Hide(current.m_recipeListRoot.gameObject);
                if (current.m_qualityPanel && current.m_qualityPanel.parent
                    && current.m_qualityPanel.parent.name == "Decription") Hide(current.m_qualityPanel.parent.gameObject);
                if (current.m_tabCraft) Hide(current.m_tabCraft.gameObject);
                if (current.m_tabUpgrade) Hide(current.m_tabUpgrade.gameObject);
                if (current.m_craftButton) Hide(current.m_craftButton.gameObject);
                if (current.m_craftProgressPanel) Hide(current.m_craftProgressPanel.gameObject);
                if (current.m_repairPanel) Hide(current.m_repairPanel.gameObject);
                if (current.m_repairPanelSelection) Hide(current.m_repairPanelSelection.gameObject);
                if (current.m_repairButton) Hide(current.m_repairButton.gameObject);
            }
            // Cancel, rather than postpone, a craft started before entry. No Hide()
            // here: item drag, equipment, split dialog and consumption remain native.
            CraftTimer(current) = -1f;
            MultiCrafting(current) = TouchCrafting(current) = HoldingCraft(current) = false;
            if (ActiveGroup(current) == 3) SetGroup(current, 1, false);
            foreach (var entry in hidden)
                if (entry.target && entry.target.activeSelf) entry.target.SetActive(false);
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.SetMapMode))]
        private static class MapMode
        {
            private static void Prefix(ref Minimap.MapMode mode)
            { if (Active) mode = Minimap.MapMode.None; }
        }
        [HarmonyPatch(typeof(Minimap), "Update")]
        private static class MapUpdate
        {
            private static bool Prefix(Minimap __instance, bool ___m_hasGenerated)
            {
                bool active = Active;
                RefreshMap(__instance, active);
                // A recreated HUD must first load existing map data before it can
                // safely save it. Exploration is separately blocked on that tick.
                return DreamGameplayRestrictionRules.MayUpdateMap(active, ___m_hasGenerated);
            }
        }
        [HarmonyPatch(typeof(Minimap), "UpdateExplore")]
        private static class MapExploration
        {
            private static bool Prefix(Player player) => !ActiveFor(player);
        }
        [HarmonyPatch]
        private static class InventoryPresentation
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(InventoryGui), "Awake");
                yield return AccessTools.Method(typeof(InventoryGui), "Update");
                yield return AccessTools.Method(typeof(InventoryGui), nameof(InventoryGui.Show));
            }
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(InventoryGui __instance) => RefreshInventory(__instance, Active);
        }
        [HarmonyPatch(typeof(InventoryGui), "SetActiveGroup", typeof(int), typeof(bool))]
        private static class InventoryFocus
        {
            private static void Prefix(InventoryGui __instance, ref int index, bool ___m_inventoryGroupCycling)
            {
                if (Active) index = DreamGameplayRestrictionRules.InventoryGroup(index, __instance.m_uiGroups.Length,
                    ___m_inventoryGroupCycling, __instance.IsContainerOpen());
            }
        }
        [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        private static class CraftExecution
        {
            private static bool Prefix(Player player) => !ActiveFor(player);
        }
        [HarmonyPatch]
        private static class CraftAndRepairInput
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(InventoryGui), "OnCraftPressed");
                yield return AccessTools.Method(typeof(InventoryGui), "OnRepairPressed");
                yield return AccessTools.Method(typeof(InventoryGui), "RepairOneItem");
            }
            private static bool Prefix() => !Active;
        }
    }
}
