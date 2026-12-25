using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // One local, terrain-following pressure front. It affects only particles
    // owned by the ceremony, never EnvMan, colliders, creatures or network state.
    internal sealed class OdinAwakeningShockwave : IDisposable
    {
        internal const float MaxRadius=15f, TravelTime=1.1f, RefillTime=2.2f;
        private const float DustStep=.04f;
        internal const int DustCapacity=1200;
        internal static float MistImpulse(float fraction)=>Mathf.Lerp(17f,6f,Mathf.Clamp01(fraction));
        private readonly SorceryParticles particles;
        private readonly Vector3 origin;
        private readonly ParticleSystem dust;
        private Material dustMaterial, originalMaterial;
        private Texture2D dustTexture;
        private ParticleSystemRenderer dustRenderer;
        private readonly ParticleSystem.Particle[] fogBuffer=new ParticleSystem.Particle[384];
        private readonly System.Collections.Generic.HashSet<uint> displaced=new System.Collections.Generic.HashSet<uint>();
        private readonly float phase;
        private readonly int terrainMask;
        private readonly bool inward;
        internal const float ImplosionTravelTime=.45f;
        private float Duration=>inward?ImplosionTravelTime:TravelTime;
        private float age, nextDust;
        private bool disposed;

        internal OdinAwakeningShockwave(SorceryParticles particles,Transform parent,Vector3 origin,bool inward=false)
        {
            this.inward=inward;
            this.particles=particles;
            this.origin=origin;
            phase=particles.RandomFloat(0f,Mathf.PI*2f);
            terrainMask=LayerMask.GetMask("terrain");
            dust=particles.Create(parent,"Private awakening ground pressure dust");
            if(dust)
            {
                var main=dust.main; main.maxParticles=DustCapacity;
                ConfigureDustMaterial();
            }
        }

        private void ConfigureDustMaterial()
        {
            dustRenderer=dust.GetComponent<ParticleSystemRenderer>();
            if(!dustRenderer || !dustRenderer.sharedMaterial) return;
            originalMaterial=dustRenderer.sharedMaterial;
            try
            {
                const int size=64;
                dustTexture=new Texture2D(size,size,TextureFormat.RGBA32,false);
                dustTexture.name="Private pressure cloud";
                dustTexture.wrapMode=TextureWrapMode.Clamp;
                dustTexture.filterMode=FilterMode.Bilinear;
                var pixels=new Color[size*size];
                for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    float u=(x+.5f)/size*2f-1f, v=(y+.5f)/size*2f-1f;
                    float radius=Mathf.Sqrt(u*u+v*v);
                    float noise=.58f*Mathf.PerlinNoise(u*2.7f+14f,v*2.7f+23f)
                        +.28f*Mathf.PerlinNoise(u*6.2f+35f,v*6.2f+12f)
                        +.14f*Mathf.PerlinNoise(u*13f+9f,v*13f+51f);
                    float edge=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.36f,.98f,radius+(noise-.5f)*.3f));
                    float alpha=edge*Mathf.Lerp(.54f,1f,noise);
                    pixels[y*size+x]=new Color(1f,1f,1f,alpha);
                }
                dustTexture.SetPixels(pixels); dustTexture.Apply(false,true);
                dustMaterial=new Material(originalMaterial) { name="Private awakening dust clouds",mainTexture=dustTexture };
                dustRenderer.sharedMaterial=dustMaterial;
            }
            catch(Exception)
            {
                // Optional texture must never interrupt the awakening grant.
                if(dustRenderer) dustRenderer.sharedMaterial=originalMaterial;
            }
        }

        internal static float FrontRadius(float time)
        {
            float t=Mathf.Clamp01(time/TravelTime);
            // Fast initial impulse followed by an increasingly weak front.
            return MaxRadius*t*(2f-t);
        }
        internal static float InwardFrontRadius(float time)
        {
            float t=Mathf.Clamp01(time/ImplosionTravelTime);
            return MaxRadius*(1f-t*t);
        }
        private float RadiusAt(float time)=>inward?InwardFrontRadius(time):FrontRadius(time);
        internal static bool Crossed(float distance,float previous,float current)
            => distance<=current && (distance>previous || previous==0f);
        internal static float RefillWeight(float time)
        {
            float t=Mathf.Clamp01((time-TravelTime)/RefillTime);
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
            // An implosion starts at the outside, not with an outward kick at the center.
            if(inward){EmitInwardDust(MaxRadius,0f,72);nextDust=DustStep;return;}
            // Small, immediate kick beneath the player on the impact frame.
            EmitDust(.55f,0f,44);
            EmitDust(1.45f,.04f,32);
            PushMist(mist,0f,FrontRadius(.065f));
        }

        internal void Tick(float dt,ParticleSystem mist)
        {
            if(disposed || dt<=0f) return;
            float previous=age;
            age+=dt;
            if(previous>=Duration) return;
            float current=Mathf.Min(age,Duration);
            if(!inward) PushMist(mist,FrontRadius(previous),FrontRadius(current));
            // Use fixed emission steps independent of frame rate. A low FPS
            // cannot spawn an unbounded number of particles in one frame.
            int steps=0;
            while(nextDust<=current && nextDust<Duration && steps++<4)
            {
                float t=nextDust/Duration;
                if(inward) EmitInwardDust(RadiusAt(nextDust),t,52);
                else EmitDust(FrontRadius(nextDust),t,34);
                nextDust+=DustStep;
            }
            // Never replay old rings after a hitch in the much shorter implosion.
            if(inward && nextDust<current) nextDust=current+DustStep;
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
                float force=MistImpulse(adjusted/MaxRadius);
                p.velocity=radial*force+Vector3.up*particles.RandomFloat(.8f,2.1f);
                // Billboards are several metres wide. Move their centre a
                // short distance immediately so they do not fill the wake.
                p.position+=radial*Mathf.Lerp(1.6f,.55f,Mathf.Clamp01(adjusted/MaxRadius));
                // The old fog is pushed outward and dissipates, not simply
                // deleted. The front can be seen as a moving bank of mist.
                Color tint=p.startColor; tint.a*=.52f; p.startColor=tint;
                p.startSize*=.82f;
                p.remainingLifetime=Mathf.Min(p.remainingLifetime,particles.RandomFloat(.5f,.95f));
                fogBuffer[i]=p; changed=true;
            }
            if(changed) mist.SetParticles(fogBuffer,count);
        }

        private void EmitInwardDust(float radius,float progress,int count)
        {
            if(!dust) return;
            float startAngle=particles.RandomFloat(0f,Mathf.PI*2f);
            for(int i=0;i<count;i++)
            {
                float angle=startAngle+(i+particles.RandomFloat(-.4f,.4f))*Mathf.PI*2f/count;
                var radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                float r=Mathf.Max(.12f,radius*Shape(angle)+particles.RandomFloat(-.45f,.45f));
                var sample=origin+radial*r;
                if(!Physics.Raycast(sample+Vector3.up*5f,Vector3.down,out var hit,12f,
                    terrainMask,QueryTriggerInteraction.Ignore)) continue;
                // Reuse the terrain dust material, but pull each puff toward the
                // frozen rift center. Lifetime ends at the center, never beyond it.
                var point=hit.point+hit.normal*particles.RandomFloat(.35f,.85f);
                float duration=Mathf.Max(.06f,ImplosionTravelTime*(1f-progress));
                float brightness=particles.RandomFloat(.60f,.84f);
                SorceryParticles.Emit(dust,point,(origin-point)/duration,
                    new Color(brightness,brightness*.91f,brightness*.78f,.85f),duration,
                    particles.RandomFloat(1.7f,3.2f)*Mathf.Lerp(1f,.3f,progress));
                if(i%2==0)
                {
                    point=hit.point+hit.normal*.2f;
                    SorceryParticles.Emit(dust,point,(origin-point)/duration,
                        new Color(.73f,.67f,.55f,.76f),duration,
                        particles.RandomFloat(.85f,1.8f)*Mathf.Lerp(1f,.3f,progress));
                }
            }
        }

        private void EmitDust(float radius,float progress,int count)
        {
            if(!dust) return;
            float force=1f-progress*.62f;
            float startAngle=particles.RandomFloat(0f,Mathf.PI*2f);
            for(int i=0;i<count;i++)
            {
                // Uneven patches, different heights and speeds, overlapping
                // puffs rather than evenly spaced glowing points.
                float angle=startAngle+(i+particles.RandomFloat(-.48f,.48f))*Mathf.PI*2f/count;
                if(particles.RandomFloat()<.06f+progress*.14f) continue;
                var radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                float r=Mathf.Max(.12f,radius*Shape(angle)+particles.RandomFloat(-.7f,.45f));
                var sample=origin+radial*r;
                if(!Physics.Raycast(sample+Vector3.up*5f,Vector3.down,out var hit,12f,
                    terrainMask,QueryTriggerInteraction.Ignore)) continue;
                var along=Vector3.ProjectOnPlane(radial,hit.normal).normalized;
                if(along.sqrMagnitude<.01f) along=radial;
                var tangent=Vector3.Cross(Vector3.up,radial);
                var velocity=along*particles.RandomFloat(5f,10f)*force
                    +tangent*particles.RandomFloat(-1.3f,1.3f)
                    +hit.normal*particles.RandomFloat(.9f,2.4f)*force;
                float brightness=particles.RandomFloat(.60f,.84f);
                var color=new Color(brightness,brightness*.91f,brightness*.78f,
                    particles.RandomFloat(.65f,.92f)*Mathf.Lerp(.65f,1f,force));
                // Large overlapping volumes rise above grass instead of
                // vanishing below it. A second lower layer follows the ground.
                SorceryParticles.Emit(dust,hit.point+hit.normal*particles.RandomFloat(.55f,1.05f),velocity,color,
                    particles.RandomFloat(1.05f,1.85f),particles.RandomFloat(2.3f,4.2f));
                if(i%2==0)
                    SorceryParticles.Emit(dust,hit.point+hit.normal*particles.RandomFloat(.15f,.45f),
                        along*particles.RandomFloat(7f,13f)*force+hit.normal*particles.RandomFloat(.25f,.85f),
                        new Color(.73f,.67f,.55f,.76f*force),particles.RandomFloat(.65f,1.1f),
                        particles.RandomFloat(1.2f,2.6f));
                if(progress<.6f && i%5==0)
                    SorceryParticles.Emit(dust,hit.point+hit.normal*.4f,
                        along*particles.RandomFloat(8f,14f)*force+hit.normal*particles.RandomFloat(1.7f,3.8f),
                        new Color(.76f,.72f,.62f,.72f*force),particles.RandomFloat(.28f,.6f),
                        particles.RandomFloat(.12f,.32f));
            }
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            if(dustRenderer && originalMaterial) dustRenderer.sharedMaterial=originalMaterial;
            particles.Release(dust);
            if(dustMaterial) UnityEngine.Object.Destroy(dustMaterial);
            if(dustTexture) UnityEngine.Object.Destroy(dustTexture);
            displaced.Clear();
        }
    }
}
