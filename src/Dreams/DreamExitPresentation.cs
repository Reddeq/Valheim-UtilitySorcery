using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Only private geometry is changed. Native marker scale/pivot is not a suitable
    // interaction footprint for the narrowest selected crypt rooms.
    internal static class DreamExitPresentation
    {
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
