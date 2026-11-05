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
            if(run.content.finds.Count==0 && run.content.encounter==null) {run.content.placed=true;return;}
            foreach (var find in run.content.finds)
            {
                var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(find.prefab) : null;
                if (!prefab || !prefab.GetComponent<ItemDrop>() || prefab.GetComponentsInChildren<Renderer>().Length == 0)
                    throw new InvalidOperationException("Dream find prefab is unavailable: " + find.prefab);
            }
            // Isolate the temporary collider audit from the still recoverable previous
            // floor. No ZDO or source script is instantiated by Measurement.
            var origin = (Vector3)run.region + Vector3.up * 128;
            var profile = new DreamPreparationProfile(run.layout, "content-placement");
            var room = DreamRoom.Measurement(run.layout, origin, profile);
            bool accepted = false;
            try
            {
                Physics.SyncTransforms();
                List<Vector3> walk = null;
                if (!DreamFloorTraversal.Validate(room, out var failure, profile, points => walk = points))
                    throw new InvalidOperationException("Dream content traversal rejected: " + failure);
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
                    // Each selected point has a verified floor and standing-player capsule.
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
                // Audit the exact interaction footprints too. A free floor before
                // population does not prove that the populated floor remains connected.
                foreach (var find in run.content.finds)
                {
                    var marker = new GameObject("Find clearance"); marker.layer = LayerMask.NameToLayer("piece");
                    marker.transform.SetParent(room.transform, false); marker.transform.localPosition = find.position;
                    var collider = marker.AddComponent<SphereCollider>(); collider.radius = .3f; collider.center = Vector3.up * .32f;
                }
                GameObject npcClearance = null;
                if (run.content.encounter != null)
                {
                    npcClearance = new GameObject("NPC clearance"); npcClearance.layer = LayerMask.NameToLayer("piece");
                    npcClearance.transform.SetParent(room.transform, false); npcClearance.transform.localPosition = run.content.encounter.position;
                    var collider = npcClearance.AddComponent<CapsuleCollider>(); collider.radius = .35f; collider.height = 1.8f; collider.center = Vector3.up * .9f;
                }
                Physics.SyncTransforms();
                bool traversable = DreamFloorTraversal.Validate(room, out failure, profile, points => walk = points);
                if (!traversable && npcClearance)
                {
                    npcClearance.SetActive(false); run.content.encounter = null; Physics.SyncTransforms();
                    traversable = DreamFloorTraversal.Validate(room, out failure, profile, points => walk = points);
                }
                if (!traversable) throw new InvalidOperationException("Populated dream floor is obstructed: " + failure);
                foreach (var find in run.content.finds)
                    if (!walk.Any(p => Vector3.Distance(p, origin + (Vector3)find.position) < 1.5f))
                        throw new InvalidOperationException("Dream find cannot be approached: " + find.id);
                if (run.content.encounter != null && !walk.Any(p => Vector3.Distance(p, origin + (Vector3)run.content.encounter.position) < 2))
                    run.content.encounter = null;
                run.content.placed = true;
                DreamFloorContent.Validate(run.content, run.layout);
                accepted = true;
            }
            finally { UnityEngine.Object.DestroyImmediate(room.gameObject); Physics.SyncTransforms(); profile.Finish(accepted); }
        }
    }
}
