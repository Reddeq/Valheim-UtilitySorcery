using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private, detached expiry presentation. It owns no ticket, reward or collider.
    internal sealed class AnomalyCollapse : IDisposable
    {
        internal const float ExpandTime=.25f, HoldTime=.15f, PeakScale=1.8f;
        internal const float ImpactAt=ExpandTime+HoldTime;
        internal const float ImpactPcmGain=2.5f, ImpactPlaybackGain=1.75f;
        internal const float EndAt=ImpactAt+OdinAwakeningShockwave.ImplosionTravelTime;
        private readonly Transform root;
        private readonly SorceryParticles particles;
        private readonly ManualLogSource log;
        private readonly AnomalyRiftVisual rift;
        private readonly SorceryAudioRegistry audio;
        private readonly AudioSource impact;
        private OdinAwakeningShockwave wave;
        private Vector3 center;
        private float start,initialScale,volume,lastWave;
        private bool running,struck;

        // Closed-form phase integral: increasing frequency without phase jumps or FPS dependence.
        private static double Progress(float remaining)
            => Math.Max(0d,Math.Min(1d,1d-remaining/SpatialAnomalyLink.Lifetime));
        internal static float PulseFrequency(float remaining)
        {
            double x=Progress(remaining);
            return (float)(.25+.15*x+.4*Math.Pow(x,10));
        }
        internal static float PulseAmplitude(float remaining)
        {
            double x=Progress(remaining);
            return (float)(.04+.04*x+.27*Math.Pow(x,8));
        }
        internal static float PulseScale(float remaining)
        {
            double x=Progress(remaining), cycles=SpatialAnomalyLink.Lifetime*(.25*x+.075*x*x+.4/11*Math.Pow(x,11));
            return 1f+PulseAmplitude(remaining)*(float)Math.Sin(2*Math.PI*cycles);
        }
        internal static float ScaleAt(float age,float initial)
        {
            if(age<ExpandTime)
            {
                float t=Mathf.Clamp01(age/ExpandTime);
                return Mathf.Lerp(initial,PeakScale,t*t*(3f-2f*t));
            }
            if(age<ImpactAt)return PeakScale;
            float u=Mathf.Clamp01((age-ImpactAt)/(EndAt-ImpactAt));
            return PeakScale*(1f-u*u);
        }
        // Reverse PCM frames (not individual interleaved channel samples).
        // Use the impact's original onset and early decay, so the reversed
        // swell reaches its abrupt end within the short collapse animation.
        internal static float[] ReverseImpact(float[] samples,int channels,int sampleRate)
        {
            int frames=Math.Min(samples.Length/channels,Math.Max(1,(int)Math.Round(EndAt*sampleRate)));
            var result=new float[frames*channels];
            int fadeIn=Math.Max(1,(int)(sampleRate*.075f)),fadeOut=Math.Max(1,(int)(sampleRate*.008f));
            for(int i=0;i<frames;i++)
            {
                float gain=Math.Min(1f,Math.Min(i/(float)fadeIn,(frames-1-i)/(float)fadeOut));
                for(int c=0;c<channels;c++) result[i*channels+c]=samples[(frames-1-i)*channels+c]*gain;
            }
            return result;
        }
        internal AnomalyCollapse(Transform parent,SorceryParticles particles,ManualLogSource log)
        {
            this.particles=particles;this.log=log;
            root=new GameObject("Private spatial anomaly implosion").transform;
            root.SetParent(parent,false);
            rift=new AnomalyRiftVisual(root,log,true);
            audio=new SorceryAudioRegistry(log);
            audio.Register("anomaly_implosion","ReddeqsUtilitySorcery.Assets.odin_impact.wav",
                pcm=>ReverseImpact(OdinRitual.BoostCue(pcm.Samples,ImpactPcmGain),pcm.Channels,pcm.SampleRate));
            if(!audio.Resolve("anomaly_implosion"))
                audio.RegisterGenerated("anomaly_implosion_fallback",ReverseImpact(OdinRitual.BoostCue(OdinRitual.AccentSamples(),2f),1,24000),24000);
            impact=root.gameObject.AddComponent<AudioSource>();
            impact.playOnAwake=false;impact.loop=false;
            var clip=audio.Resolve("anomaly_implosion");
            impact.clip=clip?clip:audio.Resolve("anomaly_implosion_fallback");
            AnomalyDryAudio.Configure(impact);
        }
        internal void Begin(Vector3 point,float scale,float soundVolume)
        {
            Cancel();
            center=point;initialScale=scale;volume=soundVolume;
            start=Time.unscaledTime;running=true;
            // Start the reversed swell at expansion; it ends as the rift vanishes.
            if(volume>0f) AnomalyDryAudio.Play(impact,AnomalyDryAudio.CueVolume(volume,ImpactPlaybackGain,AnomalyDryAudio.UserGain()),log);
        }
        internal void Tick(Vector3 player)
        {
            if(!running)return;
            try
            {
                float now=Time.unscaledTime,age=now-start;
                if(age<EndAt)
                {
                    // Freeze the internal procedural animation at maximum expansion.
                    float visualTime=Mathf.Min(now,start+ExpandTime);
                    rift.Tick(center,Vector3.Distance(player,center),1f,0f,ScaleAt(age,initialScale),visualTime);
                }
                else rift.Hide();
                if(!struck && age>=ImpactAt)
                {
                    struck=true;
                    wave=new OdinAwakeningShockwave(particles,root,center,true);
                    wave.Start(null);lastWave=now;
                }
                if(wave!=null)
                {
                    wave.Tick(Mathf.Max(0f,now-lastWave),null);lastWave=now;
                }
                if(impact && impact.isPlaying)
                {
                    AnomalyDryAudio.EnsureDirect(impact);
                    impact.volume=AnomalyDryAudio.CueVolume(volume,ImpactPlaybackGain,AnomalyDryAudio.UserGain());
                }
                if(age>=EndAt+.35f && wave!=null){wave.Dispose();wave=null;}
                if(age>=EndAt+.35f && (!impact || !impact.isPlaying))Cancel();
            }
            catch(Exception e){log?.LogWarning("[AnomalyCollapse] Presentation failed: "+e.Message);Cancel();}
        }
        internal void Cancel()
        {
            running=struck=false;rift.Hide();
            wave?.Dispose();wave=null;
            if(impact)impact.Stop();
        }
        public void Dispose()
        {
            Cancel();rift.Dispose();audio.Dispose();
            if(root)Object.Destroy(root.gameObject);
        }
    }
}
