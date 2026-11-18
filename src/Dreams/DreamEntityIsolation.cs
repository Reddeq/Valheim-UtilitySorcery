using System;
using System.Collections.Generic;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Owner-authoritative boundary for networked Characters, independent of the
    // particular follower mod. Never remove, un-tame or take ownership of NPCs.
    internal static class DreamEntityIsolation
    {
        // Match DreamFloorManager.CheckVacant(assignment, margin: 40) exactly.
        private const float Margin = 40f, Below = 52f, Above = 60f;
        private const float NearbyRadius = 64f, ResampleSeconds = .75f, ResampleDistance = 3f;
        private static readonly Dictionary<ZDOID, float> lastSample = new Dictionary<ZDOID, float>();
        private static float nextWarning;
        private static readonly Dictionary<ZDOID, float> nextRemoteRequest = new Dictionary<ZDOID, float>();
        internal const string ReturnRpc = SorceryRpcIds.DreamRun.IsolationReturn;

        internal static bool InDreamSpace(Vector3 position)
        {
            if (!DreamPoint.FiniteValue(position.x) || !DreamPoint.FiniteValue(position.y)
                || !DreamPoint.FiniteValue(position.z)
                || position.y < DreamRegionAllocator.Height - Below
                || position.y > DreamRegionAllocator.Height + Above) return false;
            for (int slot = 0; slot < DreamRegionAllocator.Capacity; slot++)
            {
                var center = DreamRegionAllocator.Position(slot);
                if (Mathf.Abs(position.x - center.x) <= DreamFloorPlanner.RegionHalfSize + Margin
                    && Mathf.Abs(position.z - center.z) <= DreamFloorPlanner.RegionHalfSize + Margin) return true;
            }
            return false;
        }

        internal static bool Unauthorized(bool isPlayer, bool dreamStamped, Vector3 position)
            => !isPlayer && !dreamStamped && InDreamSpace(position);

        internal static bool ForeignCharacter(ZDO data, GameObject prefab)
            => data != null && prefab && prefab.GetComponent<Character>() && !prefab.GetComponent<Player>()
                && !DreamSpawnScope.FromData(data).Valid;

        // Only veto an existing NPC's movement when we already observed its
        // ordinary position. A newly created ZDO may temporarily have (0,0,0)
        // during prefab setup: blocking its first SetPosition would corrupt
        // the spawn. Direct spawns are handled by the server sweep instead.
        internal static bool RejectPosition(bool isPlayer, bool dreamStamped, bool hasAnchor, Vector3 target)
            => hasAnchor && Unauthorized(isPlayer, dreamStamped, target);

        internal static bool TryReturnPoint(Vector3 lastOrdinary, Vector3 ownerOrigin, out Vector3 result)
        {
            if (DreamTeleportService.Ordinary(lastOrdinary)) { result = lastOrdinary; return true; }
            if (DreamTeleportService.Ordinary(ownerOrigin)) { result = ownerOrigin; return true; }
            result = default; return false;
        }

        internal static void Clear()
        {
            lastSample.Clear();
            nextRemoteRequest.Clear();
            nextWarning = 0f;
        }

        internal static void CaptureNearby(Player owner)
        {
            if (!owner || !DreamTeleportService.Ordinary(owner.transform.position)) return;
            foreach (var candidate in UnityEngine.Object.FindObjectsByType<Character>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (candidate && !(candidate is Player)
                    && (candidate.transform.position - owner.transform.position).sqrMagnitude <= NearbyRadius * NearbyRadius)
                    Remember(candidate, true);
        }

        private static bool NearOrdinaryPlayer(Vector3 position)
        {
            foreach (var player in Player.GetAllPlayers())
                if (player && DreamTeleportService.Ordinary(player.transform.position)
                    && (player.transform.position - position).sqrMagnitude <= NearbyRadius * NearbyRadius) return true;
            return false;
        }

        private static void Remember(Character character, bool force)
        {
            var position = character.transform.position;
            if (!DreamTeleportService.Ordinary(position) || !NearOrdinaryPlayer(position)) return;
            var view = character.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            var data = view.GetZDO();
            var saved = data.GetVec3(SorceryZdoKeys.Dream.LastOrdinaryPosition, Vector3.positiveInfinity);
            float now = Time.realtimeSinceStartup;
            if (!force && lastSample.TryGetValue(data.m_uid, out var previous) && now - previous < ResampleSeconds) return;
            if (!force && DreamTeleportService.Ordinary(saved)
                && (position - saved).sqrMagnitude < ResampleDistance * ResampleDistance) return;
            data.Set(SorceryZdoKeys.Dream.LastOrdinaryPosition, position);
            lastSample[data.m_uid] = now;
        }

        private static void Enforce(Character character)
        {
            if (!character || character is Player) return;
            var position = character.transform.position;
            if (!InDreamSpace(position)) { Remember(character, false); return; }
            var view = character.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            var data = view.GetZDO();
            if (!Unauthorized(false, DreamSpawnScope.FromData(data).Valid, position)) return;

            var saved = data.GetVec3(SorceryZdoKeys.Dream.LastOrdinaryPosition, Vector3.positiveInfinity);
            // The network position can still be ordinary if a follower moved its
            // Unity Transform but our ZDO.SetPosition gate rejected that move.
            if (!DreamTeleportService.Ordinary(saved) && DreamTeleportService.Ordinary(data.GetPosition()))
                saved = data.GetPosition();
            var origin = Vector3.positiveInfinity;
            var manager = DreamRunManager.Current;
            if (manager) manager.TryOrdinaryOriginAt(position, out origin);
            if (!TryReturnPoint(saved, origin, out var safe))
            {
                // If no trustworthy anchor is available, do not delete a foreign NPC
                // or move it to an arbitrary fallback point.
                if (Time.realtimeSinceStartup >= nextWarning)
                {
                    nextWarning = Time.realtimeSinceStartup + 10f;
                    Debug.LogWarning("[DreamIsolation] Foreign creature has no safe ordinary-world return anchor: " + data.m_uid);
                }
                return;
            }
            MoveOwnedInstance(character.gameObject, safe);
            data.SetPosition(safe);
        }

        private static void MoveOwnedInstance(GameObject instance, Vector3 safe)
        {
            if (!instance) return;
            var body = instance.GetComponent<Rigidbody>();
            if (body)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.position = safe;
            }
            instance.transform.position = safe;
        }

        // First line of defence: block standard ZDO position writes by mods
        // attempting to move an ordinary NPC directly into the dream grid.
        // The original ZDO and its ownership remain unchanged.
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetPosition), new[] { typeof(Vector3) })]
        private static class NetworkPositionBoundary
        {
            private static bool Prefix(ZDO __instance, Vector3 pos)
            {
                if (!InDreamSpace(pos) || !ZNetScene.instance) return true;
                var prefab = ZNetScene.instance.GetPrefab(__instance.GetPrefab());
                if (!ForeignCharacter(__instance, prefab)) return true;
                var saved = __instance.GetVec3(SorceryZdoKeys.Dream.LastOrdinaryPosition, Vector3.positiveInfinity);
                if (!RejectPosition(false, false, DreamTeleportService.Ordinary(saved), pos)) return true;
                var ordinary = __instance.GetPosition();
                if (DreamTeleportService.Ordinary(ordinary))
                    __instance.Set(SorceryZdoKeys.Dream.LastOrdinaryPosition, ordinary);
                return false;
            }
        }

        // The authoritative server also repairs stray ZDOs which were created
        // directly inside a dream (bypassing SetPosition) or have no live instance.
        // Do not remove, reassign ownership or rewrite arbitrary non-Character ZDOs.
        internal static bool EvacuateZdo(ZDO data, GameObject prefab, Vector3 origin)
        {
            if (!ZNet.instance || !ZNet.instance.IsServer()
                || !InDreamSpace(data.GetPosition()) || !ForeignCharacter(data, prefab)) return false;
            var saved = data.GetVec3(SorceryZdoKeys.Dream.LastOrdinaryPosition, Vector3.positiveInfinity);
            if (!TryReturnPoint(saved, origin, out var safe))
            {
                if (Time.realtimeSinceStartup >= nextWarning)
                {
                    nextWarning = Time.realtimeSinceStartup + 10f;
                    Debug.LogWarning("[DreamIsolation] No safe return anchor for foreign network creature: " + data.m_uid);
                }
                return false;
            }
            // A remote owner may have a live Unity instance. Request the same
            // correction on that owner; do not steal ownership as a shortcut.
            var owner = data.GetOwner();
            if (owner != 0 && owner != ZNet.GetUID() && ZRoutedRpc.instance != null
                && (!nextRemoteRequest.TryGetValue(data.m_uid, out var next) || Time.realtimeSinceStartup >= next))
            {
                nextRemoteRequest[data.m_uid] = Time.realtimeSinceStartup + 2f;
                var packet = new ZPackage();
                packet.Write(data.m_uid); packet.Write(safe);
                ZRoutedRpc.instance.InvokeRoutedRPC(owner, ReturnRpc, packet);
            }
            else if (owner == ZNet.GetUID() && ZNetScene.instance)
                MoveOwnedInstance(ZNetScene.instance.FindInstance(data.m_uid), safe);

            // Correct the server-side network record before floor vacancy checks;
            // a client owner receives a matching RPC for its local instance.
            data.SetPosition(safe);
            if (InDreamSpace(data.GetPosition())) return false;
            Debug.Log("[DreamIsolation] Relocated foreign " + prefab.name + " ZDO " + data.m_uid + " to ordinary world; owner unchanged.");
            return true;
        }

        internal static void ReceiveReturn(long sender, ZPackage payload)
        {
            if (!ZNet.instance || ZDOMan.instance == null || !ZNetScene.instance || payload.Size() > 256) return;
            long server = ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
            if (sender != server || server == 0) return;
            var id = payload.ReadZDOID();
            var target = payload.ReadVector3();
            if (!DreamTeleportService.Ordinary(target)) return;
            var data = ZDOMan.instance.GetZDO(id);
            if (data == null || data.GetOwner() != ZNet.GetUID()) return;
            var prefab = ZNetScene.instance.GetPrefab(data.GetPrefab());
            if (!ForeignCharacter(data, prefab)) return;
            var instance = ZNetScene.instance.FindInstance(id);
            if (!InDreamSpace(data.GetPosition()) && (!instance || !InDreamSpace(instance.transform.position))) return;
            MoveOwnedInstance(instance, target);
            data.SetPosition(target);
        }

        // Postfix catches NPCs moved by native or third-party AI/teleport code,
        // including movement not routed through Player.TeleportTo.
        [HarmonyPatch(typeof(Character), nameof(Character.CustomFixedUpdate))]
        private static class ForeignCharacterBoundary
        {
            private static void Postfix(Character __instance) => Enforce(__instance);
        }
    }
}
