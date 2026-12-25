using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowNearMissGeometry
    {
        // Closest points of two finite segments, including parallel and degenerate capsules.
        public static float Gap(Vector3 from,Vector3 to,Vector3 a,Vector3 b,float sourceRadius,float targetRadius,
            out float fraction,out Vector3 sourcePoint,out Vector3 targetPoint)
        {
            fraction=0;sourcePoint=from;targetPoint=a;
            if(!TelekinesisThrowMath.Finite(from)||!TelekinesisThrowMath.Finite(to)||!TelekinesisThrowMath.Finite(a)||!TelekinesisThrowMath.Finite(b)
                ||!TelekinesisBalance.Finite(sourceRadius)||!TelekinesisBalance.Finite(targetRadius)||sourceRadius<0||targetRadius<0)return float.PositiveInfinity;
            var d=to-from;var e=b-a;var r=from-a;
            var dd=Vector3.Dot(d,d);var ee=Vector3.Dot(e,e);var de=Vector3.Dot(d,e);var dr=Vector3.Dot(d,r);var er=Vector3.Dot(e,r);
            float u;
            if(dd<0.000001f){fraction=0;u=ee>0?Mathf.Clamp01(er/ee):0;}
            else if(ee<0.000001f){u=0;fraction=Mathf.Clamp01(-dr/dd);}
            else
            {
                var denominator=dd*ee-de*de;
                fraction=denominator>0.000001f?Mathf.Clamp01((de*er-dr*ee)/denominator):0;
                u=(de*fraction+er)/ee;
                if(u<0){u=0;fraction=Mathf.Clamp01(-dr/dd);}
                else if(u>1){u=1;fraction=Mathf.Clamp01((de-dr)/dd);}
            }
            sourcePoint=from+d*fraction;targetPoint=a+e*u;
            return Mathf.Max(0,Vector3.Distance(sourcePoint,targetPoint)-sourceRadius-targetRadius);
        }
        public static bool Permitted(float gap,float tolerance,float cap,float radius,bool smallOnly,float smallRadius)=>
            TelekinesisBalance.Finite(gap)&&gap>=0&&gap<=Mathf.Min(tolerance,cap)&&gap<=0.35f
            &&(!smallOnly||radius<=smallRadius);
        public static float EntryFraction(Vector3 from,Vector3 to,Vector3 a,Vector3 b,float sourceRadius,float targetRadius,float tolerance,float closest)
        {
            var low=0f;var high=closest;
            if(Gap(from,from,a,b,sourceRadius,targetRadius,out _,out _,out _)<=tolerance)return 0;
            for(var i=0;i<16;i++)
            {
                var middle=(low+high)*0.5f;var p=from+(to-from)*middle;
                if(Gap(p,p,a,b,sourceRadius,targetRadius,out _,out _,out _)<=tolerance)high=middle;else low=middle;
            }
            return high;
        }
    }
    internal struct QuickThrowPathSample
    {
        internal Vector3 Source,Target,Velocity;
        internal Quaternion SourceRotation,TargetRotation;
        internal float Time;
        internal long TargetOwner;
        internal static QuickThrowPathSample Native(TelekinesisLease lease,float now)
        {
            var s=ZDOMan.instance.GetZDO(lease.Object);var t=ZDOMan.instance.GetZDO(lease.QuickTarget);
            return new QuickThrowPathSample{Source=s.GetPosition(),SourceRotation=s.GetRotation(),Target=t.GetPosition(),TargetRotation=t.GetRotation(),
                Velocity=s.GetVec3(ZDOVars.s_bodyVelHash,s.GetVec3(ZDOVars.s_velHash,Vector3.zero)),Time=now,TargetOwner=t.GetOwner()};
        }
    }
    internal static class QuickThrowNearMiss
    {
        private static readonly RaycastHit[] obstacles=new RaycastHit[64];
        internal static bool Enabled(TelekinesisLease lease)=>lease?.Quick==true&&lease.Combat.Assist&&lease.Combat.NearMiss&&lease.QuickTarget!=ZDOID.None;
        internal static bool Contact(TelekinesisTargetAdapter source,Character enemy,QuickThrowPathSample from,QuickThrowPathSample to,
            QuickThrowCombatSettings settings,Character attacker,out Vector3 point,out Vector3 normal,out Vector3 relative,out float gap,out string reason)
        {
            point=normal=relative=Vector3.zero;gap=float.PositiveInfinity;reason="GeometryUnavailable";
            var dt=to.Time-from.Time;
            if(dt<=0||dt>0.25f||!source.Body||source.Body.transform!=source.View.transform||!enemy||from.TargetOwner!=to.TargetOwner)return false;
            if(!(enemy.GetCollider() is CapsuleCollider capsule)||!capsule.enabled||capsule.isTrigger)return false;
            var scale=capsule.transform.lossyScale;scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
            var axis=capsule.direction==0?Vector3.right:capsule.direction==1?Vector3.up:Vector3.forward;
            var axial=capsule.direction==0?scale.x:capsule.direction==1?scale.y:scale.z;
            var radial=capsule.direction==0?Mathf.Max(scale.y,scale.z):capsule.direction==1?Mathf.Max(scale.x,scale.z):Mathf.Max(scale.x,scale.y);
            var radius=capsule.radius*radial;var half=Mathf.Max(0,capsule.height*axial*0.5f-radius);
            if(settings.SmallOnly&&radius>settings.SmallRadius){reason="TargetTooLarge";return false;}
            var root=QuickThrowCombatTargeting.View(enemy).transform;
            var localCenter=Quaternion.Inverse(root.rotation)*(capsule.transform.TransformPoint(capsule.center)-root.position);
            var localAxis=Quaternion.Inverse(root.rotation)*capsule.transform.TransformDirection(axis);
            var targetAxis=to.TargetRotation*localAxis;
            if(Vector3.Angle(from.TargetRotation*localAxis,targetAxis)>0.1f)return false;
            var targetCenter=to.Target+to.TargetRotation*localCenter;
            var chosenRadius=0f;var local=Vector3.zero;
            // An inscribed sphere is conservative for boxes/capsules. Unknown convex mesh
            // geometry is NOT approximated by its enclosing bounds for damage authorization.
            foreach(var shape in source.ShapeColliders)
            {
                if(!shape||!shape.enabled||shape.isTrigger||shape.attachedRigidbody!=source.Body)continue;
                var s=shape.transform.lossyScale;var minimum=Mathf.Min(Mathf.Abs(s.x),Mathf.Min(Mathf.Abs(s.y),Mathf.Abs(s.z)));
                Vector3 c;float r;
                if(shape is SphereCollider sphere){c=sphere.center;r=sphere.radius*minimum;}
                else if(shape is BoxCollider box){c=box.center;r=Mathf.Min(Mathf.Abs(s.x)*box.size.x,Mathf.Min(Mathf.Abs(s.y)*box.size.y,Mathf.Abs(s.z)*box.size.z))*0.5f;}
                else if(shape is CapsuleCollider cap){c=cap.center;r=Mathf.Min(cap.radius,cap.height*0.5f)*minimum;}
                else continue;
                var offset=Quaternion.Inverse(source.View.transform.rotation)*(shape.transform.TransformPoint(c)-source.View.transform.position);
                // Remove the chord error of an off-axis rotating insphere.
                r-=offset.magnitude*(1-Mathf.Cos(Quaternion.Angle(from.SourceRotation,to.SourceRotation)*Mathf.Deg2Rad*0.5f));
                if(r<=chosenRadius)continue;chosenRadius=r;local=offset;
            }
            if(chosenRadius<=0)return false;
            var begin=from.Source+from.SourceRotation*local;var end=to.Source+to.SourceRotation*local;
            var targetDelta=to.Target-from.Target;
            var relativeStart=begin+targetDelta; // Linear relative motion at the same completed time interval.
            gap=QuickThrowNearMissGeometry.Gap(relativeStart,end,targetCenter-targetAxis*half,targetCenter+targetAxis*half,chosenRadius,radius,
                out var fraction,out var spherePoint,out var axisPoint);
            point=axisPoint+(spherePoint-axisPoint).normalized*radius-targetDelta*(1-fraction);
            if(!QuickThrowNearMissGeometry.Permitted(gap,settings.Tolerance,settings.MaxTolerance,radius,settings.SmallOnly,settings.SmallRadius))
            {reason="OutsideNearMissTolerance";return false;}
            fraction=QuickThrowNearMissGeometry.EntryFraction(relativeStart,end,targetCenter-targetAxis*half,targetCenter+targetAxis*half,
                chosenRadius,radius,Mathf.Min(settings.Tolerance,settings.MaxTolerance),fraction);
            spherePoint=relativeStart+(end-relativeStart)*fraction;
            QuickThrowNearMissGeometry.Gap(spherePoint,spherePoint,targetCenter-targetAxis*half,targetCenter+targetAxis*half,chosenRadius,radius,
                out _,out _,out axisPoint);
            var velocity=(end-begin)/dt;var targetVelocity=targetDelta/dt;
            if(Vector3.Dot(velocity,targetCenter-targetDelta-begin)<=0){reason="TargetPassed";return false;}
            var offsetAtContact=targetDelta*(1-fraction);
            normal=(spherePoint-axisPoint).normalized;if(normal.sqrMagnitude<0.5f)normal=-velocity.normalized;
            point=axisPoint+normal*radius-offsetAtContact;relative=velocity-targetVelocity;
            // Do not use tangential velocity as extra impact energy. Existing normal-speed
            // damage formula consumes the actual relative velocity and separation normal.
            var contactSource=begin+(end-begin)*fraction;
            if(!Clear(begin,contactSource,source,enemy,attacker,local.magnitude)||!QuickThrowCombatTargeting.Visible(spherePoint-offsetAtContact,point,attacker,enemy,source.Body))
            {reason="EnvironmentImpact";return false;}
            reason="NearMiss";return true;
        }
        private static bool Clear(Vector3 from,Vector3 to,TelekinesisTargetAdapter source,Character enemy,Character attacker,float centerOffset)
        {
            var delta=to-from;if(delta.sqrMagnitude<0.000001f)return false;
            // Enclose the entire real object for obstruction checks; over-rejection is
            // preferable to inventing a hit through a wall with an inscribed damage shape.
            var radius=0.03f;
            foreach(var c in source.ShapeColliders)if(c&&c.enabled&&!c.isTrigger&&c.attachedRigidbody==source.Body)
                radius=Mathf.Max(radius,c.bounds.extents.magnitude+Vector3.Distance(c.bounds.center,source.Body.position));
            radius+=centerOffset;
            var count=Physics.SphereCastNonAlloc(from,radius,delta.normalized,obstacles,delta.magnitude,Physics.DefaultRaycastLayers&~LayerMask.GetMask("Water"),QueryTriggerInteraction.Ignore);
            if(count==obstacles.Length)return false;
            for(var i=0;i<count;i++)
            {
                var hit=obstacles[i];if(!hit.collider)continue;
                if(hit.rigidbody==source.Body)continue;
                var character=hit.collider.GetComponentInParent<Character>();
                if(character&&(character==enemy||character==attacker))continue;
                return false;
            }
            return true;
        }
    }
}
