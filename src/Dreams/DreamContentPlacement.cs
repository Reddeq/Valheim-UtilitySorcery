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
        // Temporary content needs a supported local footprint, not a physical flood
        // of every room. Bounded, deterministic candidates stay away from all ports.
        internal static IEnumerable<DreamPoint> Candidates(DreamFloorLayout layout, int index)
        {
            var room=layout.rooms[index]; var definition=DreamFloorPlanner.Definition(room.room);
            foreach(var level in definition.ports.Select(p=>p.point.y).Distinct())
            foreach(var offset in Enumerable.Range(-5,11).SelectMany(x=>Enumerable.Range(-5,11).Select(z=>(x,z)))
                .OrderBy(p=>p.x*p.x+p.z*p.z).ThenBy(p=>p.x).ThenBy(p=>p.z))
            {
                var point=DreamFloorPlanner.Add(room.position,DreamFloorPlanner.Rotate(DreamFloorPlanner.P(offset.x*.75f,level+.2f,offset.z*.75f),room.turn));
                if(Allowed(layout,index,point)) yield return point;
            }
        }
        internal static void Resolve(DreamRun run)
        {
            if (run.content == null || run.content.placed) return;
            DreamFloorPlanner.Validate(run.layout);
            DreamFloorContent.Validate(run.content,run.layout);
            if(run.layout.generator>=9)
            { run.content.placed=true; return; } // Saved authored transforms need no geometry or physics probes.
            if(run.content.finds.Count==0 && run.content.encounter==null) {run.content.placed=true;return;}
            ResolvePending(run);
        }
        private static void ResolvePending(DreamRun run)
        {
            foreach (var find in run.content.finds)
            {
                var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(find.prefab) : null;
                if (!prefab || !prefab.GetComponent<ItemDrop>() || prefab.GetComponentsInChildren<Renderer>().Length == 0)
                    throw new InvalidOperationException("Dream find prefab is unavailable: " + find.prefab);
            }
            var origin = (Vector3)run.region + Vector3.up * 128;
            var profile = new DreamPreparationProfile(run.layout, "content-placement");
            var room = DreamRoom.Measurement(run.layout, origin, profile);
            bool accepted = false;
            try
            {
                using(profile.Measure(DreamStage.Sync)) Physics.SyncTransforms();
                var used = new List<Vector3>();
                int mask=LayerMask.GetMask("piece", "Default", "static_solid", "Default_small", "terrain");
                bool Place(int index,bool npc,out DreamPoint placed)
                {
                    foreach(var candidate in Candidates(run.layout,index))
                    {
                        if(!profile.Raycast(origin+(Vector3)candidate+Vector3.up*1.5f,Vector3.down,out var hit,4,mask,QueryTriggerInteraction.Ignore)
                            || hit.collider.GetComponentInParent<DreamRoom>()!=room || hit.normal.y<.7f)continue;
                        var feet=hit.point+Vector3.up*.05f;DreamPoint local=feet-origin;
                        if(!Allowed(run.layout,index,local) || used.Any(p=>Vector3.Distance(p,feet)<(npc?2:1.15f)) || !DreamTeleportService.Clear(feet))continue;
                        if(npc && Physics.CheckBox(feet+Vector3.up,new Vector3(1.4f,.95f,1.4f),Quaternion.identity,mask,QueryTriggerInteraction.Ignore))continue;
                        used.Add(feet);placed=local;return true;
                    }
                    placed=default;return false;
                }
                foreach (var find in run.content.finds.ToArray())
                {
                    if(Place(find.room,false,out var point)) find.position=point;
                    else if(find.guaranteed) throw new InvalidOperationException("No supported surface for guaranteed dream loot: "+find.id);
                    else run.content.finds.Remove(find);
                }
                var npc=run.content.encounter;
                if(npc!=null)
                {
                    if(Place(npc.room,true,out var point)) npc.position=point;
                    else run.content.encounter=null;
                }
                run.content.placed = true;
                DreamFloorContent.Validate(run.content, run.layout);
                accepted = true;
            }
            finally { UnityEngine.Object.DestroyImmediate(room.gameObject); Physics.SyncTransforms(); profile.Finish(accepted); }
        }
    }
}
