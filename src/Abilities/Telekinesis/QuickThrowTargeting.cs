using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowSelection
    {
        public static float ActualCost(float configured,float worldMultiplier) => TelekinesisBalance.Finite(configured)
            &&TelekinesisBalance.Finite(worldMultiplier)&&configured>=0&&worldMultiplier>=0?configured*worldMultiplier:float.NaN;
        public static bool Prefer(float distance,ZDOID id,float best,ZDOID bestId) => TelekinesisBalance.Finite(distance)
            &&distance>=0&&(distance<best||distance==best&&(id.UserID<bestId.UserID||id.UserID==bestId.UserID&&id.ID<bestId.ID));
    }
    internal static class QuickThrowTargeting
    {
        private static Collider[] buffer=new Collider[128];
        private static readonly HashSet<Rigidbody> seen=new HashSet<Rigidbody>();
        private static readonly int Mask=Physics.DefaultRaycastLayers&~LayerMask.GetMask("Water");
        internal static bool Suitable(TelekinesisTargetAdapter target,Player player) => target!=null&&target.Body&&!target.Body.isKinematic
            &&target.View&&target.View.IsValid()&&target.AllowsQuickThrow
            &&!target.Body.GetComponentInParent<Ship>()&&!target.Body.GetComponentInParent<Vagon>()
            &&target.CanRequest(player)&&!TelekinesisImpactHandler.Find(target.Body)
            &&TelekinesisNetworkManager.Locked(target.View.GetZDO().m_uid)==null
            &&!TelekinesisNetworkManager.PendingItem(target.View.GetZDO().m_uid);
        internal static bool Spatial(TelekinesisTargetAdapter target,Vector3 position,Vector3 eye,float range,long player)
        {
            if(target.DistanceTo(position)>range)return false;
            var from=target.Body.worldCenterOfMass;
            if(!TelekinesisPermissions.Allowed(player,from,from,TelekinesisNetworkObject.Radius(target.Body.gameObject)))return false;
            // Do not treat the caster or the target itself as a wall. Keep water
            // consistent with ordinary Telekinesis, including submerged drops.
            var delta=from-eye;
            foreach(var hit in Physics.RaycastAll(eye,delta.normalized,delta.magnitude,Mask,QueryTriggerInteraction.Ignore))
                if(hit.rigidbody!=target.Body&&!(hit.collider.GetComponentInParent<Player>() is Player owner&&owner.GetPlayerID()==player))return false;
            return true;
        }
        internal static AbilityResult Resolve(Player player,float radius,out TelekinesisTargetAdapter target,out Vector3 aim)
        {
            target=null;aim=Vector3.zero;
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
                    if(!Spatial(candidate,player.transform.position,player.GetEyePoint(),radius,player.GetPlayerID()))continue;
                    target=candidate;best=distance;bestId=id;
                }
            }
            finally { seen.Clear();Array.Clear(buffer,0,count); }
            if(target==null)return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            var camera=Utils.GetMainCamera();if(!camera)return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var ray=camera.ViewportPointToRay(new Vector3(0.5f,0.5f));aim=ray.GetPoint(1000);
            var hits=Physics.RaycastAll(ray.origin,ray.direction,1000,Mask,QueryTriggerInteraction.Collide);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(hit.collider.GetComponentInParent<Player>()==player||hit.rigidbody==target.Body)continue;
                if(hit.collider.isTrigger&&!hit.collider.GetComponentInParent<Character>())continue;
                aim=hit.point;break;
            }
            return TelekinesisThrowMath.Finite(aim)?AbilityResult.Succeeded():AbilityResult.Failed(AbilityFailure.InvalidTarget);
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
                if(!collider.enabled||collider.isTrigger||collider.attachedRigidbody!=body)continue;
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
