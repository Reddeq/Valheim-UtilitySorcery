using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Four measurements of one selected target, never a world-wide character history.
    public sealed class QuickThrowTargetMotion
    {
        private readonly Vector3[] positions=new Vector3[4];
        private readonly float[] times=new float[4];
        private int count;
        public Vector3 Velocity { get; private set; }
        public Vector3 Sample(Vector3 position,Vector3 nativeVelocity,float now)
        {
            if(!TelekinesisThrowMath.Finite(position)||!TelekinesisThrowMath.Finite(nativeVelocity)||!TelekinesisBalance.Finite(now)
                ||nativeVelocity.magnitude>60){count=0;Velocity=Vector3.zero;return Velocity;}
            // Keep four observations spaced by at least 40 ms (~0.12–0.16 s).
            // A launch queried in the same FixedUpdate reuses, rather than resets,
            // the filtered observation collected during preparation.
            if(count>0&&now>=times[count-1]&&now-times[count-1]<0.04f)return Velocity;
            if(count==0||now<times[count-1]||now-times[count-1]>0.25f)
            {count=1;positions[0]=position;times[0]=now;Velocity=nativeVelocity;return Velocity;}
            var measured=(position-positions[count-1])/(now-times[count-1]);
            if(measured.magnitude>60){count=0;Velocity=Vector3.zero;return Velocity;}
            if(Vector3.Dot(measured,Velocity)<-0.1f||measured.sqrMagnitude<0.04f&&Velocity.sqrMagnitude>1)
            {count=1;positions[0]=position;times[0]=now;Velocity=measured*0.5f;return Velocity;}
            while(count>0&&(now-times[0]>0.16f||count==4))
            {for(var i=1;i<count;i++){positions[i-1]=positions[i];times[i-1]=times[i];}count--;}
            Velocity=count>0?(position-positions[0])/(now-times[0])*0.75f+nativeVelocity*0.25f:nativeVelocity;
            positions[count]=position;times[count]=now;count++;return Velocity;
        }
    }
}
