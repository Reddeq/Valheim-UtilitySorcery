using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisPermissions
    {
        private static readonly List<PrivateArea> Areas = (List<PrivateArea>)AccessTools.Field(typeof(PrivateArea), "m_allAreas").GetValue(null);
        private static readonly Func<PrivateArea, bool> Enabled = (Func<PrivateArea, bool>)Delegate.CreateDelegate(typeof(Func<PrivateArea, bool>), AccessTools.Method(typeof(PrivateArea), "IsEnabled"));
        private static readonly Func<PrivateArea, Vector3, float, bool> Inside = (Func<PrivateArea, Vector3, float, bool>)Delegate.CreateDelegate(typeof(Func<PrivateArea, Vector3, float, bool>), AccessTools.Method(typeof(PrivateArea), "IsInside"));
        private static readonly Func<PrivateArea, long, bool> Permitted = (Func<PrivateArea, long, bool>)Delegate.CreateDelegate(typeof(Func<PrivateArea, long, bool>), AccessTools.Method(typeof(PrivateArea), "IsPermitted"));
        private static readonly Dictionary<ZDOID, ZDO> Wards = new Dictionary<ZDOID, ZDO>();
        private static readonly Dictionary<int, PrivateArea> Prefabs = new Dictionary<int, PrivateArea>();

        internal static void Initialize()
        {
            Wards.Clear(); Prefabs.Clear();
            foreach (var prefab in ZNetScene.instance.m_prefabs)
                if (prefab && prefab.GetComponent<PrivateArea>()) Prefabs[ZNetScene.instance.GetPrefabHash(prefab)] = prefab.GetComponent<PrivateArea>();
            if (!ZNet.instance.IsServer()) return;
            // One world-load index, not a scene search in a frame loop. Future wards are indexed
            // at SetPrefab/Deserialize: dedicated servers need their ZDOs even outside simulated sectors.
            var all = (Dictionary<ZDOID, ZDO>)AccessTools.Field(typeof(ZDOMan), "m_objectsByID").GetValue(ZDOMan.instance);
            foreach (var zdo in all.Values) Track(zdo);
        }
        internal static void Clear() { Wards.Clear(); Prefabs.Clear(); }
        internal static void Track(ZDO zdo)
        {
            if (zdo != null && Prefabs.ContainsKey(zdo.GetPrefab())) Wards[zdo.m_uid] = zdo;
        }
        internal static bool Allowed(long player, Vector3 from, Vector3 to, float radius, bool damage = false)
        {
            if (!Dreams.DreamRunManager.AllowsInteraction(player, from, to)) return false;
            foreach (var area in Areas)
            {
                if (!area || !Enabled(area)) continue;
                var nearest = TelekinesisPhysicsMath.ClosestXZ(from, to, area.transform.position);
                if (!Inside(area, nearest, radius)) continue;
                var piece = area.GetComponent<Piece>();
                if (damage || !(piece && piece.GetCreator() == player) && !Permitted(area, player)) return false;
            }
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            foreach (var entry in Wards)
            {
                var zdo = entry.Value;
                if (!zdo.IsValid() || zdo.m_uid != entry.Key || !Prefabs.TryGetValue(zdo.GetPrefab(), out var prefab)
                    || !zdo.GetBool(ZDOVars.s_enabled, false)) continue;
                var point = TelekinesisPhysicsMath.ClosestXZ(from, to, zdo.GetPosition());
                if (Utils.DistanceXZ(point, zdo.GetPosition()) >= prefab.m_radius + radius) continue;
                if (damage) return false;
                if (zdo.GetLong(ZDOVars.s_creator, 0) == player) continue;
                var permitted = false;
                var count = zdo.GetInt(ZDOVars.s_permitted, 0);
                for (var i = 0; i < count; i++)
                    if (zdo.GetLong(TelekinesisNetworkIds.WardPlayerPrefix + i, 0) == player) { permitted = true; break; }
                if (!permitted) return false;
            }
            return true;
        }
        // There is no public notification for newly created, unsimulated ward ZDOs.
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetPrefab))]
        private static class WardCreated
        {
            private static void Postfix(ZDO __instance) => Track(__instance);
        }
        // RPC_ZDOData deserializes m_prefab directly, bypassing SetPrefab. A newly built
        // remote ward must also protect sectors without a server-side PrivateArea component.
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.Deserialize))]
        private static class WardReceived
        {
            private static void Postfix(ZDO __instance) => Track(__instance);
        }
    }
}
