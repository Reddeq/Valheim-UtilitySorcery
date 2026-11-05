using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEndCaps
    {
        // Thin native endcaps close the doorway without extending saved room bounds.
        internal static DreamRoomDefinition[] Catalog => DreamCatalogData.Current.EndCaps;
        internal static DreamPlacement Placement(DreamPlacement room,int port,int catalog=DreamFloorPlanner.CatalogVersion)
        {
            var definition=DreamFloorPlanner.Definition(room.room);
            var cap=(catalog==1?DreamCatalogData.Legacy.EndCaps:Catalog).Single(d=>d.theme==definition.theme && d.ports[0].type==definition.ports[port].type);
            int direction=(room.turn+definition.ports[port].outward)%4;
            int turn=(direction+2-cap.ports[0].outward+4)%4;
            return new DreamPlacement {room=cap.id,turn=turn,
                position=DreamFloorPlanner.Sub(DreamFloorPlanner.Port(room,port),DreamFloorPlanner.Rotate(cap.ports[0].point,turn))};
        }
        internal static IEnumerable<DreamPoint> Samples(DreamPlacement room,int port)
        {
            var p=DreamFloorPlanner.Definition(room.room).ports[port];
            var origin=DreamFloorPlanner.Port(room,port);int turn=(room.turn+p.outward)%4;
            foreach(float side in new[]{-.7f,0,.7f})
                for(float y=.35f;y<p.height-.3f;y+=1)
                    yield return DreamFloorPlanner.Add(origin,DreamFloorPlanner.Rotate(DreamFloorPlanner.P(side*p.width/2,y,0),turn));
        }
        internal static bool Validate(DreamRoom room,out string failure,DreamPreparationProfile profile=null)
        {
            failure=null;
            if(room.CapGeometry.Count!=room.Layout.caps.Count)
            {failure="Missing native endcap instances.";return false;}
            for(int i=0;i<room.Layout.caps.Count;i++)
            {
                var saved=room.Layout.caps[i];var placement=room.Layout.rooms[saved.room];
                var colliders=room.CapGeometry[i].GetComponentsInChildren<Collider>()
                    .Where(c=>c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy).ToArray();
                var p=DreamFloorPlanner.Definition(placement.room).ports[saved.port];
                Vector3 forward=DreamFloorPlanner.Direction((placement.turn+p.outward)%4);
                var origin=room.transform.position+(Vector3)DreamFloorPlanner.Port(placement,saved.port);
                var axis=new Vector3(Mathf.Abs(forward.x),0,Mathf.Abs(forward.z));float reach=.25f;
                foreach(var c in colliders)
                    reach=Mathf.Max(reach,Mathf.Abs(Vector3.Dot(c.bounds.center-origin,forward))+Vector3.Dot(c.bounds.extents,axis)+.25f);
                foreach(var sample in Samples(placement,saved.port))
                {
                    var ray=new Ray(room.transform.position+(Vector3)sample-forward*reach,forward);
                    if(colliders.Any(c=>profile!=null?profile.ColliderRaycast(c,ray,reach*2):c.Raycast(ray,out _,reach*2)))continue;
                    failure="Open endcap at room="+saved.room+" port="+saved.port+" model="+room.CapGeometry[i].name+" sample="+((Vector3)sample);
                    return false;
                }
            }
            return true;
        }
    }
}