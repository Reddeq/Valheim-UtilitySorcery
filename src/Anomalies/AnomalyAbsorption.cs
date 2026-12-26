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
        private readonly HiddenAnomalyRift rift;
        private readonly AnomalyRiftVisual spatialRift;
        private bool spatial;
        private float initialHiddenPressure;
        private int repairStage;
        private void HideRift(){rift.Hide();spatialRift.Hide();}
        private Color Tint(Color gold)=>AnomalyRiftVisual.Palette(gold,spatial);
        private readonly AnomalyPlayerEchoes echoes;
        private OdinAwakeningShockwave shockwave;
        private float waveTick, shockUntil, echoStrength, echoSplit;
        private readonly SorceryAudioRegistry audio;
        private readonly AudioSource riser, impact, departure, repairGlass;
        private ParticleSystem energy, debris;
        private Player owner;
        private string pendingRewardNotice;
        private Vector3 center;
        private float start, nextEmit, volume, impactTime, departureStarted, endAt;
        private double departureDsp;
        private bool struck, leaving, departed;
        internal bool Running {get;private set;}
        internal bool Spatial => spatial;
        internal bool PressureEnded => departed;
        private float RiserDuration => riser && riser.clip && volume>0f
            ? Mathf.Clamp(riser.clip.length/Mathf.Max(.01f,Mathf.Abs(riser.pitch)),.01f,ImpactAt)
            : ImpactAt;
        internal float RiserProgress => Running
            ? Mathf.Clamp01((Time.unscaledTime-start)/RiserDuration) : 1f;
        // The same departed flag is set at the actual second audible impact,
        // not at the first impact or when the longer reverb/dust tail ends.
        internal float ScreenPressure => Running
            ? (spatial?PressureAt(Time.unscaledTime-start,departed):HiddenFractures.Repair(Time.unscaledTime-start,ImpactAt,initialHiddenPressure)) : 0f;
        internal static float PressureAt(float age,bool departed)
        {
            if(departed)return 0f;
            float build=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/DepartureAt));
            float kick=age>=ImpactAt?Mathf.Clamp01(1f-(age-ImpactAt)/.35f):0f;
            return 1f+.48f*build+.16f*kick;
        }
        internal float MarkGlow
        {
            get
            {
                if(!Running || departed) return 1f;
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
        internal static float Drain(float age) => Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/ImpactAt));
        internal static bool RiftVisible(bool struck) => !struck;
        // The entire glitch is confined to the actual audible pre-impact
        // portion of departure, excluding the DSP scheduling lead and tail.
        internal static bool GlitchActive(bool leaving,bool departed,float played,float hit)
            => leaving && !departed && played>=0f && played<hit;
        internal static float GlitchSplit(float played,float hit)
            => Mathf.Lerp(.68f,1f,OdinRitual.DepartureProgress(played,hit));
        internal AnomalyAbsorption(Transform parent,ManualLogSource logger,HiddenAnomalyRift hiddenRift)
        {
            log=logger;
            root=new GameObject("Private anomaly absorption").transform;
            root.SetParent(parent,false);
            particles=new SorceryParticles(log);
            rift=hiddenRift;spatialRift=new AnomalyRiftVisual(root,log,true);
            echoes=new AnomalyPlayerEchoes(root,log);
            audio=new SorceryAudioRegistry(log);
            OdinRitual.RegisterCue(audio,"odin_riser");
            OdinRitual.RegisterCue(audio,"odin_impact");
            OdinRitual.RegisterCue(audio,"odin_departure");
            audio.Register("anomaly_glass_repair","ReddeqsUtilitySorcery.Assets.anomaly_glass.wav",pcm=>HiddenFractures.RepairSound(pcm.Samples,pcm.SampleRate,pcm.Channels));
            if(!audio.Resolve("odin_impact"))
                audio.RegisterGenerated("anomaly_impact_fallback",OdinRitual.AccentSamples(),24000);
            riser=Source("Anomaly riser","odin_riser");
            impact=Source("Anomaly impact",audio.Resolve("odin_impact")?"odin_impact":"anomaly_impact_fallback");
            departure=Source("Anomaly departure","odin_departure");
            repairGlass=Source("Hidden anomaly mending glass","anomaly_glass_repair");
        }
        private AudioSource Source(string name,string id)
        {
            var obj=new GameObject(name);obj.transform.SetParent(root,false);
            var source=obj.AddComponent<AudioSource>();source.playOnAwake=false;
            source.loop=false;source.clip=audio.Resolve(id);
            AnomalyDryAudio.Configure(source);
            return source;
        }
        private void Play(AudioSource source,float gain)
        {
            if(!source || !source.clip || volume<=0f) return;
            AnomalyDryAudio.Play(source,AnomalyDryAudio.CueVolume(volume,gain,AnomalyDryAudio.UserGain()),log);
        }
        internal void Begin(Player player,Vector3 point,float soundVolume,bool spatial=false,string rewardNotice=null,float hiddenPressure=1f)
        {
            Cancel();
            try
            {
                owner=player;pendingRewardNotice=rewardNotice;center=point;volume=soundVolume;this.spatial=spatial;initialHiddenPressure=Mathf.Clamp01(hiddenPressure);
                start=Time.unscaledTime;nextEmit=0f;
                struck=leaving=departed=false;Running=true;repairStage=HiddenFractures.Count+1;
                echoStrength=echoSplit=0f;shockUntil=0f;
                if(spatial)energy=particles.Create(root,"Anomaly energy to Mark");
                if(spatial)debris=particles.Create(root,"Anomaly departure fragments");
                if(energy){var main=energy.main;main.maxParticles=512;}
                if(debris){var main=debris.main;main.maxParticles=256;}
                // Fade the continuous hum against this same playback envelope.
                // Keep the original cue and final gain; begin quietly rather
                // than playing a full-gain riser over the still-audible hum.
                if(spatial && riser && riser.clip && volume>0f)
                {
                    AnomalyDryAudio.Play(riser,
                        AnomalyDryAudio.CueVolume(volume,1.35f,AnomalyDryAudio.UserGain())*AnomalyAudioMix.RiserGain(0f),log);
                }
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
                float userGain=AnomalyDryAudio.UserGain();
                if(!spatial && !struck)
                {
                    int stage=HiddenFractures.RepairStage(ScreenPressure);
                    if(stage>0 && stage<repairStage)
                    {
                        repairStage=stage;
                        repairGlass.pitch=1f+.045f*(HiddenFractures.Count-stage);
                        Play(repairGlass,.9f);
                    }
                }
                AnomalyDryAudio.EnsureDirect(riser);
                AnomalyDryAudio.EnsureDirect(impact);
                AnomalyDryAudio.EnsureDirect(departure);
                if(spatial && riser && riser.isPlaying)
                    riser.volume=AnomalyDryAudio.CueVolume(volume,1.35f,userGain)*AnomalyAudioMix.RiserGain(RiserProgress);
                if(impact && impact.isPlaying)
                    impact.volume=AnomalyDryAudio.CueVolume(volume,1.5f,userGain);
                if(leaving && departure)
                    departure.volume=AnomalyDryAudio.CueVolume(volume,1.15f,userGain);
                if(!struck && age>=ImpactAt)
                {
                    struck=true;Play(impact,1.5f);
                    // Hide the ritual rift in the same frame that starts the
                    // outward pressure front. The later departure cue still
                    // controls the player glitch, screen pressure and audio.
                    HideRift();
                    shockwave=new OdinAwakeningShockwave(particles,root,player.transform.position);
                    shockwave.Start(null);waveTick=now;shockUntil=now+3.1f;
                    var chest=Chest();
                    for(int i=0;spatial && i<48;i++)
                    {
                        var dir=particles.RandomDirection();
                        SorceryParticles.Emit(energy,chest,dir*particles.RandomFloat(.7f,2.4f),
                            Tint(new Color(1f,.92f,.68f,.9f)),particles.RandomFloat(.3f,.6f),particles.RandomFloat(.12f,.25f));
                    }
                }
                if(shockwave!=null)
                {
                    shockwave.Tick(Mathf.Max(0f,now-waveTick),null);waveTick=now;
                    if(now>=shockUntil){shockwave.Dispose();shockwave=null;}
                }
                if(!leaving && age>=DepartureAt)
                {
                    leaving=true;departureStarted=now;
                    impactTime=departure && departure.clip?OdinRitual.DepartureImpactTime(departure.clip.length,departure.pitch)
                        : OdinRitual.DepartureImpactOffset;
                    departureDsp=AudioSettings.dspTime;
                    if(departure && departure.clip && volume>0f)
                    {
                        departureDsp+=.06;
                        AnomalyDryAudio.PlayScheduled(departure,departureDsp,
                            AnomalyDryAudio.CueVolume(volume,1.15f,userGain),log);
                    }
                }
                float played=leaving?(departure && departure.clip && volume>0f
                    ?(float)(AudioSettings.dspTime-departureDsp):now-departureStarted):0f;
                if(leaving && !departed && (played>=impactTime || now-departureStarted>1.5f))
                {
                    departed=true;
                    ShowRewardNotice();
                    echoStrength=echoSplit=0f;
                    echoes.Hide();
                    // No spectral recovery or final inward particle shower.
                    // The departure hit cuts the player echoes, without
                    // restarting the pressure front from the first impact.
                    // Let its remaining dust and the audio tail finish.
                    if(energy)energy.Clear();
                    if(debris)debris.Clear();
                    endAt=Mathf.Max(shockUntil,now+Mathf.Max(.1f,departure && departure.clip
                        ?departure.clip.length/Mathf.Max(.01f,Mathf.Abs(departure.pitch))-Mathf.Max(0f,played):0f));
                }
                if(departed)
                {
                    if(now>=endAt)Cancel();
                    return;
                }
                bool glitch=GlitchActive(leaving,departed,played,impactTime);
                echoStrength=glitch?1f:0f;
                echoSplit=glitch?GlitchSplit(played,impactTime):0f;
                // Tick would reactivate the rift after Hide, so only update
                // it before the first impact, even while the ceremony continues.
                if(RiftVisible(struck))
                {
                    float distance=Vector3.Distance(player.transform.position,center);
                    if(spatial)spatialRift.Tick(center,distance,0f,Drain(age));
                    else rift.Tick(center,distance,Drain(age));
                }
                if(now<nextEmit)return;
                nextEmit=now+.045f;
                float strength=FlowStrength(age);
                if(spatial && strength>.01f)
                {
                    var chest=Chest();
                    int count=4+Mathf.RoundToInt(14f*strength);
                    for(int i=0;i<count;i++)
                    {
                        var offset=particles.RandomDirection()*particles.RandomFloat(.15f,.7f);
                        offset.y*=1.45f;
                        // Reuse Odin's arcing particle transfer, in anomaly gold.
                        OdinRitual.EmitFlow(particles,energy,center+offset,chest,
                            Tint(new Color(1f,.84f,.47f,.55f+.4f*strength)),.55f,.20f+.15f*strength);
                    }
                }

            }
            catch(Exception e){log.LogWarning("[AnomalyAbsorption] Presentation failed: "+e.Message);Cancel();}
        }
        // Capture the animated pose after the normal animation update.
        internal void LateTick(Player player)
        {
            if(Running && !departed && player && player==owner && !player.IsDead() && !player.IsTeleporting())
            {
                if(echoStrength>0f) echoes.Tick(player,echoStrength,echoSplit,spatial);
                else
                {
                    echoes.Hide();
                    if(Time.unscaledTime-start>=DepartureAt-.25f) echoes.Prepare(player);
                }
            }
            else echoes.Hide();
        }
        private void ShowRewardNotice()
        {
            // The grant is already saved. Consume only its presentation,
            // including when the visual sequence is interrupted.
            string message=pendingRewardNotice;pendingRewardNotice=null;
            if(!string.IsNullOrEmpty(message) && owner && owner==Player.m_localPlayer && MessageHud.instance)
                owner.Message(MessageHud.MessageType.Center,message);
        }
        internal void Cancel()
        {
            ShowRewardNotice();
            Running=false;owner=null;rift.Hide();spatialRift.Hide();echoes.Reset();
            shockwave?.Dispose();shockwave=null;
            echoStrength=echoSplit=0f;
            particles.Release(energy);particles.Release(debris);energy=debris=null;
            if(riser)riser.Stop();if(impact)impact.Stop();if(departure)departure.Stop();if(repairGlass)repairGlass.Stop();
        }
        public void Dispose(){Cancel();echoes.Dispose();spatialRift.Dispose();particles.Dispose();audio.Dispose();if(root)Object.Destroy(root.gameObject);}
    }
}
