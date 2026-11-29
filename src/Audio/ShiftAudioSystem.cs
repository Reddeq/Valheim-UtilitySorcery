using System;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    internal sealed class ShiftAudioSystem : IDisposable
    {
        private readonly ModConfig config;
        private readonly ManualLogSource logger;
        private AudioClip clip;
        private AudioClip rustle;
        private GameObject sounds;
        private bool disposed;


        internal ShiftAudioSystem(ModConfig config, ManualLogSource logger)
        {
            this.config = config;
            this.logger = logger;

            if (ZNet.instance && ZNet.instance.IsDedicated() || Application.isBatchMode) return;
            clip = LoadClip(SorceryAssets.Audio.Shift, "UtilitySorceryShift");
            rustle = LoadClip("ReddeqsUtilitySorcery.Assets.shift_rustle.wav", "UtilitySorceryShiftRustle");
        }

        private AudioClip LoadClip(string resource, string name)
        {
            AudioClip loaded = null;
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                using (var buffer = new MemoryStream())
                {
                    if (stream == null) throw new InvalidDataException("Missing embedded audio: " + resource);
                    stream.CopyTo(buffer);
                    var pcm = WavPcm16.Decode(buffer.ToArray());
                    loaded = AudioClip.Create(name, pcm.Samples.Length / pcm.Channels,
                        pcm.Channels, pcm.SampleRate, false);
                    if (!loaded || !loaded.SetData(pcm.Samples, 0)) throw new InvalidOperationException("Could not initialize " + name);
                    logger.LogInfo("Loaded " + name + ": " + pcm.SampleRate + " Hz, channels=" + pcm.Channels);
                    return loaded;
                }
            }
            catch (Exception exception)
            {
                if (loaded) UnityEngine.Object.Destroy(loaded);
                logger.LogWarning(name + " unavailable; teleport gameplay is unaffected: " + exception);
                return null;
            }
        }

        internal void PlayShift(Vector3 origin) => Play(clip, origin);

        internal void PlayRustle(Vector3 origin) => Play(rustle, origin);

        private void Play(AudioClip sound, Vector3 origin)
        {
            if (disposed || !sound || !config.ShiftSoundEnabled.Value || Application.isBatchMode
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            try
            {
                PlaySpatialSound(sound, origin, config.ShiftSoundVolume.Value, config.ShiftSoundPitch.Value,
                    config.ShiftSoundMinDistance.Value, config.ShiftSoundMaxDistance.Value);
            }
            catch (Exception exception) { logger.LogWarning("Shift sound playback failed: " + exception); }
        }

        private void PlaySpatialSound(AudioClip sound, Vector3 position, float volume, float pitch, float min, float max)
        {
            if (!sounds)
            {
                sounds = new GameObject("UtilitySorceryOneShotSounds");
                UnityEngine.Object.DontDestroyOnLoad(sounds);
            }
            var instance = new GameObject("ShiftSound");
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
            if (rustle) UnityEngine.Object.Destroy(rustle);
            sounds = null;
            clip = null;
            rustle = null;
        }
    }
}
