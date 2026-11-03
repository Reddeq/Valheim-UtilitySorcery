using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One bounded physical flood test per floor, during protected entry, never every frame.
    internal static class DreamFloorTraversal
    {
        internal static bool Validate(DreamRoom room)
        {
            const float step=.65f;
            var avatar=Player.m_localPlayer?Player.m_localPlayer.GetComponent<CapsuleCollider>():null;
            float radius=avatar?Mathf.Max(.3f,avatar.radius):.35f;
            float height=avatar?Mathf.Max(1.8f,avatar.height):1.8f;
            var layout=room.Layout;
            var origin=room.transform.position;
            int mask=LayerMask.GetMask("piece","Default","static_solid","Default_small","terrain");
            var boxes=layout.rooms.Select(DreamFloorPlanner.Box)
                .Concat(Enumerable.Range(1,layout.rooms.Count-1).Select(i=>DreamFloorPlanner.Link(layout,i))).ToArray();
            var walk=new Dictionary<(int x,int z),Vector3>();
            int minX=(int)Math.Floor(layout.bounds.min.x/step),maxX=(int)Math.Ceiling(layout.bounds.max.x/step);
            int minZ=(int)Math.Floor(layout.bounds.min.z/step),maxZ=(int)Math.Ceiling(layout.bounds.max.z/step);
            for(int x=minX;x<=maxX;x++) for(int z=minZ;z<=maxZ;z++)
            {
                var local=new Vector3(x*step,.2f,z*step);
                if(!boxes.Any(b=>b.Contains(local)))continue;
                var start=origin+local+Vector3.up*1.5f;
                if(!Physics.Raycast(start,Vector3.down,out var floor,4,mask,QueryTriggerInteraction.Ignore)
                    || floor.normal.y<.7f || floor.collider.GetComponentInParent<DreamRoom>()!=room
                    || Mathf.Abs(floor.point.y-origin.y)>.5f)continue;
                var feet=floor.point+Vector3.up*.05f;
                if(Physics.CheckCapsule(feet+Vector3.up*radius,feet+Vector3.up*(height-radius),radius,mask,QueryTriggerInteraction.Ignore))continue;
                walk.Add((x,z),feet);
            }
            var startKey=((int)Math.Round(layout.spawn.x/step),(int)Math.Round(layout.spawn.z/step));
            if(!walk.ContainsKey(startKey))return false;
            var reached=new HashSet<(int x,int z)> {startKey};var queue=new Queue<(int x,int z)>();queue.Enqueue(startKey);
            var offsets=new[] {(1,0),(-1,0),(0,1),(0,-1)};
            while(queue.Count>0)
            {
                var key=queue.Dequeue();
                foreach(var offset in offsets)
                {
                    var next=(key.x+offset.Item1,key.z+offset.Item2);
                    if(!reached.Contains(next) && walk.TryGetValue(next,out var point) && Mathf.Abs(point.y-walk[key].y)<.35f)
                    {reached.Add(next);queue.Enqueue(next);}
                }
            }
            bool Near(DreamPoint p,float range) => reached.Any(key=>Vector3.Distance(walk[key],origin+(Vector3)p)<range);
            foreach(var placement in layout.rooms)
                if(!reached.Any(key=>DreamFloorPlanner.Box(placement).Contains(walk[key]-origin)))return false;
            for(int i=1;i<layout.rooms.Count;i++)
            {
                var placement=layout.rooms[i];
                if(!Near(DreamFloorPlanner.Port(placement,placement.port),2.2f)
                    || !Near(DreamFloorPlanner.Port(layout.rooms[placement.parent],placement.parentPort),2.2f))return false;
            }
            return Near(layout.next,2.5f) && Near(layout.wake,2.5f);
        }
    }
}
