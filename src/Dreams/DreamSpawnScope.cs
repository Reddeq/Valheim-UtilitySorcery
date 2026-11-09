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
            internal bool Valid => Guid.TryParseExact(Id, "N", out _) && Floor > 0 && Revision > 0 && Bounds != null && Bounds.min.Finite && Bounds.max.Finite;
            internal static Stamp FromRun(DreamRun run) => new Stamp { Id = run.id, Player = run.player, Arena = run.layout?.kind == DreamFloorKind.Arena, Floor = run.floor, Revision = run.revision, Origin = run.region, Bounds = run.layout?.bounds };
        }
        [ThreadStatic] private static Stamp current;
        internal static Stamp Current => current;
        internal static Stamp Begin(Stamp source) { var previous = current; current = source.Valid ? source : default; return previous; }
        internal static void End(Stamp previous) => current = previous;
        internal static Stamp Source(Component source)
        {
            if (!source) return default;
            if (source is Player player) return DreamCharacterContext.IsDreamInventory(player) ? DreamRunManager.Current.SpawnStamp : default;
            var view = source.GetComponentInParent<ZNetView>();
            if (!view || !view.IsValid()) return default;
            var data = view.GetZDO(); var id = data.GetString(DreamFloorManager.RunTag, "");
            if (string.IsNullOrEmpty(id)) return default;
            return new Stamp { Id = id, Player = data.GetLong(SorceryZdoKeys.Dream.EnemyPlayer, 0), Arena = data.GetBool(SorceryZdoKeys.Dream.Arena, false), Floor = data.GetInt(DreamFloorManager.FloorTag, 0), Revision = data.GetInt(DreamFloorManager.RevisionTag, 0),
                Origin = data.GetVec3(DreamFloorManager.OriginTag, data.GetPosition()), Bounds = new DreamVolume { min=data.GetVec3(SorceryZdoKeys.Dream.BoundsMin,Vector3.zero), max=data.GetVec3(SorceryZdoKeys.Dream.BoundsMax,Vector3.zero) } };
        }
        internal static void Tag(ZDO data, Stamp stamp)
        {
            if (data == null || !stamp.Valid || !ZNetScene.instance) return;
            var prefab = ZNetScene.instance.GetPrefab(data.GetPrefab());
            if (prefab && prefab.GetComponent<Player>()) return;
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
                if (__0 == null || !__0.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var id)) return;
                var source = current;
                if (source.Id != id) source = DreamRunManager.Current?.SpawnStamp ?? default;
                if (source.Id == id) Tag(__1, source);
            }
        }
    }
}
