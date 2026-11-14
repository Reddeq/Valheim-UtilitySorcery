using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamItemBoundary
    {
        internal const string ItemTag = "reddeq.utilitysorcery.item.dream_run";
        private sealed class Scope { internal string Run; internal int LootRows; }
        private static readonly ConditionalWeakTable<Inventory, Scope> Containers = new ConditionalWeakTable<Inventory, Scope>();
        private static bool TransitionProtected(Humanoid player)
        {
            if (!player) return false;
            var current = DreamRunManager.Current?.Teleport;
            return current != null && current.Protected && current.Player == player;
        }
        private static string Run(Inventory inventory)
        {
            var context = DreamCharacterContext.Current;
            // Enter tags the decoded items before the manager receives its context.
            // The installing context already owns the authoritative run identity.
            if (context?.DreamItemsInstalled == true && ReferenceEquals(inventory, context.Player.GetInventory())) return context.RunId;
            return inventory != null && Containers.TryGetValue(inventory, out var scope) ? scope.Run : null;
        }
        internal static bool SameScope(string source, string destination) => (source ?? "") == (destination ?? "");
        internal static void Bind(Inventory inventory, string run, int lootRows = 0)
        { var scope = Containers.GetValue(inventory, _ => new Scope()); scope.Run = run; scope.LootRows = lootRows; }
        [HarmonyPatch(typeof(Inventory), "FindEmptySlot")]
        private static class OrdinaryLootCells
        {
            private static bool Prefix(Inventory __instance, ref Vector2i __result, bool topFirst)
            {
                if (!Containers.TryGetValue(__instance, out var scope) || scope.LootRows == 0) return true;
                __result = DreamInventoryPlacement.FindFree(__instance, scope.LootRows, topFirst); return false;
            }
        }
        internal static bool Accepts(string destination, string itemRun) => string.IsNullOrEmpty(itemRun) || !string.IsNullOrEmpty(destination) && destination == itemRun;
        internal static void TagInventory(Inventory inventory)
        {
            var run = Run(inventory); if (string.IsNullOrEmpty(run)) return;
            foreach (var item in inventory.GetAllItems()) item.m_customData[ItemTag] = run;
        }
        [HarmonyPatch(typeof(Inventory), "Changed")]
        private static class InventoryChanged
        { private static void Postfix(Inventory __instance) { if (DreamCharacterContext.Current?.Switching != true) TagInventory(__instance); } }
        [HarmonyPatch]
        private static class Add
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Inventory).GetMethods().Where(m => m.Name == "AddItem"
                && m.ReturnType == typeof(bool) && m.GetParameters()[0].ParameterType == typeof(ItemDrop.ItemData));
            private static bool Prefix(Inventory __instance, ItemDrop.ItemData __0)
            {
                if (__0 == null) return true;
                __0.m_customData.TryGetValue(ItemTag, out var tag);
                return Accepts(Run(__instance), tag);
            }
        }
        [HarmonyPatch]
        private static class Move
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Inventory).GetMethods().Where(m => m.Name == "MoveItemToThis" || m.Name == "MoveAll" || m.Name == "StackAll");
            private static bool Prefix(Inventory __instance, Inventory __0, object[] __args)
            {
                var player = Player.m_localPlayer;
                if (TransitionProtected(player) && (ReferenceEquals(player.GetInventory(), __instance) || ReferenceEquals(player.GetInventory(), __0))) return false;
                var selected = __args.OfType<ItemDrop.ItemData>().FirstOrDefault();
                bool fragment = selected != null ? selected.m_dropPrefab && selected.m_dropPrefab.name == DreamFragments.Prefab
                    : __0 != null && __0.GetAllItems().Any(i => i.m_dropPrefab && i.m_dropPrefab.name == DreamFragments.Prefab);
                if (fragment && player && !ReferenceEquals(__instance, player.GetInventory())) return false;
                return SameScope(Run(__instance), Run(__0));
            }
        }
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.DropItem))]
        private static class Drop
        {
            private static bool Prefix(Humanoid __instance, ItemDrop.ItemData __1) => CanDrop(__instance,__1);
        }
        internal static bool CanDrop(Humanoid player,ItemDrop.ItemData item) => item?.m_dropPrefab?.name != DreamFragments.Prefab && !TransitionProtected(player)
            && (!DreamCharacterContext.IsDreamInventory(player as Player) || DreamRunManager.Current.Inside(player.transform.position, 1));
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class TransitionConsumption
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Player __instance) => !TransitionProtected(__instance);
        }
        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
        private static class TransitionInventory
        { private static bool Prefix() => !TransitionProtected(Player.m_localPlayer); }
        [HarmonyPatch(typeof(Container), nameof(Container.GetInventory))]
        private static class ContainerInventory
        {
            private static void Postfix(Container __instance, Inventory __result)
            {
                if (__result == null) return;
                var view = __instance.GetComponent<ZNetView>();
                var run = view && view.IsValid() ? view.GetZDO().GetString(DreamFloorManager.RunTag, "") : "";
                Containers.GetValue(__result, _ => new Scope()).Run = run;
            }
        }
        [HarmonyPatch(typeof(Container), nameof(Container.Interact))]
        private static class ContainerAccess
        {
            private static bool Prefix(Container __instance, Humanoid __0)
            {
                var view = __instance.GetComponent<ZNetView>();
                var containerRun = view && view.IsValid() ? view.GetZDO().GetString(DreamFloorManager.RunTag, "") : "";
                var playerRun = __0 == Player.m_localPlayer ? DreamRunManager.Current?.RunId : null;
                return SameScope(containerRun, playerRun);
            }
        }
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Pickup))]
        private static class Pickup
        {
            private static bool Prefix(Humanoid __instance, GameObject __0)
            {
                if (TransitionProtected(__instance)) return false;
                if (!__0) return true;
                var view = __0.GetComponent<ZNetView>();
                var itemRun = view && view.IsValid() ? view.GetZDO().GetString(DreamFloorManager.RunTag, "") : "";
                var manager = DreamRunManager.Current;
                var playerRun = __instance == Player.m_localPlayer ? manager?.RunId : null;
                if (!SameScope(playerRun, itemRun)) return false;
                if (!string.IsNullOrEmpty(itemRun))
                {
                    if (view.GetZDO().GetInt(DreamFloorManager.FloorTag, -1) != manager.Floor) return false;
                    var item = __0.GetComponent<ItemDrop>();
                    if (item) item.m_itemData.m_customData[ItemTag] = itemRun;
                }
                return true;
            }
        }
        [HarmonyPatch(typeof(Player), nameof(Player.TeleportTo))]
        private static class Portals
        {
            private static bool Prefix(Player __instance, Vector3 __0)
            {
                var manager = DreamRunManager.Current;
                return !manager || manager.RunId == null || __instance != Player.m_localPlayer || manager.Teleport.Protected || manager.Inside(__0, -0.4f);
            }
        }
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetPrefab))]
        private static class Created
        { private static void Postfix(ZDO __instance) { if (DreamSpawnScope.Current.Valid) DreamSpawnScope.Tag(__instance, DreamSpawnScope.Current); else DreamRunManager.Current?.Track(__instance); } }
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.Deserialize))]
        private static class Received
        { private static void Postfix(ZDO __instance) => DreamRunManager.Current?.Track(__instance); }
        [HarmonyPatch(typeof(ZNetView), "Awake")]
        private static class Instantiated
        {
            private static void Postfix(ZNetView __instance)
            {
                if (!__instance.IsValid() || __instance.GetComponent<Player>() || __instance.GetComponent<DreamRoom>()
                    || string.IsNullOrEmpty(__instance.GetZDO().GetString(DreamFloorManager.RunTag, ""))) return;
                if (!__instance.GetComponent<DreamObjectGuard>()) __instance.gameObject.AddComponent<DreamObjectGuard>();
            }
        }
    }
    internal sealed class DreamObjectGuard : MonoBehaviour
    {
        private float next;
        private void FixedUpdate()
        {
            if (Time.realtimeSinceStartup < next) return; next = Time.realtimeSinceStartup + 0.2f;
            var view = GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            var data = view.GetZDO();
            var origin = data.GetVec3(DreamFloorManager.OriginTag, transform.position);
            var bounds=new DreamVolume {min=data.GetVec3(Core.SorceryZdoKeys.Dream.BoundsMin,Vector3.zero),max=data.GetVec3(Core.SorceryZdoKeys.Dream.BoundsMax,Vector3.zero)};
            if (!bounds.Contains((Vector3)(transform.position-origin),3))
                ZNetScene.instance.Destroy(gameObject);
        }
    }
}
