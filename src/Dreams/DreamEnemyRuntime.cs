using System;
using System.Collections.Generic;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEnemyRuntime
    {
        internal static bool IsEnemy(ZDO data) => data != null && data.GetBool(SorceryZdoKeys.Dream.NoDrops, false)
            && Guid.TryParseExact(data.GetString(DreamFloorManager.RunTag, ""), "N", out _)
            && data.GetInt(DreamFloorManager.FloorTag,0)>0 && data.GetInt(DreamFloorManager.RevisionTag,0)>0;
        private static ZDO Data(Component source)
        { var view = source ? source.GetComponent<ZNetView>() : null; return view && view.IsValid() ? view.GetZDO() : null; }
        internal static void DisableDrops(GameObject source)
        {
            foreach (var drop in source.GetComponentsInChildren<CharacterDrop>(true))
            {
                // Replace the instance list; never mutate the shared prefab's data.
                drop.m_drops = new List<CharacterDrop.Drop>(); drop.SetDropsEnabled(false);
            }
        }
        internal static bool SameInstance(string run, int floor, int revision, string other, int otherFloor, int otherRevision)
            => run == other && floor == otherFloor && revision == otherRevision;
        internal static bool Allows(Character a, Character b)
        {
            var left = Data(a); var right = Data(b);
            if (!IsEnemy(left) && !IsEnemy(right)) return true;
            if (!IsEnemy(left)) { var swap = left; left = right; right = swap; var character = a; a = b; b = character; }
            if (!b) return true;
            if (b is Player player)
            {
                if (player.GetPlayerID() != left.GetLong(SorceryZdoKeys.Dream.EnemyPlayer,0) || !DreamRoom.EnemyGeometryReady(left)) return false;
                var origin = left.GetVec3(DreamFloorManager.OriginTag,Vector3.zero);
                var bounds = new DreamVolume { min = left.GetVec3(SorceryZdoKeys.Dream.BoundsMin,Vector3.zero),
                    max = left.GetVec3(SorceryZdoKeys.Dream.BoundsMax,Vector3.zero) };
                return bounds.Contains((DreamPoint)(player.transform.position-origin),1);
            }
            return right != null && SameInstance(left.GetString(DreamFloorManager.RunTag,""),left.GetInt(DreamFloorManager.FloorTag,0),
                left.GetInt(DreamFloorManager.RevisionTag,0),right.GetString(DreamFloorManager.RunTag,""),
                right.GetInt(DreamFloorManager.FloorTag,0),right.GetInt(DreamFloorManager.RevisionTag,0));
        }
        [HarmonyPatch(typeof(Character), "Awake")]
        private static class Initialize
        {
            private static void Postfix(Character __instance)
            {
                if (!IsEnemy(Data(__instance))) return;
                DisableDrops(__instance.gameObject);
                if (!__instance.GetComponent<DreamEnemyGuard>()) __instance.gameObject.AddComponent<DreamEnemyGuard>();
            }
        }
        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        private static class Drops
        {
            private static bool Prefix(CharacterDrop __instance, ref List<KeyValuePair<GameObject,int>> __result)
            {
                if (!IsEnemy(Data(__instance))) return true;
                __result = new List<KeyValuePair<GameObject,int>>(); return false;
            }
        }
        [HarmonyPatch(typeof(Character), "OnDeath")]
        private static class Death
        {
            private static void Prefix(Character __instance, out DreamSpawnScope.Stamp __state)
            {
                __state = DreamSpawnScope.Current;
                if (!IsEnemy(Data(__instance))) return;
                DisableDrops(__instance.gameObject);
                DreamSpawnScope.Begin(DreamSpawnScope.Source(__instance));
            }
            private static Exception Finalizer(DreamSpawnScope.Stamp __state, Exception __exception)
            { DreamSpawnScope.End(__state); return __exception; }
        }
        // Native destruction is delivered to the server while the ZDO still exists.
        // Commit a tombstone before its removal, including deletions on an AI owner peer.
        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO")]
        private static class Removed
        {
            private static void Prefix(ZDOMan __instance, ZDOID __0)
            {
                if (ZNet.instance && ZNet.instance.IsServer()) DreamRunManager.Current?.EnemyRemoved(__instance.GetZDO(__0));
            }
        }
        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) })]
        private static class Targets
        {
            private static bool Prefix(Character __0, Character __1, ref bool __result)
            { if (Allows(__0,__1)) return true; __result = false; return false; }
        }
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class Damage
        {
            private static bool Prefix(Character __instance, HitData hit) => hit == null || Allows(__instance,hit.GetAttacker());
        }
        [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
        private static class WaitForGeometry
        {
            private static bool Prefix(Character __instance)
            { var guard = __instance.GetComponent<DreamEnemyGuard>(); return !guard || guard.Prepared; }
        }
        [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
        private static class WaitForAI
        {
            private static bool Prefix(MonsterAI __instance, ref bool __result)
            {
                var guard = __instance.GetComponent<DreamEnemyGuard>();
                if (!guard || guard.Prepared) return true;
                __result = false; return false;
            }
        }
    }
    internal sealed class DreamEnemyGuard : MonoBehaviour
    {
        private ZNetView view;
        private Rigidbody body;
        private bool held, originalKinematic;
        private void Awake()
        {
            view = GetComponent<ZNetView>(); body = GetComponent<Rigidbody>();
            DreamEnemyRuntime.DisableDrops(gameObject);
            Hold(!Prepared);
        }
        internal bool Prepared => view && view.IsValid() && DreamRoom.EnemyGeometryReady(view.GetZDO());
        private void FixedUpdate() => Hold(!Prepared);
        private void Hold(bool value)
        {
            if (!body || held == value) return;
            if (value) { originalKinematic = body.isKinematic; body.isKinematic = true; }
            else body.isKinematic = originalKinematic;
            held = value;
        }
    }
}
