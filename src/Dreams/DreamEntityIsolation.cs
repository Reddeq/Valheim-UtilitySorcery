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
        private const float Margin = 32f, Below = 32f, Above = 52f;
        private const float NearbyRadius = 64f, ResampleSeconds = .75f, ResampleDistance = 3f;
        private static readonly Dictionary<ZDOID, float> lastSample = new Dictionary<ZDOID, float>();
        private static float nextWarning;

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

        internal static bool TryReturnPoint(Vector3 lastOrdinary, Vector3 ownerOrigin, out Vector3 result)
        {
            if (DreamTeleportService.Ordinary(lastOrdinary)) { result = lastOrdinary; return true; }
            if (DreamTeleportService.Ordinary(ownerOrigin)) { result = ownerOrigin; return true; }
            result = default; return false;
        }

        internal static void Clear() { lastSample.Clear(); nextWarning = 0f; }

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
            var body = character.GetComponent<Rigidbody>();
            if (body)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = safe;
            }
            character.transform.position = safe;
            data.SetPosition(safe);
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
