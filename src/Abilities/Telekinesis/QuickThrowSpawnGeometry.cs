using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class QuickThrowSpawnGeometry
    {
        // Keep the known arrow orientation; spear drop models face the opposite
        // way in the same frame. Other models retain the previous yaw convention.
        internal static float Yaw(string prefab,global::Skills.SkillType skill)
            => skill==global::Skills.SkillType.Spears || (!string.IsNullOrEmpty(prefab)
                && prefab.StartsWith("Spear",StringComparison.OrdinalIgnoreCase)) ? 0f : 180f;
        internal static bool Directed(GameObject prefab)
        {
            var drop=prefab?prefab.GetComponent<ItemDrop>():null;
            var item=drop?drop.m_itemData:null;
            return item?.m_shared!=null && (InventoryQuickThrowRules.Ammunition(item)||item.IsWeapon()
                ||item.m_shared.m_skillType==global::Skills.SkillType.Spears
                ||prefab.name.StartsWith("Spear",StringComparison.OrdinalIgnoreCase));
        }
        internal static Vector3? SampleAim(Player player,GameObject prefab)
        {
            if(!player||player!=Player.m_localPlayer||!Directed(prefab))return null;
            return QuickThrowTargeting.Aim(player,null,out var aim).Success ? aim : (Vector3?)null;
        }
        internal static Vector3 AimDirection(Vector3 origin,Vector3 aim,Vector3 fallback)
        {
            var delta=aim-origin;
            return TelekinesisThrowMath.Finite(delta)&&delta.sqrMagnitude>0.0001f?delta.normalized:fallback;
        }
        internal static Quaternion Rotation(Player player,GameObject prefab,Vector3 position,Vector3? aim)
        {
            var drop=prefab?prefab.GetComponent<ItemDrop>():null;
            var offset=Quaternion.Euler(0f,Yaw(prefab?prefab.name:"",
                drop && drop.m_itemData?.m_shared!=null?drop.m_itemData.m_shared.m_skillType:global::Skills.SkillType.None),0f);
            var facing=player.transform.rotation;
            if(aim.HasValue&&Directed(prefab))
            {
                var forward=player.transform.forward;
                var direction=AimDirection(position,aim.Value,forward);
                // Swing the model's authored forward axis toward the aim point.
                // Unlike yaw-only orientation this preserves elevation and avoids
                // a singular LookRotation up vector when aiming straight up/down.
                facing=Quaternion.FromToRotation(forward,direction)*facing;
            }
            return facing*offset;
        }
        // Bounded deterministic alternatives: no arbitrary teleport through walls.
        // Prefer the shoulder, then nearby upward/forward positions.
        internal static Vector3 CandidateOffset(int index,Vector3 forward,Vector3 right)
        {
            switch(index)
            {
                case 1:return Vector3.up*0.35f;
                case 2:return forward*0.4f;
                case 3:return Vector3.up*0.35f+forward*0.4f;
                case 4:return Vector3.up*0.7f;
                case 5:return -right*0.35f+Vector3.up*0.35f;
                case 6:return forward*0.75f+Vector3.up*0.35f;
                default:return Vector3.zero;
            }
        }
        internal const int CandidateCount=7;

        private static bool Obstacle(Collider collider,ItemDrop self)
            => collider && collider.enabled && collider.gameObject.layer!=LayerMask.NameToLayer("Water")
                && (!collider.isTrigger||collider.GetComponentInParent<Character>())
                && (!self||collider.GetComponentInParent<ItemDrop>()!=self);

        private static bool ClearPath(Player player,Vector3 point,ItemDrop self,out string reason)
        {
            reason=null;
            var eye=player.GetEyePoint();var delta=point-eye;
            if(delta.sqrMagnitude<0.0001f)return true;
            foreach(var hit in Physics.RaycastAll(eye,delta.normalized,delta.magnitude,Physics.AllLayers,QueryTriggerInteraction.Ignore))
                if(Obstacle(hit.collider,self)&&hit.collider.GetComponentInParent<Player>()!=player)
                {reason="SpawnPath collider="+hit.collider.name+" layer="+LayerMask.LayerToName(hit.collider.gameObject.layer);return false;}
            return true;
        }

        // The enclosing sphere is broadphase ONLY. Exact convex collider-vs-
        // collider penetration at the candidate pose decides if it is blocked.
        // This works without instantiating a second ItemDrop or network object.
        internal static bool Free(Player player,GameObject model,Vector3 position,Quaternion rotation,
            float radius,ItemDrop self,out string reason)
        {
            reason=null;
            if(!model||!TelekinesisThrowMath.Finite(position)||!TelekinesisBalance.Finite(radius)||radius<=0f||radius>2f)
            {reason="SpawnInvalidGeometry";return false;}
            if(!TelekinesisPermissions.Allowed(player.GetPlayerID(),player.transform.position,position,radius))
            {reason="SpawnPositionOrPermission";return false;}
            if(!ClearPath(player,position,self,out reason))return false;
            var inverse=Quaternion.Inverse(model.transform.rotation);
            var body=model.GetComponent<Rigidbody>();
            var nearby=Physics.OverlapSphere(position,radius,Physics.AllLayers,QueryTriggerInteraction.Collide);
            var solid=false;
            foreach(var collider in model.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger)continue;
                if(!TelekinesisGeometry.SupportsClosest(collider)||TelekinesisGeometry.PrefabBody(collider)!=body)
                {reason="SpawnUnsupportedCollider";return false;}
                solid=true;
                var pose=position+rotation*(inverse*(collider.transform.position-model.transform.position));
                var orientation=rotation*inverse*collider.transform.rotation;
                if(!BoundsAt(collider,pose,orientation,out var bounds))
                {reason="SpawnInvalidGeometry";return false;}
                if(!ClearPath(player,bounds.center,self,out reason))return false;
                foreach(var obstacle in nearby)
                {
                    if(!Obstacle(obstacle,self)||ReferenceEquals(obstacle,collider))continue;
                    if(Physics.ComputePenetration(collider,pose,orientation,obstacle,obstacle.transform.position,
                        obstacle.transform.rotation,out _,out var depth)&&depth>0f)
                    {reason="SpawnOverlap collider="+obstacle.name+" layer="+LayerMask.LayerToName(obstacle.gameObject.layer);return false;}
                }
                // ComputePenetration ignores backfaces. Sample the bottom of the
                // actual convex shape against the terrain height, including when
                // the whole item is buried. Never use a spear's full length as
                // its vertical clearance.
                if(!TerrainClear(collider,pose,orientation,bounds))
                {reason="SpawnTerrain";return false;}
            }
            if(!solid)reason="SpawnNoSolidCollider";
            return solid;
        }

        private static bool BoundsAt(Collider collider,Vector3 position,Quaternion rotation,out Bounds bounds)
        {
            Vector3 center,size;
            if(collider is BoxCollider box){center=box.center;size=box.size;}
            else if(collider is SphereCollider sphere)
            {center=sphere.center;size=Vector3.one*sphere.radius*2f;}
            else if(collider is CapsuleCollider capsule)
            {
                center=capsule.center;size=Vector3.one*capsule.radius*2f;
                size[capsule.direction]=Mathf.Max(capsule.height,size[capsule.direction]);
            }
            else if(collider is MeshCollider mesh&&mesh.sharedMesh)
            {center=mesh.sharedMesh.bounds.center;size=mesh.sharedMesh.bounds.size;}
            else {bounds=default;return false;}
            var scale=collider.transform.lossyScale;
            var scaled=Vector3.Scale(size*0.5f,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
            // Unity sphere/capsule radii use the largest perpendicular scale.
            if(collider is SphereCollider)
                scaled=Vector3.one*Mathf.Max(scaled.x,Mathf.Max(scaled.y,scaled.z));
            else if(collider is CapsuleCollider cap)
            {
                var axis=cap.direction;
                var r=Mathf.Max(scaled[(axis+1)%3],scaled[(axis+2)%3]);
                scaled[(axis+1)%3]=r;scaled[(axis+2)%3]=r;scaled[axis]=Mathf.Max(scaled[axis],r);
            }
            var worldCenter=position+rotation*Vector3.Scale(center,scale);
            var x=rotation*(Vector3.right*scaled.x);var y=rotation*(Vector3.up*scaled.y);var z=rotation*(Vector3.forward*scaled.z);
            var extents=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
            bounds=new Bounds(worldCenter,extents*2f);
            return TelekinesisThrowMath.Finite(worldCenter)&&TelekinesisThrowMath.Finite(extents);
        }
        private static bool TerrainClear(Collider collider,Vector3 pose,Quaternion rotation,Bounds bounds)
        {
            var min=bounds.min;var max=bounds.max;
            var nx=Mathf.Clamp(Mathf.CeilToInt(bounds.size.x/0.35f),1,12);
            var nz=Mathf.Clamp(Mathf.CeilToInt(bounds.size.z/0.35f),1,12);
            var mask=LayerMask.GetMask("terrain");
            for(var x=0;x<=nx;x++)
                for(var z=0;z<=nz;z++)
                {
                    // Project a point just below the shape to its actual surface.
                    var probe=new Vector3(Mathf.Lerp(min.x,max.x,x/(float)nx),min.y-0.05f,Mathf.Lerp(min.z,max.z,z/(float)nz));
                    var surface=Physics.ClosestPoint(probe,collider,pose,rotation);
                    if(!TelekinesisThrowMath.Finite(surface))return false;
                    var top=new Vector3(surface.x,max.y+10f,surface.z);
                    if(Physics.Raycast(top,Vector3.down,out var hit,max.y-min.y+10.1f,mask,QueryTriggerInteraction.Ignore)
                        &&hit.point.y>surface.y-0.015f)return false;
                }
            return true;
        }
    }
}
