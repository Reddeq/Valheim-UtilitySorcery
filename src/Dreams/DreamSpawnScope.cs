using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // User spec 5.4/14 requires ownership-scoped creation/cleanup. See the verified
    // factory call sites and source-only safety evidence in docs/DREAMS_V01.md.
    // No generic Update/SEMan/Setup hooks: ordinary worldgen never acquires a tag.
    internal static class DreamSpawnScope
    {
        internal struct Stamp
        {
            internal string Id;
            internal long Player;
            internal bool Arena;
            internal int Floor, Revision;
            internal Vector3 Origin;
            internal DreamVolume Bounds;
            internal bool Valid => Guid.TryParseExact(Id, "N", out _) && Floor > 0 && Revision > 0
                && DreamPoint.FiniteValue(Origin.x) && DreamPoint.FiniteValue(Origin.y) && DreamPoint.FiniteValue(Origin.z)
                && Bounds != null && Bounds.min.Finite && Bounds.max.Finite
                && Bounds.min.x < Bounds.max.x && Bounds.min.y < Bounds.max.y && Bounds.min.z < Bounds.max.z;
            internal static Stamp FromRun(DreamRun run) => new Stamp { Id = run.id, Player = run.player, Arena = run.layout?.kind == DreamFloorKind.Arena, Floor = run.floor, Revision = run.revision, Origin = run.region, Bounds = run.layout?.bounds };
        }
        [ThreadStatic] private static Stamp current;
        internal static Stamp Current => current;
        internal static Stamp Begin(Stamp source) { var previous = current; current = source.Valid ? source : default; return previous; }
        internal static void End(Stamp previous) => current = previous;
        internal static Stamp ItemSource(ItemDrop.ItemData item)
        {
            var id = DreamItemProvenance.KnownRun(item);
            if (id != null && DreamItemProvenance.CanEstablish(item, id))
            {
                if (current.Valid && current.Id == id && DreamItemProvenance.WorldMatches(item, current.Floor, current.Revision)) return current;
                var local = DreamRunManager.Current?.CharacterStamp(Player.m_localPlayer) ?? default;
                if (local.Valid && local.Id == id && DreamItemProvenance.WorldMatches(item, local.Floor, local.Revision)) return local;
                var stored = DreamItemProvenance.SourceStamp(item);
                if (stored.Valid && stored.Id == id) return stored;
            }
            // A canonical prefab is an ingredient of an already owned factory,
            // not an ordinary inventory item that can be relabelled on demand.
            var prefab = item?.m_dropPrefab;
            return current.Valid && prefab && prefab.GetComponent<ItemDrop>()?.m_itemData == item
                && DreamItemProvenance.CanEstablish(item, current.Id) ? current : default;
        }
        internal static Stamp Source(Component source)
        {
            if (!source) return default;
            if (source is Player player) return DreamRunManager.Current?.CharacterStamp(player) ?? default;
            var view = source.GetComponentInParent<ZNetView>();
            if (!view || !view.IsValid()) return default;
            return FromData(view.GetZDO());
        }
        internal static Stamp FromData(ZDO data)
        {
            if (data == null) return default;
            var id = data.GetString(DreamFloorManager.RunTag, "");
            int floor = data.GetInt(DreamFloorManager.FloorTag, 0), revision = data.GetInt(DreamFloorManager.RevisionTag, 0);
            if (DreamItemProvenance.OrdinaryWorld(id, floor, revision)) return default;
            return new Stamp { Id = id, Player = data.GetLong(SorceryZdoKeys.Dream.EnemyPlayer, 0), Arena = data.GetBool(SorceryZdoKeys.Dream.Arena, false), Floor = floor, Revision = revision,
                Origin = data.GetVec3(DreamFloorManager.OriginTag, data.GetPosition()), Bounds = new DreamVolume { min=data.GetVec3(SorceryZdoKeys.Dream.BoundsMin,Vector3.zero), max=data.GetVec3(SorceryZdoKeys.Dream.BoundsMax,Vector3.zero) } };
        }
        internal static void Tag(ZDO data, Stamp stamp)
        {
            if (data == null || !stamp.Valid || !ZNetScene.instance) return;
            var prefab = ZNetScene.instance.GetPrefab(data.GetPrefab());
            if (prefab && prefab.GetComponent<Player>()) return;
            if (!DreamItemProvenance.CanStamp(data.GetString(DreamFloorManager.RunTag, ""), data.GetInt(DreamFloorManager.FloorTag, 0),
                data.GetInt(DreamFloorManager.RevisionTag, 0), stamp.Id, stamp.Floor, stamp.Revision))
            { DreamItemBoundary.Report(null, stamp.Id, "create-zdo", "conflicting-world-stamp", stamp.Floor, prefab ? prefab.name : data.GetPrefab().ToString(), "verified-factory"); return; }
            if (string.IsNullOrEmpty(data.GetString(DreamFloorManager.RunTag, "")))
            {
                data.Set(DreamFloorManager.RunTag, stamp.Id); data.Set(DreamFloorManager.FloorTag, stamp.Floor);
                data.Set(DreamFloorManager.RevisionTag, stamp.Revision); data.Set(DreamFloorManager.OriginTag, stamp.Origin);
                data.Set(SorceryZdoKeys.Dream.BoundsMin,(Vector3)stamp.Bounds.min); data.Set(SorceryZdoKeys.Dream.BoundsMax,(Vector3)stamp.Bounds.max);
            }
            if (data.GetString(DreamFloorManager.RunTag, "") == stamp.Id)
            {
                data.Set(SorceryZdoKeys.Dream.EnemyPlayer, stamp.Player);
                data.Set(SorceryZdoKeys.Dream.Arena, stamp.Arena);
                if (prefab && prefab.GetComponent<Character>()) data.Set(SorceryZdoKeys.Dream.NoDrops, true);
            }
            DreamRunManager.Current?.Track(data);
        }
        internal static void TagRoot(Component source)
        {
            if (!source || !current.Valid) return;
            var view = source.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || source.GetComponent<Player>()) return;
            Tag(view.GetZDO(), current);
            if (!source.GetComponent<DreamObjectGuard>()) source.gameObject.AddComponent<DreamObjectGuard>();
        }
        // Only a new ZDO inside a verified owned factory is tagged. This hook has
        // no effect for unowned calls and never enumerates or deletes world objects.
        [HarmonyPatch(typeof(ZDOMan), nameof(ZDOMan.CreateNewZDO), new[] { typeof(ZDOID), typeof(Vector3), typeof(int) })]
        private static class Created
        { private static void Postfix(ZDO __result) { if (current.Valid) Tag(__result, current); } }
        [HarmonyPatch]
        private static class NativeFactories
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return typeof(Projectile).GetMethod("SpawnOnHit", BindingFlags.NonPublic | BindingFlags.Instance);
                yield return typeof(CharacterDrop).GetMethod("OnDeath", BindingFlags.NonPublic | BindingFlags.Instance);
                // Invoked later by the corpse's own lifetime, outside Character.OnDeath.
                yield return typeof(Ragdoll).GetMethod("DestroyNow", BindingFlags.NonPublic | BindingFlags.Instance);
                yield return typeof(Player).GetMethod("PlacePiece", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            }
            private static void Prefix(Component __instance, out Stamp __state) => __state = Begin(Source(__instance));
            private static Exception Finalizer(Stamp __state, Exception __exception) { End(__state); return __exception; }
        }
        [HarmonyPatch]
        private static class InventoryFactories
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.UseItem));
                yield return AccessTools.Method(typeof(Player), nameof(Player.ConsumeItem));
                yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.EquipItem));
                yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.UnequipItem));
            }
            private static void Prefix(Component __instance, object[] __args, out Stamp? __state)
            {
                var stamp = Source(__instance);
                var item = Array.Find(__args, value => value is ItemDrop.ItemData) as ItemDrop.ItemData;
                var inventory = Array.Find(__args, value => value is Inventory) as Inventory;
                if (inventory == null) inventory = (__instance as Humanoid)?.GetInventory();
                bool owned = stamp.Valid && item != null && inventory != null && inventory.ContainsItem(item)
                    && DreamItemProvenance.KnownRun(item) == stamp.Id && DreamItemProvenance.Complete(item, stamp.Id);
                __state = Begin(owned ? stamp : default);
            }
            private static Exception Finalizer(Stamp? __state, Exception __exception) { if (__state.HasValue) End(__state.Value); return __exception; }
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.DropItem))]
        private static class ItemDropFactory
        {
            private static bool Prefix(ItemDrop.ItemData __0, out Stamp? __state)
            {
                __state = current;
                var source = ItemSource(__0);
                if (DreamItemBoundary.Fragment(__0))
                { DreamItemBoundary.Report(__0, source.Id ?? current.Id, "drop-create", "protected-fragment"); return false; }
                if (!source.Valid && (current.Valid || DreamItemProvenance.Classify(__0, null) != DreamItemOrigin.Ordinary)
                    || source.Valid && current.Valid && !DreamItemProvenance.SameWorld(source.Id, source.Floor, source.Revision, current.Id, current.Floor, current.Revision))
                { DreamItemBoundary.Report(__0, source.Id ?? current.Id, "drop-create", "unverified-or-conflicting-item-source", source.Valid ? source.Floor : current.Floor); return false; }
                Begin(source); return true;
            }
            private static Exception Finalizer(Stamp? __state, Exception __exception) { if (__state.HasValue) End(__state.Value); return __exception; }
        }
        [HarmonyPatch]
        private static class AttackFactories
        {
            private static readonly AccessTools.FieldRef<Attack, Humanoid> Owner = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.DeclaredMethod(typeof(Attack), nameof(Attack.OnAttackTrigger));
                yield return AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst");
                yield return AccessTools.DeclaredMethod(typeof(Attack), "SpawnOnHit");
            }
            private static void Prefix(Attack __instance, out Stamp __state) => __state = Begin(Source(Owner(__instance)));
            private static Exception Finalizer(Stamp __state, Exception __exception) { End(__state); return __exception; }
        }
        [HarmonyPatch]
        private static class SummonFactory
        {
            private static readonly Type Iterator = Array.Find(typeof(SpawnAbility).GetNestedTypes(BindingFlags.NonPublic),
                t => t.Name.StartsWith("<Spawn>", StringComparison.Ordinal));
            private static readonly FieldInfo Ability = Iterator.GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public);
            private static readonly AccessTools.FieldRef<SpawnAbility, Character> Owner = AccessTools.FieldRefAccess<SpawnAbility, Character>("m_owner");
            private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Iterator, "MoveNext");
            // The spawn coroutine yields: scope each resume, never the whole lifetime.
            private static void Prefix(object __instance, out Stamp __state)
                => __state = Begin(Source(Owner((SpawnAbility)Ability.GetValue(__instance))));
            private static Exception Finalizer(Stamp __state, Exception __exception) { End(__state); return __exception; }
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.SaveToZDO))]
        private static class ItemSaved
        {
            private static void Postfix(ItemDrop.ItemData __0, ZDO __1)
            {
                var id = DreamItemProvenance.KnownRun(__0);
                if (id == null || !DreamItemProvenance.Complete(__0, id)) return;
                var source = ItemSource(__0);
                if (source.Id == id) Tag(__1, source);
            }
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.LoadFromZDO))]
        private static class ItemRead
        {
            private static void Postfix(ItemDrop.ItemData __0, ZDO __1)
            {
                var stamp = FromData(__1);
                // Network readers (including telekinesis/Recall) may decode data
                // without creating an ItemDrop component on this peer.
                if (!DreamItemProvenance.ObserveWorldRead(__0, stamp))
                    DreamItemBoundary.Report(__0, stamp.Id, "load-from-zdo", "conflicting-item-tag", stamp.Floor);
            }
        }
        [HarmonyPatch(typeof(ItemDrop), "Awake")]
        private static class ItemCreated
        {
            private static void Postfix(ItemDrop __instance)
            {
                var stamp = Source(__instance);
                var item = __instance.m_itemData;
                var view = __instance.GetComponent<ZNetView>();
                if (!stamp.Valid)
                {
                    // Inventory.AddItem(string) creates a temporary ItemDrop with
                    // network initialization disabled. A verified factory, not
                    // its position or a client tag, is the source in that case.
                    var run = DreamItemBoundary.CreationRun;
                    if ((!view || !view.IsValid()) && DreamItemProvenance.ValidRun(run))
                    {
                        DreamItemProvenance.Establish(item, run, "native-temporary-item");
                        DreamItemProvenance.RememberSource(item, current);
                    }
                    return;
                }
                if (!DreamItemProvenance.EstablishWorld(item, stamp)
                    || !DreamItemProvenance.Complete(item, stamp.Id))
                {
                    DreamItemBoundary.Report(item, stamp.Id, "world-created", "conflicting-item-tag", stamp.Floor); return;
                }
                if (view && view.IsValid() && view.IsOwner()) ItemDrop.SaveToZDO(item, view.GetZDO());
            }
        }
    }
}
