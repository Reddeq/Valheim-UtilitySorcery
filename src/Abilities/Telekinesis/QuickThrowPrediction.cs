using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowPrediction
    {
        public static Vector3 Track(Vector3 origin,Vector3 velocity,Vector3 target,Vector3 targetVelocity,Vector3 gravity,float maximumTime)
        {
            return Solve(origin,velocity,0,0,target,targetVelocity,gravity,maximumTime,false,out _,out _);
        }
        public static Vector3 Aim(Vector3 origin,Vector3 velocity,float power,float limit,Vector3 target,Vector3 targetVelocity,
            Vector3 gravity,float maximumTime)
        {
            return Solve(origin,velocity,power,limit,target,targetVelocity,gravity,maximumTime,true,out _,out _);
        }
        public static Vector3 Solve(Vector3 origin,Vector3 velocity,float power,float limit,Vector3 target,Vector3 targetVelocity,
            Vector3 gravity,float maximumTime,bool launching,out float flightTime,out string reason)
        {
            flightTime=0;reason="PredictionUnavailable";
            var direct=target-origin;
            if(!TelekinesisThrowMath.Finite(direct)||direct.sqrMagnitude<0.001f||!TelekinesisThrowMath.Finite(targetVelocity)
                ||!TelekinesisThrowMath.Finite(gravity)||!TelekinesisThrowMath.Finite(velocity)
                ||!TelekinesisBalance.Finite(maximumTime)||maximumTime<=0)return target;
            var aim=target;var lastTime=0f;
            for(var i=0;i<4;i++)
            {
                var impulse=launching?TelekinesisThrowMath.ImpulseVelocity(velocity,aim-origin,power,limit):Vector3.zero;
                var speed=(velocity+impulse).magnitude;
                if(launching&&impulse.sqrMagnitude<0.001f||speed<0.1f||!TelekinesisBalance.Finite(speed))return target;
                var time=Vector3.Distance(origin,aim)/speed;
                if(!TelekinesisBalance.Finite(time))return target;
                if(time>maximumTime)
                {
                    // A bounded partial lead is still useful for a slow heavy body.
                    var shortened=Mathf.Min(time,maximumTime)*0.5f;
                    var partial=target+targetVelocity*shortened-gravity*(0.5f*shortened*shortened);
                    if(!TelekinesisThrowMath.Finite(partial)||Vector3.Dot(partial-origin,direct)<=0)return target;
                    flightTime=shortened;reason="PredictionShortened";return partial;
                }
                lastTime=time;
                aim=target+targetVelocity*time-gravity*(0.5f*time*time);
                if(!TelekinesisThrowMath.Finite(aim)||Vector3.Dot(aim-origin,direct)<=0)return target;
            }
            flightTime=lastTime;reason="PredictionFull";
            return aim;
        }
        public static float SteeringResponse(float response,float influence)=>TelekinesisBalance.Finite(response)&&response>0
            &&TelekinesisBalance.Finite(influence)&&influence>=0&&influence<=1?(float)Math.Pow(Math.Min(response,1),influence):0;
        public static float TurnAllowance(float rate,float dt,float remainingTime,float spent,float total)=>
            Math.Max(0,Math.Min(rate*Math.Max(0,Math.Min(dt,remainingTime)),total-spent));
        public static bool OcclusionExpired(float hidden,float grace)=>hidden>grace;
        public static bool InCone(Vector3 origin,Vector3 direction,Vector3 point,float angle,float range)
        {
            var delta=point-origin;
            return TelekinesisThrowMath.Finite(delta)&&TelekinesisThrowMath.Finite(direction)&&direction.sqrMagnitude>0.1f
                &&delta.sqrMagnitude>0.001f&&delta.magnitude<=range&&Vector3.Angle(direction,delta)<=angle;
        }
        public static Vector3 Correction(Vector3 velocity,Vector3 desired,float degrees,float limit)
        {
            if(!TelekinesisThrowMath.Finite(velocity)||!TelekinesisThrowMath.Finite(desired)||!TelekinesisBalance.Finite(degrees)
                ||!TelekinesisBalance.Finite(limit)||degrees<=0||limit<=0||velocity.sqrMagnitude<0.01f||desired.sqrMagnitude<0.01f)return Vector3.zero;
            var speed=velocity.magnitude;
            if(speed>limit*1.05f)return Vector3.zero;
            var from=velocity/speed;var to=desired.normalized;var dot=Mathf.Clamp(Vector3.Dot(from,to),-1,1);
            if(dot<=0)return Vector3.zero; // Never turn back toward a target already passed.
            var angle=Math.Min(Math.Acos(dot),degrees*Math.PI/180);
            var axis=Vector3.Cross(from,to);var rotated=from;
            if(axis.sqrMagnitude>0.0000001f)
            {axis=axis.normalized;rotated=from*(float)Math.Cos(angle)+Vector3.Cross(axis,from)*(float)Math.Sin(angle);}
            return rotated*Math.Min(speed,limit)-velocity;
        }
        public static bool PreparationOffset(Vector3 delta,float height)=>TelekinesisThrowMath.Finite(delta)
            &&Math.Abs(delta.x)<=0.2f&&Math.Abs(delta.z)<=0.2f&&delta.y>=-0.2f&&delta.y<=height+0.2f;
        public static bool PreparationTime(float elapsed,float duration)=>TelekinesisBalance.Finite(elapsed)&&elapsed>=0
            &&TelekinesisBalance.Finite(duration)&&duration>0&&elapsed<=duration+1.5f;
        public static bool Motion(Vector3 oldVelocity,Vector3 velocity,Vector3 gravity,float elapsed,float steeringSeconds,float turnRate,float limit)
        {
            if(!TelekinesisThrowMath.Finite(velocity)||!TelekinesisThrowMath.Finite(oldVelocity)||!TelekinesisThrowMath.Finite(gravity)
                ||!TelekinesisBalance.Finite(elapsed)||elapsed<=0)return false;
            if(velocity.magnitude>limit+gravity.magnitude*elapsed+2)return false;
            var ballistic=oldVelocity+gravity*elapsed;
            if(ballistic.sqrMagnitude<4||velocity.sqrMagnitude<4)return true;
            // A bounded tolerance covers native ZDO sampling/packet delay, not
            // a new client-reported acceleration or a resettable steering budget.
            return Vector3.Angle(ballistic,velocity)<=turnRate*Math.Max(0,steeringSeconds)+6;
        }
    }
}
