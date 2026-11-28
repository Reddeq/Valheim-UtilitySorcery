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
