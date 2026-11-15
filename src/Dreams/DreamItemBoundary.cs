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
        private sealed class Scope { internal string Run; internal int LootRows, Floor, Revision; }
        private static readonly ConditionalWeakTable<Inventory, Scope> Containers = new ConditionalWeakTable<Inventory, Scope>();
        [ThreadStatic] private static Inventory admitting, reading;
        [ThreadStatic] private static bool specialAdmission;
        [ThreadStatic] private static ItemDrop.ItemData ingredient;
        [ThreadStatic] private static Inventory containerReading;
        [ThreadStatic] private static DreamSpawnScope.Stamp containerStamp;
        private static float nextDiagnostic;
        internal static string CreationRun => reading != null ? null : admitting != null ? Run(admitting)
            : DreamSpawnScope.Current.Valid ? DreamSpawnScope.Current.Id : null;
        private static bool TransitionProtected(Humanoid player)
        {
            if (!player) return false;
            var current = DreamRunManager.Current?.Teleport;
            return current != null && current.Protected && current.Player == player;
        }
        private static string Run(Inventory inventory)
        {
            if (inventory != null && Containers.TryGetValue(inventory, out var scope)) return scope.Run;
            var context = DreamCharacterContext.Current;
            // Enter tags the decoded items before the manager receives its context.
            // The installing context already owns the authoritative run identity.
            if (context?.DreamItemsInstalled == true && ReferenceEquals(inventory, context.Player.GetInventory())) return context.RunId;
            return null;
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
        internal static bool Accepts(string destination, string itemRun) => SameScope(destination, itemRun)
            && (string.IsNullOrEmpty(destination) || DreamItemProvenance.ValidRun(destination));
        internal static bool Admit(string run, ItemDrop.ItemData item, bool fragment = false, int floor = 0, int revision = 0)
        {
            if (DreamItemProvenance.AdmissionFailure(item, run, fragment, floor, revision) != null) return false;
            return string.IsNullOrEmpty(run) || DreamItemProvenance.Complete(item, run);
        }
        private static bool AdmitCurrent(string run, ItemDrop.ItemData item)
        {
            var manager = DreamRunManager.Current;
            return Admit(run, item, Fragment(item), manager ? manager.Floor : 0, manager ? manager.Revision : 0);
        }
        private static string AdmissionFailure(string run, ItemDrop.ItemData item)
        {
            var manager = DreamRunManager.Current;
            return DreamItemProvenance.AdmissionFailure(item, run, Fragment(item), manager ? manager.Floor : 0, manager ? manager.Revision : 0);
        }
        internal static bool Fragment(ItemDrop.ItemData item) => item?.m_dropPrefab && item.m_dropPrefab.name == DreamFragments.Prefab;
        internal static void Report(ItemDrop.ItemData item, string run, string operation, string reason,
            int floor = 0, string prefab = null, string source = null)
        {
            if (Time.realtimeSinceStartup < nextDiagnostic) return;
            nextDiagnostic = Time.realtimeSinceStartup + 2;
            Debug.LogWarning(DreamItemProvenance.Rejected(item, run, "boundary", reason, floor, prefab, source, operation).Message);
        }
        internal static void TagInventory(Inventory inventory)
        {
            var run = Run(inventory); if (string.IsNullOrEmpty(run)) return;
            if (Containers.TryGetValue(inventory, out var scope) && scope.Floor > 0)
                DreamItemProvenance.ValidateInventory(inventory, run, scope.Floor, scope.Revision, true);
            else DreamItemProvenance.ValidateInventory(inventory, run);
        }
        [HarmonyPatch(typeof(Inventory), "Changed")]
        private static class InventoryChanged
        {
            // Listeners can save synchronously. Validate/finish provenance before
            // invoking them, never after Container.Save or a character checkpoint.
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Inventory __instance)
            { if (!ReferenceEquals(reading, __instance) && DreamCharacterContext.Current?.Switching != true) TagInventory(__instance); }
        }
        [HarmonyPatch]
        private static class Add
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Inventory).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == "AddItem" && m.ReturnType == typeof(bool) && m.GetParameters().Any(p => p.ParameterType == typeof(ItemDrop.ItemData)));
            private static bool Prefix(Inventory __instance, object[] __args, out (Inventory inventory, bool special) __state)
            {
                __state = (admitting, specialAdmission);
                // Load fills a detached candidate before its checkpoint/source is
                // accepted. Serialized tags are data here, not transfer authority.
                if (ReferenceEquals(reading, __instance)) return true;
                var item = __args.OfType<ItemDrop.ItemData>().FirstOrDefault();
                var run = Run(__instance);
                if (!AdmitCurrent(run, item)) { Report(item, run, "add", AdmissionFailure(run, item)); return false; }
                admitting = __instance; specialAdmission = DreamItemProvenance.Special(item); return true;
            }
            private static Exception Finalizer((Inventory inventory, bool special) __state, Exception __exception)
            { admitting = __state.inventory; specialAdmission = __state.special; return __exception; }
        }
        private static bool CanCreate(Inventory target, object[] args)
        {
            if (ReferenceEquals(reading, target)) return true; // Quarantined native decoding; never acceptance.
            var run = Run(target);
            var tags = args.OfType<Dictionary<string, string>>().FirstOrDefault();
            if (tags != null && tags.TryGetValue(ItemTag, out var tag) && !Accepts(run, tag)) return false;
            if (string.IsNullOrEmpty(run)) return string.IsNullOrEmpty(CreationRun);
            if (run != CreationRun) return false;
            bool fragment = args[0] is string name && name == DreamFragments.Prefab
                || args[0] is int hash && hash == DreamFragments.Prefab.GetStableHashCode()
                || args[0] is GameObject prefab && prefab && prefab.name == DreamFragments.Prefab;
            return !fragment || specialAdmission;
        }
        [HarmonyPatch]
        private static class CreateItems
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Inventory).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == "AddItem" && m.ReturnType == typeof(bool) && !m.GetParameters().Any(p => p.ParameterType == typeof(ItemDrop.ItemData)));
            private static bool Prefix(Inventory __instance, object[] __args, out ItemDrop.ItemData __state)
            {
                __state = ingredient;
                if (CanCreate(__instance, __args))
                {
                    if (__args[0] is GameObject prefab && prefab && ObjectDB.instance && ObjectDB.instance.GetItemPrefab(prefab.name) == prefab)
                        ingredient = prefab.GetComponent<ItemDrop>()?.m_itemData;
                    return true;
                }
                Report(null, Run(__instance), "create", "no-confirmed-native-source", prefab: __args[0]?.ToString()); return false;
            }
            private static Exception Finalizer(ItemDrop.ItemData __state, Exception __exception) { ingredient = __state; return __exception; }
        }
        [HarmonyPatch]
        private static class CreatePrefabItems
        {
            private static IEnumerable<MethodBase> TargetMethods() => typeof(Inventory).GetMethods().Where(m => m.Name == "AddItem" && m.ReturnType == typeof(ItemDrop.ItemData));
            private static bool Prefix(Inventory __instance, object[] __args)
            {
                if (CanCreate(__instance, __args)) return true;
                Report(null, Run(__instance), "create-prefab", "no-confirmed-native-source", prefab: __args[0]?.ToString()); return false;
            }
        }
        [HarmonyPatch]
        private static class ReadInventory
        {
            // Both native overloads deserialize independently, so guard each one.
            private static IEnumerable<MethodBase> TargetMethods() => new[]
            {
                typeof(Inventory).GetMethod(nameof(Inventory.Load), new[] { typeof(ZPackage) }),
                typeof(Inventory).GetMethod(nameof(Inventory.Load), new[] { typeof(ZPackage), typeof(bool) })
            };
            private sealed class State
            {
                internal Inventory Previous;
                internal List<ItemDrop.ItemData> Items;
                internal DreamSpawnScope.Stamp Stamp;
                internal int Count;
            }
            private static bool Prefix(Inventory __instance, ZPackage __0, out State __state)
            {
                __state = new State { Previous = reading };
                var run = Run(__instance);
                bool network = ReferenceEquals(containerReading, __instance) && containerStamp.Valid && (string.IsNullOrEmpty(run) || run == containerStamp.Id);
                if (!string.IsNullOrEmpty(run) && !network)
                { Report(null, Run(__instance), "load", "cannot-replace-live-dream-inventory"); return false; }
                if (network)
                {
                    int position = __0.GetPos();
                    if (__0.Size() - position < 6) { Report(null, containerStamp.Id, "container-load", "truncated-header"); return false; }
                    int version = __0.ReadInt(), count = __0.ReadUShort(); __0.SetPos(position);
                    if (version != 110 || count > __instance.GetWidth() * __instance.GetHeight())
                    { Report(null, containerStamp.Id, "container-load", "unsupported-header-or-capacity"); return false; }
                    __state.Items = __instance.GetAllItems().ToList(); __state.Stamp = containerStamp; __state.Count = count;
                }
                reading = __instance; return true;
            }
            private static Exception Finalizer(Inventory __instance, State __state, Exception __exception)
            {
                if (__state == null) return __exception;
                try
                {
                    if (__state.Items == null) return __exception;
                    try
                    {
                        if (__exception != null) throw new System.IO.InvalidDataException("native-load-failed");
                        if (__instance.NrOfItems() != __state.Count) throw new System.IO.InvalidDataException("missing-prefab-or-incomplete-load");
                        BindContainer(__instance, __state.Stamp);
                    }
                    catch (System.IO.InvalidDataException error)
                    {
                        __instance.GetAllItems().Clear(); __instance.GetAllItems().AddRange(__state.Items);
                        Report(null, __state.Stamp.Id, "container-load", error.Message, __state.Stamp.Floor);
                    }
                    return __exception;
                }
                finally { reading = __state.Previous; }
            }
        }
        [HarmonyPatch(typeof(Container), "Load")]
        private static class ReadContainer
        {
            private static void Prefix(Container __instance, Inventory ___m_inventory, out (Inventory inventory, DreamSpawnScope.Stamp stamp) __state)
            { __state = (containerReading, containerStamp); containerReading = ___m_inventory; containerStamp = DreamSpawnScope.Source(__instance); }
            private static Exception Finalizer((Inventory inventory, DreamSpawnScope.Stamp stamp) __state, Exception __exception)
            { containerReading = __state.inventory; containerStamp = __state.stamp; return __exception; }
        }
        private static void BindContainer(Inventory inventory, DreamSpawnScope.Stamp stamp)
        {
            foreach (var item in inventory.GetAllItems())
                if (!DreamItemProvenance.CanEstablish(item, stamp.Id) || Fragment(item))
                    throw DreamItemProvenance.Rejected(item, stamp.Id, "container", "conflicting-tag-or-protected-fragment", stamp.Floor);
            foreach (var item in inventory.GetAllItems()) DreamItemProvenance.EstablishWorld(item, stamp);
            Bind(inventory, stamp.Id);
            var scope = Containers.GetValue(inventory, _ => new Scope()); scope.Floor = stamp.Floor; scope.Revision = stamp.Revision;
        }
        [HarmonyPatch]
        private static class NewData
        {
            private static MethodBase TargetMethod() => typeof(ItemDrop.ItemData).GetConstructor(Type.EmptyTypes);
            private static void Postfix(ItemDrop.ItemData __instance)
            {
                var run = CreationRun;
                if (DreamItemProvenance.ValidRun(run))
                {
                    DreamItemProvenance.Establish(__instance, run, "native-factory", specialAdmission);
                    DreamItemProvenance.RememberSource(__instance, DreamSpawnScope.Current);
                }
            }
        }
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.Clone))]
        private static class CloneData
        {
            private static void Postfix(ItemDrop.ItemData __instance, ItemDrop.ItemData __result)
            {
                // Only the actual ObjectDB prefab prototype is a new factory
                // ingredient; cloning an ordinary inventory item is not proof.
                var prefab = __instance.m_dropPrefab;
                if (ReferenceEquals(ingredient, __instance) || prefab && prefab.GetComponent<ItemDrop>()?.m_itemData == __instance)
                {
                    DreamItemProvenance.Forget(__instance); DreamItemProvenance.Forget(__result);
                    if (DreamItemProvenance.ValidRun(CreationRun) && !Fragment(__instance))
                    {
                        DreamItemProvenance.Establish(__result, CreationRun, "native-prefab");
                        DreamItemProvenance.RememberSource(__result, DreamSpawnScope.Current);
                    }
                    return;
                }
                DreamItemProvenance.Copy(__instance, __result);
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
                var run = Run(__0);
                if (!SameScope(Run(__instance), run)) return false;
                var items = selected != null ? new[] { selected } : __0?.GetAllItems().ToArray() ?? Array.Empty<ItemDrop.ItemData>();
                foreach (var item in items)
                    if (!AdmitCurrent(run, item)) { Report(item, run, "move", AdmissionFailure(run, item)); return false; }
                return true;
            }
        }
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.DropItem))]
        private static class Drop
        {
            private static bool Prefix(Humanoid __instance, Inventory __0, ItemDrop.ItemData __1, out DreamSpawnScope.Stamp? __state)
            {
                __state = DreamSpawnScope.Current;
                if (!SameScope(Run(__0), DreamCharacterContext.IsDreamInventory(__instance as Player) ? DreamCharacterContext.Current.RunId : null)
                    || !CanDrop(__instance,__1)) return false;
                DreamSpawnScope.Begin(DreamSpawnScope.Source(__instance)); return true;
            }
            private static Exception Finalizer(DreamSpawnScope.Stamp? __state, Exception __exception)
            { if (__state.HasValue) DreamSpawnScope.End(__state.Value); return __exception; }
        }
        internal static bool CanDrop(Humanoid player,ItemDrop.ItemData item) => item?.m_dropPrefab?.name != DreamFragments.Prefab && !TransitionProtected(player)
            && AdmitCurrent(DreamCharacterContext.IsDreamInventory(player as Player) ? DreamCharacterContext.Current.RunId : null, item)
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
                var stamp = DreamSpawnScope.Source(__instance);
                if (!stamp.Valid) return;
                // A confirmed network container is a source only on first load;
                // subsequent GetInventory calls cannot launder injected items.
                if (!Containers.TryGetValue(__result, out _))
                {
                    try
                    {
                        BindContainer(__result, stamp);
                    }
                    catch (System.IO.InvalidDataException error) { Report(null, stamp.Id, "container", error.Message); }
                }
            }
        }
        [HarmonyPatch(typeof(Container), nameof(Container.Interact))]
        private static class ContainerAccess
        {
            private static bool Prefix(Container __instance, Humanoid __0)
            {
                var stamp = DreamSpawnScope.Source(__instance);
                var playerRun = __0 == Player.m_localPlayer ? DreamRunManager.Current?.RunId : null;
                if (string.IsNullOrEmpty(playerRun)) return DreamItemProvenance.OrdinaryWorld(stamp.Id, stamp.Floor, stamp.Revision);
                var manager = DreamRunManager.Current;
                return DreamItemProvenance.SameWorld(playerRun, manager.Floor, manager.Revision, stamp.Id, stamp.Floor, stamp.Revision);
            }
        }
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Pickup))]
        private static class Pickup
        {
            private static bool Prefix(Humanoid __instance, GameObject __0)
            {
                if (TransitionProtected(__instance)) return false;
                if (!__0) return true;
                var manager = DreamRunManager.Current;
                var playerRun = __instance == Player.m_localPlayer ? manager?.RunId : null;
                var item = __0.GetComponent<ItemDrop>();
                var stamp = DreamSpawnScope.Source(__0.transform);
                if (string.IsNullOrEmpty(playerRun)) return DreamItemProvenance.OrdinaryWorld(stamp.Id, stamp.Floor, stamp.Revision) && (!item || Admit(null, item.m_itemData));
                string rejection = !item ? "not-item-drop" : Fragment(item.m_itemData) ? "protected-fragment"
                    : !stamp.Valid ? "invalid-world-stamp"
                    : !DreamItemProvenance.SameWorld(playerRun, manager.Floor, manager.Revision, stamp.Id, stamp.Floor, stamp.Revision) ? "foreign-or-stale-world-stamp"
                    : !manager.Inside(__0.transform.position, 2) ? "outside-dream-region" : null;
                if (rejection == null && (!DreamItemProvenance.EstablishWorld(item.m_itemData, stamp) || !AdmitCurrent(playerRun, item.m_itemData)))
                    rejection = "conflicting-item-tag";
                if (rejection != null)
                {
                    Report(item ? item.m_itemData : null, playerRun, "pickup", rejection); return false;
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
