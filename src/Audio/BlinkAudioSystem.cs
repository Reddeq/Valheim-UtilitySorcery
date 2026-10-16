using System;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    internal sealed class BlinkAudioSystem : IDisposable
    {
        private readonly ModConfig config;
        private readonly ManualLogSource logger;
        private AudioClip clip;
        private GameObject sounds;
        private bool disposed;


        internal BlinkAudioSystem(ModConfig config, ManualLogSource logger)
        {
            this.config = config;
            this.logger = logger;

            if (ZNet.instance && ZNet.instance.IsDedicated() || Application.isBatchMode) return;
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ModConstants.BlinkSoundResource))
                using (var buffer = new MemoryStream())
                {
                    if (stream == null) throw new InvalidDataException("Embedded blink.wav is missing.");
                    stream.CopyTo(buffer);
                    var pcm = WavPcm16.Decode(buffer.ToArray());
                    clip = AudioClip.Create("UtilitySorceryBlink", pcm.Samples.Length / pcm.Channels,
                        pcm.Channels, pcm.SampleRate, false);
                    if (!clip.SetData(pcm.Samples, 0)) throw new InvalidOperationException("AudioClip.SetData rejected Blink PCM.");
                    logger.LogInfo("Loaded Blink sound: " + pcm.SampleRate + " Hz, channels=" + pcm.Channels);
                }
            }
            catch (Exception exception)
            {
                if (clip) UnityEngine.Object.Destroy(clip);
                clip = null;
                logger.LogWarning("Blink audio unavailable; teleport gameplay is unaffected: " + exception);
            }
        }

        internal void PlayBlink(Vector3 origin)
        {
            if (disposed || !clip || !config.BlinkSoundEnabled.Value || Application.isBatchMode
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            try
            {
                PlaySpatialSound(clip, origin, config.BlinkSoundVolume.Value, config.BlinkSoundPitch.Value,
                    config.BlinkSoundMinDistance.Value, config.BlinkSoundMaxDistance.Value);
            }
            catch (Exception exception) { logger.LogWarning("Blink sound playback failed: " + exception); }
        }

        private void PlaySpatialSound(AudioClip sound, Vector3 position, float volume, float pitch, float min, float max)
        {
            if (!sounds)
            {
                sounds = new GameObject("UtilitySorceryOneShotSounds");
                UnityEngine.Object.DontDestroyOnLoad(sounds);
            }
            var instance = new GameObject("BlinkSound");
            // A stationary world container, never the character that just teleported.
            instance.transform.SetParent(sounds.transform, false);
            instance.transform.position = position;
            try
            {
                var source = instance.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                // Preserve distance attenuation, but do not add room/listener effects
                // to the supplied recording's tail.
                source.outputAudioMixerGroup = null;
                source.bypassEffects = true;
                source.bypassListenerEffects = true;
                source.bypassReverbZones = true;
                source.reverbZoneMix = 0f;
                source.clip = sound;
                source.spatialBlend = 1f;
                source.volume = volume;
                source.pitch = pitch;
                source.minDistance = min;
                source.maxDistance = Mathf.Max(min, max);
                source.rolloffMode = AudioRolloffMode.Linear;
                source.dopplerLevel = 0f;
                source.Play();
                UnityEngine.Object.Destroy(instance, sound.length / Mathf.Max(0.25f, pitch) + 0.1f);
            }
            catch
            {
                UnityEngine.Object.Destroy(instance);
                throw;
            }
        }

        public void Dispose()
        {
            disposed = true;
            if (sounds) { sounds.SetActive(false); UnityEngine.Object.Destroy(sounds); }
            if (clip) UnityEngine.Object.Destroy(clip);
            sounds = null;
            clip = null;
        }
    }
}
