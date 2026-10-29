using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class RecallReturnPath
    {
        public static float Height(float distance)=>Mathf.Clamp(distance*0.03f,0.1f,0.4f);
        public static float Width(float distance)=>Mathf.Clamp(distance*0.25f,1.2f,3f);
        public static Vector3 BendDirection(Vector3 origin,Vector3 hand,Vector3 right)
        {
            var direction=(hand-origin).normalized;
            var bend=right-direction*Vector3.Dot(right,direction);
            if(bend.sqrMagnitude<0.01f)bend=Vector3.Cross(Vector3.up,direction);
            return bend.sqrMagnitude>0.001f?bend.normalized:right;
        }
        public static Vector3 Point(Vector3 origin,Vector3 hand,Vector3 right,float progress,float height,float width=-1)
        {
            var t=Mathf.Clamp01(progress);
            // Both offsets vanish at the endpoints; the moving hand remains the
            // endpoint rather than a position captured when the weapon landed.
            if(width<0)width=Width(Vector3.Distance(origin,hand));
            return origin+(hand-origin)*t+(Vector3.up*height+right*width)*(4*t*(1-t));
        }
        public static float Measure(Vector3 origin,Vector3 hand,Vector3 right,float height,float width,float[] lengths)
        {
            var previous=origin;lengths[0]=0;
            for(var i=1;i<lengths.Length;i++)
            {
                var point=Point(origin,hand,right,(float)i/(lengths.Length-1),height,width);
                lengths[i]=lengths[i-1]+Vector3.Distance(previous,point);previous=point;
            }
            return lengths[lengths.Length-1];
        }
        public static float Parameter(float distanceFraction,float[] lengths)
        {
            var distance=Mathf.Clamp01(distanceFraction)*lengths[lengths.Length-1];
            for(var i=1;i<lengths.Length;i++)
                if(distance<=lengths[i])
                {
                    var segment=lengths[i]-lengths[i-1];
                    return (i-1+(segment>0?(distance-lengths[i-1])/segment:0))/(lengths.Length-1);
                }
            return 1;
        }
        public static bool CanEquip(bool recovered,bool localAlive,bool containsOriginal,bool rightFree,bool leftCompatible,bool rightHandWeapon)=>
            recovered&&localAlive&&containsOriginal&&rightFree&&leftCompatible&&rightHandWeapon;
    }
}
