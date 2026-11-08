using System;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamSafeRoom
    {
        // Saved placements include cardinal rotation and authored cap geometry.
        // The whole reservation belongs to one encounter, even if its marker is in a cap.
        internal static bool Contains(DreamFloorLayout layout, int room, DreamPoint point)
        {
            if (layout?.kind != DreamFloorKind.Dungeon || room < 0 || room >= DreamPopulationPlanner.SectionCount(layout)) return false;
            for (int section = 0; section < DreamPopulationPlanner.SectionCount(layout); section++)
                if (DreamPopulationPlanner.Reserved(layout, section, room) && DreamPopulationPlanner.Contains(layout, section, point)) return true;
            return false;
        }
        internal static bool TryLocal(out DreamRoom floor, out DreamEncounter encounter)
        {
            floor = null; encounter = null;
            var manager = DreamRunManager.Current;
            var run = manager ? manager.DisplayRun : null;
            if (run?.state != DreamRunState.Active || run.content?.encounter == null || manager.Teleport.Protected) return false;
            floor = DreamRoom.ForRun(run.id);
            if (!floor || !floor.Ready || !floor.isActiveAndEnabled || floor.PreparedRevision != run.revision
                || !manager.AtmosphereApplies(floor) || floor.Layout.floor != run.floor) return false;
            var candidate = run.content.encounter;
            if (!Contains(floor.Layout, candidate.room, floor.transform.InverseTransformPoint(Player.m_localPlayer.transform.position))) return false;
            encounter = candidate;
            return true;
        }
    }

    // A short dwell on either side of a doorway prevents rapid reselection.
    internal sealed class DreamSafeRoomMusicState
    {
        internal const float DwellSeconds = .35f;
        internal DreamEncounterKind? Kind { get; private set; }
        private DreamEncounterKind? pending;
        private string scope;
        private int revision;
        private float since;
        internal DreamEncounterKind? Update(string floor, int floorRevision, DreamEncounterKind? candidate, float now)
        {
            if (floor == null) { Clear(); return null; }
            if (scope != floor || revision != floorRevision) { Clear(); scope = floor; revision = floorRevision; }
            if (candidate != pending) { pending = candidate; since = now; }
            if (now - since >= DwellSeconds) Kind = pending;
            return Kind;
        }
        internal void Clear() { Kind = pending = null; scope = null; since = 0; }
    }

    internal static class DreamCampfireRest
    {
        private static Player restingPlayer;
        internal static bool Near(Player player, out DreamRoom room, out DreamEncounter encounter)
        {
            room = null; encounter = null;
            if (!player || player != Player.m_localPlayer || !DreamSafeRoom.TryLocal(out room, out encounter)
                || encounter.kind != DreamEncounterKind.Campfire) return false;
            var view = room.GetComponent<DreamContentView>();
            return view && view.Campfire && view.Campfire.isActiveAndEnabled && view.Campfire.Near(player.transform.position);
        }
        [HarmonyPatch(typeof(Player), "UpdateEnvStatusEffects")]
        private static class SupplyHeat
        {
            private static void Prefix(Player __instance, out Player __state)
            {
                __state = restingPlayer; restingPlayer = null;
                if (!Near(__instance, out var room, out var encounter)) return;
                // Same entry point as EffectArea.CustomFixedUpdate. The ordinary
                // update still checks sitting/shelter, cold, wetness and burning.
                __instance.OnNearFire(room.transform.TransformPoint(encounter.position));
                restingPlayer = __instance;
            }
            private static Exception Finalizer(Exception __exception, Player __state)
            { restingPlayer = __state; return __exception; }
        }
        [HarmonyPatch(typeof(Player), nameof(Player.IsSensed))]
        private static class IgnoreThreatsBeyondWalls
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (!__result || restingPlayer != __instance || !Near(__instance, out var room, out var encounter)) return;
                // A wandering enemy inside the room still prevents rest. Only
                // threats beyond this room's reservation are ignored, in this call.
                foreach (var character in Character.GetAllCharacters())
                    if (character && character != __instance && !character.IsDead() && BaseAI.IsEnemy(__instance, character)
                        && DreamSafeRoom.Contains(room.Layout, encounter.room, room.transform.InverseTransformPoint(character.transform.position))) return;
                __result = false;
            }
        }
    }
}
