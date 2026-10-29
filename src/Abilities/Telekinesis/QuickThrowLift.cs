using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowLift : IDisposable
    {
        private static readonly Collider[] overlaps=new Collider[256];
        private readonly Rigidbody body;
        private readonly Vector3 origin,velocity,angular;
        private readonly float height,duration;
        private float elapsed;
        private bool disposed;
        internal QuickThrowLift(TelekinesisTargetAdapter target,float height,float duration)
        {
            body=target.Body;origin=body.position;velocity=body.linearVelocity;angular=body.angularVelocity;
            this.height=height;this.duration=duration;body.isKinematic=true;
        }
        internal static bool Plan(TelekinesisTargetAdapter target,float desired,out float height)
        {
            height=desired;
            if(target==null||!target.Body||!target.Body.detectCollisions||!TelekinesisBalance.Finite(desired)||desired<=0
                ||!TelekinesisThrowMath.Finite(target.Body.position)||!TelekinesisThrowMath.Finite(target.Body.linearVelocity))return false;
            foreach(var hit in target.Body.SweepTestAll(Vector3.up,desired+0.03f,QueryTriggerInteraction.Collide))
            {
                var collider=hit.collider;
                if(!collider||collider.attachedRigidbody==target.Body||collider.gameObject.layer==LayerMask.NameToLayer("Water")
                    ||collider.isTrigger&&!collider.GetComponentInParent<Character>())continue;
                if(hit.distance<=0.03f&&Vector3.Dot(hit.normal,Vector3.up)>0.5f)continue; // Contact we move away from.
                height=Mathf.Min(height,Mathf.Max(0,hit.distance-0.04f));
            }
            return height>=Mathf.Min(0.2f,desired*0.5f)&&FreeEndpoints(target,height);
        }
        private static bool Relevant(TelekinesisTargetAdapter target,Collider collider)=>collider&&collider.enabled
            &&collider.attachedRigidbody!=target.Body&&collider.gameObject.layer!=LayerMask.NameToLayer("Water")
            &&(!collider.isTrigger||collider.GetComponentInParent<Character>());
        private static bool FreeEndpoints(TelekinesisTargetAdapter target,float height)
        {
            var bounds=new Bounds();var found=false;
            foreach(var collider in target.ShapeColliders)
            {
                if(!collider||!collider.enabled||!collider.gameObject.activeInHierarchy||collider.isTrigger||collider.attachedRigidbody!=target.Body)continue;
                if(!(collider is BoxCollider)&&!(collider is SphereCollider)&&!(collider is CapsuleCollider)
                    &&!(collider is MeshCollider mesh&&mesh.convex))return false;
                if(!found){bounds=collider.bounds;found=true;}else bounds.Encapsulate(collider.bounds);
            }
            if(!found)return false;
            var swept=bounds;swept.Encapsulate(new Bounds(bounds.center+Vector3.up*height,bounds.size));
            var count=Physics.OverlapBoxNonAlloc(swept.center,swept.extents+Vector3.one*0.01f,overlaps,Quaternion.identity,
                Physics.AllLayers,QueryTriggerInteraction.Collide);
            try
            {
                if(count==overlaps.Length)return false;
                for(var i=0;i<count;i++)
                {
                    var other=overlaps[i];if(!Relevant(target,other))continue;
                    foreach(var own in target.ShapeColliders)
                    {
                        if(!own||!own.enabled||!own.gameObject.activeInHierarchy||own.isTrigger||own.attachedRigidbody!=target.Body)continue;
                        if(other.GetComponentInParent<Heightmap>())
                        {
                            // A one-sided terrain mesh need not report an initial
                            // overlap from below. Measure the actual mesh surface
                            // from above, not the coarse Heightmap height grid.
                            var center=own.bounds.center;
                            var bottom=own.ClosestPoint(new Vector3(center.x,own.bounds.min.y-1,center.z));
                            var top=new Vector3(bottom.x,own.bounds.max.y+height+1,bottom.z);
                            if(other.Raycast(new Ray(top,Vector3.down),out var ground,height+own.bounds.size.y+2)
                                &&ground.point.y-bottom.y>0.25f)return false;
                        }
                        if(Physics.ComputePenetration(own,own.transform.position,own.transform.rotation,other,other.transform.position,
                            other.transform.rotation,out var direction,out var depth)&&depth>0.02f)
                        {
                            // Only shallow upward escape from existing Heightmap
                            // penetration is allowed; closed walls/rocks are rejected.
                            if(!other.GetComponentInParent<Heightmap>()||direction.y<0.5f||depth>0.25f)return false;
                        }
                        if(Physics.ComputePenetration(own,own.transform.position+Vector3.up*height,own.transform.rotation,other,
                            other.transform.position,other.transform.rotation,out _,out var endDepth)&&endDepth>0.005f)return false;
                    }
                }
                return true;
            }
            finally { Array.Clear(overlaps,0,count); }
        }
        // 0=pending, 1=complete, -1=blocked. Never write Transform or disable contacts.
        internal int Tick(TelekinesisTargetAdapter target,float dt)
        {
            if(disposed||!body)return -1;
            elapsed+=dt;
            var destination=origin+Vector3.up*(height*Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/duration)));
            var delta=destination-body.position;
            if(!QuickThrowPrediction.PreparationOffset(body.position-origin,height))return -1;
            if(delta.y>0.001f&&(!Plan(target,delta.y,out var available)||available+0.01f<delta.y))return -1;
            body.MovePosition(destination);
            if(elapsed<duration)return 0;
            if(Vector3.Distance(body.position,origin+Vector3.up*height)<0.06f)return 1;
            return elapsed>duration+0.2f?-1:0;
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            if(!body)return;
            body.isKinematic=false;body.linearVelocity=velocity;body.angularVelocity=angular;
        }
    }
}
