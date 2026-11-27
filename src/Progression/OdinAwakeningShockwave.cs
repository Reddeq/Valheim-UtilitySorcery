using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // One local, terrain-following pressure front. It affects only particles
    // owned by the ceremony, never EnvMan, colliders, creatures or network state.
    internal sealed class OdinAwakeningShockwave : IDisposable
    {
        internal const float MaxRadius=13f, TravelTime=.95f;
        private const float DustStep=.045f;
        private readonly SorceryParticles particles;
        private readonly Vector3 origin;
        private readonly ParticleSystem dust;
        private readonly ParticleSystem.Particle[] fogBuffer=new ParticleSystem.Particle[384];
        private readonly System.Collections.Generic.HashSet<uint> displaced=new System.Collections.Generic.HashSet<uint>();
        private readonly float phase;
        private readonly int terrainMask;
        private float age, nextDust;
        private bool disposed;

        internal OdinAwakeningShockwave(SorceryParticles particles,Transform parent,Vector3 origin)
        {
            this.particles=particles;
            this.origin=origin;
            phase=particles.RandomFloat(0f,Mathf.PI*2f);
            terrainMask=LayerMask.GetMask("terrain");
            dust=particles.Create(parent,"Private awakening ground pressure dust");
            if(dust) { var main=dust.main; main.maxParticles=512; }
        }

        internal static float FrontRadius(float time)
        {
            float t=Mathf.Clamp01(time/TravelTime);
            // Fast initial impulse followed by an increasingly weak front.
            return MaxRadius*t*(2f-t);
        }
        internal static bool Crossed(float distance,float previous,float current)
            => distance<=current && (distance>previous || previous==0f);
        internal static float RefillWeight(float time)
        {
            float t=Mathf.Clamp01((time-TravelTime)/1.8f);
            return t*t*(3f-2f*t);
        }
        private float Shape(float angle)
            => 1f+.12f*Mathf.Sin(angle*3f+phase)+.075f*Mathf.Cos(angle*7f-phase*.7f);

        private float ShapedDistance(Vector3 point)
        {
            var delta=point-origin; delta.y=0f;
            return delta.magnitude/Shape(Mathf.Atan2(delta.z,delta.x));
        }

        internal float MistRefill(Vector3 point)
        {
            float radius=FrontRadius(age);
            // Soft edge avoids outlining the cleared area with a new hard ring.
            float inside=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((ShapedDistance(point)-radius+.8f)/1.6f));
            return Mathf.Lerp(1f,RefillWeight(age),inside);
        }

        internal void Start(ParticleSystem mist)
        {
            // Small, immediate kick beneath the player on the impact frame.
            EmitDust(.35f,0f,18);
            PushMist(mist,0f,FrontRadius(.025f));
        }

        internal void Tick(float dt,ParticleSystem mist)
        {
            if(disposed || dt<=0f) return;
            float previous=age;
            age+=dt;
            if(previous>=TravelTime) return;
            float current=Mathf.Min(age,TravelTime);
            PushMist(mist,FrontRadius(previous),FrontRadius(current));
            // Use fixed emission steps independent of frame rate. A low FPS
            // cannot spawn an unbounded number of particles in one frame.
            int steps=0;
            while(nextDust<=current && nextDust<TravelTime && steps++<4)
            {
                float t=nextDust/TravelTime;
                EmitDust(FrontRadius(nextDust),t,18);
                nextDust+=DustStep;
            }
        }

        private void PushMist(ParticleSystem mist,float previous,float current)
        {
            if(!mist) return;
            int count=mist.GetParticles(fogBuffer);
            bool changed=false;
            for(int i=0;i<count;i++)
            {
                var p=fogBuffer[i];
                var radial=p.position-origin; radial.y=0f;
                float distance=radial.magnitude;
                float adjusted=ShapedDistance(p.position);
                if(!Crossed(adjusted,previous,current) || !displaced.Add(p.randomSeed)) continue;
                if(distance<.01f)
                {
                    float angle=particles.RandomFloat(0f,Mathf.PI*2f);
                    radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                }
                else radial/=distance;
                float force=Mathf.Lerp(9f,2.4f,Mathf.Clamp01(adjusted/MaxRadius));
                p.velocity=radial*force+Vector3.up*particles.RandomFloat(.45f,1.3f);
                // The old fog is pushed outward and dissipates, not simply
                // deleted. The front can be seen as a moving bank of mist.
                Color tint=p.startColor; tint.a*=.78f; p.startColor=tint;
                p.remainingLifetime=Mathf.Min(p.remainingLifetime,particles.RandomFloat(.75f,1.35f));
                fogBuffer[i]=p; changed=true;
            }
            if(changed) mist.SetParticles(fogBuffer,count);
        }

        private void EmitDust(float radius,float progress,int count)
        {
            if(!dust) return;
            float force=1f-progress*.78f;
            float startAngle=particles.RandomFloat(0f,Mathf.PI*2f);
            for(int i=0;i<count;i++)
            {
                // Uneven patches, different heights and speeds, overlapping
                // puffs rather than evenly spaced glowing points.
                float angle=startAngle+(i+particles.RandomFloat(-.48f,.48f))*Mathf.PI*2f/count;
                if(particles.RandomFloat()<.12f+progress*.18f) continue;
                var radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                float r=Mathf.Max(.12f,radius*Shape(angle)+particles.RandomFloat(-.7f,.45f));
                var sample=origin+radial*r;
                if(!Physics.Raycast(sample+Vector3.up*5f,Vector3.down,out var hit,12f,
                    terrainMask,QueryTriggerInteraction.Ignore)) continue;
                var along=Vector3.ProjectOnPlane(radial,hit.normal).normalized;
                if(along.sqrMagnitude<.01f) along=radial;
                var tangent=Vector3.Cross(Vector3.up,radial);
                var velocity=along*particles.RandomFloat(2.2f,5.5f)*force
                    +tangent*particles.RandomFloat(-.6f,.6f)
                    +hit.normal*particles.RandomFloat(.3f,1.15f)*force;
                float brightness=particles.RandomFloat(.31f,.48f);
                var color=new Color(brightness,brightness*.91f,brightness*.76f,
                    particles.RandomFloat(.25f,.48f)*Mathf.Lerp(.48f,1f,force));
                SorceryParticles.Emit(dust,hit.point+hit.normal*particles.RandomFloat(.08f,.3f),velocity,color,
                    particles.RandomFloat(.65f,1.4f),particles.RandomFloat(.75f,2.3f));
                if(progress<.7f && i%4==0)
                    SorceryParticles.Emit(dust,hit.point+hit.normal*.15f,
                        along*particles.RandomFloat(3f,6f)*force+hit.normal*particles.RandomFloat(.8f,1.7f),
                        new Color(.51f,.46f,.37f,.55f*force),particles.RandomFloat(.22f,.48f),
                        particles.RandomFloat(.07f,.22f));
            }
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            particles.Release(dust);
            displaced.Clear();
        }
    }
}
