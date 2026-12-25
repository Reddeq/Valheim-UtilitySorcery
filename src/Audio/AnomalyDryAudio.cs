using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    // Do not assume the native GUI group is independent of world SFX:
    // mixer hierarchy, snapshots and other mods can attenuate that group.
    // These private local sources bypass the game mixer entirely while
    // retaining listener/master volume and the user's exposed GUI gain.
    internal static class AnomalyDryAudio
    {
        internal static void Configure(AudioSource source)
        {
            source.outputAudioMixerGroup=null;
            source.spatialBlend=0f;
            source.dopplerLevel=0f;
            source.priority=16;
            source.bypassEffects=true;
            source.bypassListenerEffects=true;
            source.bypassReverbZones=true;
            source.reverbZoneMix=0f;
            source.ignoreListenerVolume=false;
            source.ignoreListenerPause=false;
        }

        // NotSoLoud and similar compatibility mods patch Play/PlayScheduled
        // and can assign the SFX group inside the call itself. Configuring
        // the source at construction time is therefore insufficient.
        // Our private cinematic bus has explicit user gain and must remain
        // separate from the SFX parameter that we temporarily attenuate.
        internal static void Play(AudioSource source,float gain,ManualLogSource log)
        {
            if(!source || !source.clip)return;
            EnsureDirect(source);
            source.volume=Mathf.Clamp01(gain);
            source.Play();
            CompletePlayback(source,gain,log);
        }

        internal static void PlayScheduled(AudioSource source,double dspTime,float gain,ManualLogSource log)
        {
            if(!source || !source.clip)return;
            EnsureDirect(source);
            source.volume=Mathf.Clamp01(gain);
            source.PlayScheduled(dspTime);
            CompletePlayback(source,gain,log);
        }

        private static void CompletePlayback(AudioSource source,float gain,ManualLogSource log)
        {
            string assigned=source.outputAudioMixerGroup?source.outputAudioMixerGroup.name:"direct";
            float observed=source.volume;
            // Do this AFTER all Play prefixes/postfixes, including a third
            // party's rerouting or cap. Only our four dedicated AudioSources
            // use these wrappers; never change other mods' patches or sounds.
            EnsureDirect(source);
            source.volume=Mathf.Clamp01(gain);
            var audio=AudioMan.instance;
            float sfx=float.NaN,gui=float.NaN;
            if(audio && audio.m_masterMixer)
            {
                if(!audio.m_masterMixer.GetFloat("SfxVol",out sfx))sfx=float.NaN;
                if(!audio.m_masterMixer.GetFloat("GuiVol",out gui))gui=float.NaN;
            }
            log?.LogInfo("[AnomalyAudio] "+source.clip.name+"; Play route="+assigned
                +"; Play gain="+observed.ToString("F3")+"; final route="
                +(source.outputAudioMixerGroup?source.outputAudioMixerGroup.name:"direct")
                +"; final gain="+source.volume.ToString("F3")
                +"; SfxVol="+sfx.ToString("F1")+" dB; GuiVol="+gui.ToString("F1")
                +" dB; listener="+AudioListener.volume.ToString("F3")
                +"; paused="+AudioListener.pause);
        }

        // Guard ongoing playback too, in case another mod reroutes an
        // already playing source. Avoid repeated mixer writes otherwise.
        internal static void EnsureDirect(AudioSource source)
        {
            if(source && source.outputAudioMixerGroup)
                source.outputAudioMixerGroup=null;
        }

        internal static float DbGain(float db)
        {
            if(float.IsNaN(db)||db<=-80f)return 0f;
            return Mathf.Clamp01(Mathf.Pow(10f,db/20f));
        }

        internal static float UserGain()
        {
            var audio=AudioMan.instance;
            if(audio && audio.m_masterMixer && audio.m_masterMixer.GetFloat("GuiVol",out var db))
                return DbGain(db);
            // Do not read SfxVol: it contains the temporary world attenuation.
            // Listener volume and the configured anomaly volume still apply.
            return 1f;
        }

        internal static float CueVolume(float volume,float gain,float userGain)
            => Mathf.Clamp01(volume*gain)*Mathf.Clamp01(userGain);
    }
}
