using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowSelection
    {
        public static bool Prefer(float distance,ZDOID id,float best,ZDOID bestId) => TelekinesisBalance.Finite(distance)
            &&distance>=0&&(distance<best||distance==best&&(id.UserID<bestId.UserID||id.UserID==bestId.UserID&&id.ID<bestId.ID));
    }
    internal static class QuickThrowTargeting
    {
        private static Collider[] buffer=new Collider[128];
        private static RaycastHit[] aimHits=new RaycastHit[32];
        private const int MaximumAimBuffer=4096;
        private static readonly HashSet<Rigidbody> seen=new HashSet<Rigidbody>();
        private static readonly int Mask=Physics.DefaultRaycastLayers&~LayerMask.GetMask("Water");
        internal static bool Suitable(TelekinesisTargetAdapter target,Player player) => target!=null&&target.Body&&!target.Body.isKinematic
            &&target.View&&target.View.IsValid()&&target.AllowsQuickThrow
            &&!target.Body.GetComponentInParent<Ship>()&&!target.Body.GetComponentInParent<Vagon>()
            &&target.CanRequest(player)&&!TelekinesisImpactHandler.Find(target.Body)
            &&TelekinesisNetworkManager.Locked(target.View.GetZDO().m_uid)==null
            &&!TelekinesisNetworkManager.PendingItem(target.View.GetZDO().m_uid);
        internal static bool Spatial(TelekinesisTargetAdapter target,Vector3 position,Vector3 eye,float range,long player,
            QuickThrowCombatSettings combat=null,bool prepared=false)
        {
            if(target.DistanceTo(position)>range)return false;
            var from=target.Body.worldCenterOfMass;
            if(!TelekinesisPermissions.Allowed(player,from,from,TelekinesisNetworkObject.Radius(target.Body.gameObject)))return false;
            var height=0f;
            if(combat?.Lift==true&&!prepared)
            {
                if(!QuickThrowLift.Plan(target,combat.LiftHeight,out height)
                    ||!TelekinesisPermissions.Allowed(player,from,from+Vector3.up*height,TelekinesisNetworkObject.Radius(target.Body.gameObject)))return false;
            }
            if(Clear(target,eye,from,player,out var terrainOnly))return true;
            if(combat?.ImprovedLOS!=true)return false;
            foreach(var collider in target.Body.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger||collider.attachedRigidbody!=target.Body||!TelekinesisGeometry.SupportsClosest(collider))continue;
                var upper=collider.bounds.center+Vector3.up*(collider.bounds.extents.y*0.8f);
                if(Clear(target,eye,upper,player,out _)||Clear(target,eye,collider.ClosestPoint(eye),player,out _))return true;
            }
            // Only terrain may be bypassed by a verified vertical corridor. A wall
            // or opaque rock never becomes transparent merely because lift is enabled.
            return terrainOnly&&height>0&&Clear(target,eye,from+Vector3.up*height,player,out _);
        }
        private static bool Clear(TelekinesisTargetAdapter target,Vector3 eye,Vector3 from,long player,out bool terrainOnly)
        {
            terrainOnly=true;var clear=true;
            // Do not treat the caster or the target itself as a wall. Keep water
            // consistent with ordinary Telekinesis, including submerged drops.
            var delta=from-eye;
            foreach(var hit in Physics.RaycastAll(eye,delta.normalized,delta.magnitude,Mask,QueryTriggerInteraction.Ignore))
                if(hit.rigidbody!=target.Body&&!(hit.collider.GetComponentInParent<Player>() is Player owner&&owner.GetPlayerID()==player))
                {clear=false;if(!hit.collider.GetComponentInParent<Heightmap>())terrainOnly=false;}
            return clear;
        }
        internal static AbilityResult Resolve(Player player,float radius,out TelekinesisTargetAdapter target,out Vector3 aim,out bool noTarget,QuickThrowCombatSettings combat=null)
        {
            target=null;aim=Vector3.zero;noTarget=false;
            if(!TelekinesisBalance.Finite(radius)||radius<=0)return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            int count;
            while(true)
            {
                count=Physics.OverlapSphereNonAlloc(player.transform.position,radius,buffer,Mask,QueryTriggerInteraction.Ignore);
                if(count<buffer.Length)break;
                if(buffer.Length>=4096){Array.Clear(buffer,0,buffer.Length);return AbilityResult.Failed(AbilityFailure.Rejected);}
                buffer=new Collider[buffer.Length*2];
            }
            seen.Clear();var best=float.PositiveInfinity;var bestId=ZDOID.None;
            try
            {
                for(var i=0;i<count;i++)
                {
                    var collider=buffer[i];buffer[i]=null;
                    var body=collider?collider.attachedRigidbody:null;
                    if(!body||!seen.Add(body))continue;
                    var candidate=TelekinesisTargets.Resolve(body);
                    if(!Suitable(candidate,player))continue;
                    var distance=candidate.DistanceTo(player.transform.position);var id=candidate.View.GetZDO().m_uid;
                    if(!QuickThrowSelection.Prefer(distance,id,best,bestId))continue;
                    if(!Spatial(candidate,player.transform.position,player.GetEyePoint(),radius,player.GetPlayerID(),combat))continue;
                    target=candidate;best=distance;bestId=id;
                }
            }
            finally { seen.Clear();Array.Clear(buffer,0,count); }
            if(target==null){noTarget=true;return AbilityResult.Failed(AbilityFailure.InvalidTarget);}
            return Aim(player,target,out aim);
        }
        internal static AbilityResult Aim(Player player,TelekinesisTargetAdapter target,out Vector3 aim,Ray? releaseRay=null)
        {
            aim=Vector3.zero;
            var camera=Utils.GetMainCamera();if(!camera)return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var ray=releaseRay??camera.ViewportPointToRay(new Vector3(0.5f,0.5f));aim=ray.GetPoint(1000);
            int count;
            while(true)
            {
                count=Physics.RaycastNonAlloc(ray.origin,ray.direction,aimHits,1000,Mask,QueryTriggerInteraction.Collide);
                if(count<aimHits.Length)
                {
                    try { aim=NearestAim(aimHits,count,player,target,aim); }
                    finally { Array.Clear(aimHits,0,count); }
                    break;
                }
                // A saturated non-alloc query does not guarantee the nearest hits.
                // Preserve correctness even in exceptional, densely modded scenes.
                Array.Clear(aimHits,0,aimHits.Length);
                if(aimHits.Length>=MaximumAimBuffer)
                {
                    var all=Physics.RaycastAll(ray.origin,ray.direction,1000,Mask,QueryTriggerInteraction.Collide);
                    aim=NearestAim(all,all.Length,player,target,aim);break;
                }
                aimHits=new RaycastHit[aimHits.Length*2];
            }
            return TelekinesisThrowMath.Finite(aim)?AbilityResult.Succeeded():AbilityResult.Failed(AbilityFailure.InvalidTarget);
        }
        private static Vector3 NearestAim(RaycastHit[] hits,int count,Player player,TelekinesisTargetAdapter target,Vector3 fallback)
        {
            var best=float.PositiveInfinity;var aim=fallback;
            for(var i=0;i<count;i++)
            {
                var hit=hits[i];var collider=hit.collider;
                if(!collider||!TelekinesisBalance.Finite(hit.distance)||hit.distance>=best)continue;
                if(collider.GetComponentInParent<Player>()==player||target!=null&&hit.rigidbody==target.Body)continue;
                if(collider.isTrigger&&!collider.GetComponentInParent<Character>())continue;
                best=hit.distance;aim=hit.point;
            }
            return aim;
        }
        internal static bool SupportedPrefab(GameObject prefab)
        {
            if(!prefab||prefab.GetComponent<Character>()||prefab.GetComponent<Ship>()||prefab.GetComponent<Vagon>())return false;
            var body=prefab.GetComponent<Rigidbody>();var sync=prefab.GetComponent<ZSyncTransform>();
            return body&&!body.isKinematic&&sync&&sync.m_syncPosition&&sync.m_syncRotation
                &&prefab.GetComponentsInChildren<ZNetView>().Length==1&&TelekinesisTargets.Resolve(body)?.AllowsQuickThrow==true;
        }
        internal static float NetworkDistance(GameObject prefab,ZDO zdo,Vector3 point)
        {
            // Dedicated servers may have only the ZDO and prefab geometry. The
            // native query accepts an explicit collider pose without instantiation.
            var inverse=Quaternion.Inverse(prefab.transform.rotation);
            var rotation=zdo.GetRotation();var best=float.PositiveInfinity;
            var body=prefab.GetComponent<Rigidbody>();
            foreach(var collider in prefab.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger||TelekinesisGeometry.PrefabBody(collider)!=body)continue;
                if(!(collider is BoxCollider)&&!(collider is SphereCollider)&&!(collider is CapsuleCollider)
                    &&!(collider is MeshCollider mesh&&mesh.convex))continue;
                var position=zdo.GetPosition()+rotation*(inverse*(collider.transform.position-prefab.transform.position));
                var pose=rotation*inverse*collider.transform.rotation;
                var nearest=Physics.ClosestPoint(point,collider,position,pose);
                best=Mathf.Min(best,Vector3.Distance(point,nearest));
            }
            return best;
        }
    }
}
