using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamContentPlacement
    {
        internal static bool Allowed(DreamFloorLayout layout, int room, DreamPoint point)
        {
            var placement = layout.rooms[room];
            var box = DreamFloorPlanner.Box(placement);
            if (DreamFloorPlanner.Definition(placement.room).kind != DreamRoomKind.Room || !box.Contains(point, -.7f)) return false;
            float Distance(DreamPoint p) { var d = DreamFloorPlanner.Sub(point, p); return d.x * d.x + d.z * d.z; }
            if (Distance(layout.spawn) < 6.25f || Distance(layout.next) < 16 || Distance(layout.wake) < 16) return false;
            for (int p = 0; p < DreamFloorPlanner.Definition(placement.room).ports.Length; p++)
                if (Distance(DreamFloorPlanner.Port(placement, p)) < 4) return false;
            return true;
        }
        internal static void Resolve(DreamRun run)
        {
            if (run.content == null || run.content.placed) return;
            // Isolate the temporary collider audit from the still recoverable previous
            // floor. No ZDO or source script is instantiated by Measurement.
            var origin = (Vector3)run.region + Vector3.up * 128;
            var profile = new DreamPreparationProfile(run.layout);
            var room = DreamRoom.Measurement(run.layout, origin, profile);
            try
            {
                Physics.SyncTransforms();
                List<Vector3> walk = null;
                if (!DreamFloorTraversal.Validate(room, out var failure, profile, points => walk = points))
                    throw new InvalidOperationException("Dream loot traversal rejected: " + failure);
                var used = new List<Vector3>();
                foreach (var find in run.content.finds.ToArray())
                {
                    var candidates = walk.Where(p => Allowed(run.layout, find.room, p - origin)
                        && used.All(u => Vector3.Distance(u, p) >= 1.15f))
                        .OrderBy(p => Vector3.SqrMagnitude(p - origin - (Vector3)run.layout.rooms[find.room].position)).ToArray();
                    if (candidates.Length == 0)
                    {
                        if (find.guaranteed) throw new InvalidOperationException("No reachable surface for guaranteed dream loot: " + find.id);
                        run.content.finds.Remove(find); continue;
                    }
                    // Each selected point has a verified floor and standing-player
                    // capsule; small, non-solid visuals cannot obstruct its path.
                    var point = candidates[0]; used.Add(point); find.position = point - origin;
                }
                var npc = run.content.encounter;
                if (npc != null)
                {
                    var points = walk.Where(p => Allowed(run.layout, npc.room, p - origin)
                        && used.All(u => Vector3.Distance(u, p) >= 2)
                        && !Physics.CheckBox(p + Vector3.up, new Vector3(1.4f, .95f, 1.4f), Quaternion.identity,
                            LayerMask.GetMask("piece", "Default", "static_solid", "Default_small", "terrain"), QueryTriggerInteraction.Ignore))
                        .OrderBy(p => Vector3.SqrMagnitude(p - origin - (Vector3)run.layout.rooms[npc.room].position)).ToArray();
                    if (points.Length == 0) run.content.encounter = null;
                    else npc.position = points[0] - origin;
                }
                run.content.placed = true;
                DreamFloorContent.Validate(run.content, run.layout);
            }
            finally { UnityEngine.Object.DestroyImmediate(room.gameObject); Physics.SyncTransforms(); }
        }
    }
}
