using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // A confirmed reward triggers a local cinematic, never another grant.
    // No choir, global atmosphere, movement lock, network actors or camera edits.
    internal sealed class AnomalyAbsorption : IDisposable
    {
        internal const float ImpactAt=2.8f, DepartureAt=3.65f;
        private readonly Transform root;
        private readonly ManualLogSource log;
        private readonly SorceryParticles particles;
        private readonly AnomalyRiftVisual rift;
        private readonly SorceryAudioRegistry audio;
        private readonly AudioSource riser, impact, departure;
        private ParticleSystem energy, debris;
        private Player owner;
        private Vector3 center;
        private float start, nextEmit, volume, impactTime, departureStarted, endAt;
        private double departureDsp;
        private bool struck, leaving, departed;
        internal bool Running {get;private set;}
        internal float MarkGlow
        {
            get
            {
                if(!Running) return 1f;
                float age=Time.unscaledTime-start;
                float flash=age>=ImpactAt?Mathf.Clamp01(1f-(age-ImpactAt)/1.1f):0f;
                return 1f+1.7f*FlowStrength(age)+2.6f*flash*flash;
            }
        }
        internal static float FlowStrength(float age)
        {
            float rise=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/.9f));
            float fade=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((age-2.15f)/(ImpactAt-2.15f)));
            return rise*fade;
        }
        internal static float Drain(float age) => Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/DepartureAt));
        internal AnomalyAbsorption(Transform parent,ManualLogSource logger)
        {
            log=logger;
            root=new GameObject("Private anomaly absorption").transform;
            root.SetParent(parent,false);
            particles=new SorceryParticles(log);
            rift=new AnomalyRiftVisual(root,log);
            audio=new SorceryAudioRegistry(log);
            OdinRitual.RegisterCue(audio,"odin_riser");
            OdinRitual.RegisterCue(audio,"odin_impact");
            OdinRitual.RegisterCue(audio,"odin_departure");
            if(!audio.Resolve("odin_impact"))
                audio.RegisterGenerated("anomaly_impact_fallback",OdinRitual.AccentSamples(),24000);
            riser=Source("Anomaly riser","odin_riser");
            impact=Source("Anomaly impact",audio.Resolve("odin_impact")?"odin_impact":"anomaly_impact_fallback");
            departure=Source("Anomaly departure","odin_departure");
        }
        private AudioSource Source(string name,string id)
        {
            var obj=new GameObject(name);obj.transform.SetParent(root,false);
            var source=obj.AddComponent<AudioSource>();source.playOnAwake=false;
            source.loop=false;source.spatialBlend=0f;source.bypassReverbZones=true;
            source.dopplerLevel=0f;source.clip=audio.Resolve(id);
            return source;
        }
        private void Play(AudioSource source,float gain)
        {
            if(!source || !source.clip || volume<=0f) return;
            if(AudioMan.instance) source.outputAudioMixerGroup=AudioMan.instance.m_guiMixer;
            source.volume=Mathf.Clamp01(volume*gain);source.Play();
        }
        internal void Begin(Player player,Vector3 point,float soundVolume)
        {
            Cancel();
            try
            {
                owner=player;center=point;volume=soundVolume;
                start=Time.unscaledTime;nextEmit=0f;
                struck=leaving=departed=false;Running=true;
                energy=particles.Create(root,"Anomaly energy to Mark");
                debris=particles.Create(root,"Anomaly departure fragments");
                if(energy){var main=energy.main;main.maxParticles=512;}
                if(debris){var main=debris.main;main.maxParticles=256;}
                Play(riser,1.35f);
                Tick(player);
            }
            catch(Exception e){log.LogWarning("[AnomalyAbsorption] Presentation start failed: "+e.Message);Cancel();}
        }
        private Vector3 Chest()
        {
            var mark=owner.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            return mark?mark.position:owner.transform.position+Vector3.up*1.25f+owner.transform.forward*.2f;
        }
        internal void Tick(Player player)
        {
            if(!Running)return;
            if(!player || player!=owner || player.IsDead() || player.IsTeleporting()
                || player.InCutscene() || OdinCircleSelection.Distance(player.transform.position,center)>10f
                || OdinAwakeningEncounter.IsEncounterActive)
            {Cancel();return;}
            try
            {
                float now=Time.unscaledTime,age=now-start;
                if(!struck && age>=ImpactAt)
                {
                    struck=true;Play(impact,1.5f);
                    var chest=Chest();
                    for(int i=0;i<48;i++)
                    {
                        var dir=particles.RandomDirection();
                        SorceryParticles.Emit(energy,chest,dir*particles.RandomFloat(.7f,2.4f),
                            new Color(1f,.92f,.68f,.9f),particles.RandomFloat(.3f,.6f),particles.RandomFloat(.12f,.25f));
                    }
                }
                if(!leaving && age>=DepartureAt)
                {
                    leaving=true;departureStarted=now;
                    impactTime=departure && departure.clip?OdinRitual.DepartureImpactTime(departure.clip.length,departure.pitch)
                        : OdinRitual.DepartureImpactOffset;
                    departureDsp=AudioSettings.dspTime;
                    if(departure && departure.clip && volume>0f)
                    {
                        if(AudioMan.instance) departure.outputAudioMixerGroup=AudioMan.instance.m_guiMixer;
                        departure.volume=Mathf.Clamp01(volume*1.15f);
                        departureDsp+=.06;departure.PlayScheduled(departureDsp);
                    }
                }
                float played=leaving?(departure && departure.clip && volume>0f
                    ?(float)(AudioSettings.dspTime-departureDsp):now-departureStarted):0f;
                if(leaving && !departed && (played>=impactTime || now-departureStarted>1.5f))
                {
                    departed=true;rift.Hide();
                    // A final shower of tearing fragments converges on the
                    // Mark as the entire spatial tear disappears on the hit.
                    var chest=Chest();
                    for(int i=0;i<108;i++)
                    {
                        var offset=particles.RandomDirection()*particles.RandomFloat(.12f,.8f);
                        offset.y*=1.35f;
                        float life=particles.RandomFloat(.35f,.7f);
                        SorceryParticles.Emit(debris,center+offset,(chest-center-offset)/life,
                            i%3==0?new Color(.97f,.97f,.84f,1f):new Color(1f,.67f,.24f,.9f),
                            life,particles.RandomFloat(.10f,.25f));
                    }
                    // Keep the reverberation tail after the hard visual cut.
                    endAt=now+Mathf.Max(.85f,departure && departure.clip
                        ?departure.clip.length/Mathf.Max(.01f,Mathf.Abs(departure.pitch))-Mathf.Max(0f,played):0f);
                }
                if(departed)
                {if(now>=endAt)Cancel();return;}
                float instability=leaving?Mathf.Lerp(.48f,1f,OdinRitual.DepartureProgress(played,impactTime))
                    :Mathf.SmoothStep(0f,.48f,Mathf.Clamp01((age-1.6f)/(DepartureAt-1.6f)));
                rift.Tick(center,Vector3.Distance(player.transform.position,center),instability,Drain(age));
                if(now<nextEmit)return;
                nextEmit=now+.045f;
                float strength=FlowStrength(age);
                if(strength>.01f)
                {
                    var chest=Chest();
                    int count=4+Mathf.RoundToInt(14f*strength);
                    for(int i=0;i<count;i++)
                    {
                        var offset=particles.RandomDirection()*particles.RandomFloat(.15f,.7f);
                        offset.y*=1.45f;
                        // Reuse Odin's arcing particle transfer, in anomaly gold.
                        OdinRitual.EmitFlow(particles,energy,center+offset,chest,
                            new Color(1f,.84f,.47f,.55f+.4f*strength),.55f,.20f+.15f*strength);
                    }
                }
                if(instability>.1f)
                    for(int i=0;i<4;i++)
                    {
                        var dir=particles.RandomDirection();
                        SorceryParticles.Emit(debris,center+dir*particles.RandomFloat(.25f,.85f),
                            dir*particles.RandomFloat(.3f,1.1f)+Vector3.up*.25f,
                            i%2==0?new Color(.19f,.14f,.10f,.8f):new Color(1f,.78f,.36f,.85f),
                            .55f,particles.RandomFloat(.10f,.23f));
                    }
            }
            catch(Exception e){log.LogWarning("[AnomalyAbsorption] Presentation failed: "+e.Message);Cancel();}
        }
        internal void Cancel()
        {
            Running=false;owner=null;rift.Hide();
            particles.Release(energy);particles.Release(debris);energy=debris=null;
            if(riser)riser.Stop();if(impact)impact.Stop();if(departure)departure.Stop();
        }
        public void Dispose(){Cancel();rift.Dispose();particles.Dispose();audio.Dispose();if(root)Object.Destroy(root.gameObject);}
    }
}
