using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Only private geometry is changed. Native marker scale/pivot is not a suitable
    // interaction footprint for the narrowest selected crypt rooms.
    internal static class DreamExitPresentation
    {
        internal static GameObject Prop(DreamExitProp prop, Transform parent, DreamPoint position, float yaw, bool next)
        {
            // Saved prop records remain intact; every wake presentation uses the
            // totem, including layouts created before it was introduced.
            if (!next) return DreamWakeTotem.Create(parent, position, yaw);
            if (DreamExitPropCatalog.IsCandle(prop)) return DreamCandle.Create(parent, position, yaw);
            var prefab = Jotunn.Managers.PrefabManager.Instance.GetPrefab(prop.prefab);
            if (!prefab) throw new InvalidOperationException("Dream exit prefab unavailable: " + prop.prefab);
            var root = new GameObject("Dream next floor");
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            root.transform.SetParent(parent, false); root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var pivot = new GameObject("Visual offset"); pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = prop.offset;
            pivot.transform.localRotation = Quaternion.Euler(prop.rotation);
            // Copy meshes only. No source furniture, ItemDrop, destructible, collider or ZNetView.
            var attach = prefab.transform.Find("attach");
            var visual = DreamContentVisual.Project(attach ? attach : prefab.transform, pivot.transform);
            visual.transform.localRotation = Quaternion.identity; visual.transform.localScale *= prop.scale;
            // Normalize the pivot to the floor without moving the authored anchor.
            DreamContentVisual.Fit(visual, .85f);
            var hit = root.AddComponent<CapsuleCollider>();
            hit.radius = .4f; hit.height = 1.1f; hit.center = Vector3.up * .55f;
            root.AddComponent<DreamNextFloor>();
            return root;
        }
        internal const float Footprint=.5f, Height=1.35f, RuneSide=.65f, WakeSide=.85f;
        internal static float FitScale(DreamPoint size)
        {
            if(!size.Finite || size.x<0 || size.y<=0 || size.z<0 || Math.Max(size.x,size.z)<=0)
                throw new ArgumentOutOfRangeException(nameof(size));
            return (float)Math.Min(1,Math.Min(Height/size.y,Math.Min(
                size.x>0?Footprint/size.x:1,size.z>0?Footprint/size.z:1)));
        }
        internal static DreamPoint Offset(DreamPoint min,DreamPoint max,float scale) => DreamFloorPlanner.P(
            -(min.x+max.x)*.5f*scale,-min.y*scale,-(min.z+max.z)*.5f*scale);
        internal static GameObject Rune(GameObject model,Transform parent)
        {
            var found=false;var bounds=new Bounds();
            void Include(Transform node,Bounds local)
            {
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
                {
                    var corner=local.center+Vector3.Scale(local.extents,new Vector3(x,y,z));
                    var point=model.transform.InverseTransformPoint(node.TransformPoint(corner));
                    if(found)bounds.Encapsulate(point);else {bounds=new Bounds(point,Vector3.zero);found=true;}
                }
            }
            foreach(var filter in model.GetComponentsInChildren<MeshFilter>(true))
                if(filter.sharedMesh)Include(filter.transform,filter.sharedMesh.bounds);
            foreach(var collider in model.GetComponentsInChildren<MeshCollider>(true))
                if(collider.sharedMesh)Include(collider.transform,collider.sharedMesh.bounds);
            if(!found)throw new InvalidOperationException("Dream vegvisir has no measurable geometry.");
            var scale=FitScale(bounds.size);
            var root=new GameObject("Dream rune presentation");root.transform.SetParent(parent,false);
            model.transform.SetParent(root.transform,false);
            model.transform.localScale=Vector3.one*scale;
            model.transform.localPosition=Offset(bounds.min,bounds.max,scale);
            return root;
        }
    }
}
