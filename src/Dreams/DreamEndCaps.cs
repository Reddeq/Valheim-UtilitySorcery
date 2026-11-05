using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEndCaps
    {
        // Native endcaps close ports; their interior need not be walkable.
        internal static DreamRoomDefinition[] Catalog => DreamCatalogData.Current.EndCaps;
        internal static bool Matches(DreamRoomDefinition cap,DreamRoomDefinition room,int port)
        {
            var a=cap.ports[0];var b=room.ports[port];
            return cap.theme==room.theme && a.type==b.type && a.width==b.width && a.height==b.height;
        }
        internal static DreamPlacement Placement(DreamPlacement room,int port,int catalog=DreamFloorPlanner.CatalogVersion,string template=null)
        {
            var definition=DreamFloorPlanner.Definition(room.room);
            var choices=DreamCatalogData.ForVersion(catalog).EndCaps;
            var cap=template==null ? choices.Single(d=>Matches(d,definition,port) && (d.size.x==0 || d.size.z==0))
                : choices.SingleOrDefault(d=>d.id==template && Matches(d,definition,port));
            if(cap==null) throw new InvalidDataException("Unavailable/incompatible endcap: "+template);
            int direction=(room.turn+definition.ports[port].outward)%4;
            int turn=(direction+2-cap.ports[0].outward+4)%4;
            if(!cap.Allows(turn)) throw new InvalidDataException("Unsupported endcap rotation: "+cap.id);
            return new DreamPlacement {room=cap.id,turn=turn,
                position=DreamFloorPlanner.Sub(DreamFloorPlanner.Port(room,port),DreamFloorPlanner.Rotate(cap.ports[0].point,turn))};
        }
        internal static bool Choose(DreamFloorLayout layout,DreamRandom random)
        {
            var occupied=layout.rooms.Select(DreamFloorPlanner.Box).ToList();
            foreach(var saved in layout.caps)
            {
                var room=layout.rooms[saved.room];var definition=DreamFloorPlanner.Definition(room.room);
                var choices=Catalog.Where(d=>Matches(d,definition,saved.port)).Where(d=>
                {
                    var box=DreamFloorPlanner.Box(Placement(room,saved.port,layout.catalog,d.id));
                    return DreamFloorPlanner.InRegion(box) && !occupied.Any(b=>b.Intersects(box));
                }).ToArray();
                if(choices.Length==0) return false;
                double ticket=random.Next(1000000)/1000000d*choices.Sum(d=>d.weight);
                var chosen=choices[0];
                foreach(var choice in choices) {ticket-=choice.weight;if(ticket<0) {chosen=choice;break;}}
                saved.template=chosen.id;
                occupied.Add(DreamFloorPlanner.Box(Placement(room,saved.port,layout.catalog,saved.template)));
            }
            return true;
        }
        internal static IEnumerable<DreamPoint> Samples(DreamPlacement room,int port)
        {
            var p=DreamFloorPlanner.Definition(room.room).ports[port];
            var origin=DreamFloorPlanner.Port(room,port);int turn=(room.turn+p.outward)%4;
            foreach(float side in new[]{-.7f,0,.7f})
                for(float y=.35f;y<p.height-.3f;y+=1)
                    yield return DreamFloorPlanner.Add(origin,DreamFloorPlanner.Rotate(DreamFloorPlanner.P(side*p.width/2,y,0),turn));
        }
        internal static IEnumerable<DreamPoint> CapsuleSamples(DreamPort port,float radius,float height)
        {
            if(port.width<radius*2 || port.height<height+.1f)yield break;
            float span=port.width/2-radius,top=port.height-height-.05f;
            foreach(float side in new[]{-span,0,span})
                foreach(float y in new[]{.05f,(.05f+top)/2,top})yield return DreamFloorPlanner.P(side,y,0);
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
                if(room.Layout.generator>=8)
                {
                    var body=DreamFloorTraversal.Body();
                    var samples=CapsuleSamples(p,body.radius,body.height).ToArray();
                    if(samples.Length==0) {failure="Player capsule does not fit the capped portal.";return false;}
                    // Start beyond the collider bounds plus the capsule radius: casts
                    // that begin already overlapping a collider may not report that hit.
                    reach+=body.radius+.1f;
                    var owned=new HashSet<Collider>(colliders);
                    foreach(var sample in samples)
                    {
                        var feet=origin+(Vector3)DreamFloorPlanner.Rotate(sample,(placement.turn+p.outward)%4)-forward*reach;
                        var a=feet+Vector3.up*body.radius;var b=feet+Vector3.up*(body.height-body.radius);
                        var hits=profile!=null?profile.CapsuleCastAll(a,b,body.radius,forward,reach*2,LayerMask.GetMask("piece"))
                            :Physics.CapsuleCastAll(a,b,body.radius,forward,reach*2,LayerMask.GetMask("piece"),QueryTriggerInteraction.Ignore);
                        if(hits.Any(h=>owned.Contains(h.collider)))continue;
                        failure="Open endcap for player capsule at room="+saved.room+" port="+saved.port+" model="+room.CapGeometry[i].name+" sample="+((Vector3)sample);
                        return false;
                    }
                    continue;
                }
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