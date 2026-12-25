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
        private const float PlayerShiftGain = 1.5f;
        private const float OffensiveAimRelativeVolume = 0.5f;
        private readonly ModConfig config;
        private readonly ManualLogSource logger;
        private AudioClip legacy;
        private AudioClip rustle;
        private AudioClip creatureShift;
        private AudioClip creatureRustle;
        private AudioClip offensiveAim;
        private AudioSource offensiveAimSource;
        private GameObject sounds;
        private bool disposed, offensiveAimAudioFailed;


        internal ShiftAudioSystem(ModConfig config, ManualLogSource logger)
        {
            this.config = config;
            this.logger = logger;

            if (ZNet.instance && ZNet.instance.IsDedicated() || Application.isBatchMode) return;
            legacy = LoadClip(SorceryAssets.Audio.Shift, "UtilitySorceryShift", boostPlayerShift: true);
            rustle = LoadClip("ReddeqsUtilitySorcery.Assets.shift_rustle.wav", "UtilitySorceryShiftRustle", boostPlayerShift: true);
            creatureShift = LoadClip(SorceryAssets.Audio.Shift, "UtilitySorceryCreatureShift");
            creatureRustle = LoadClip("ReddeqsUtilitySorcery.Assets.shift_rustle.wav", "UtilitySorceryCreatureShiftRustle");
            offensiveAim = LoadClip(SorceryAssets.Audio.OffensiveShiftAim, "UtilitySorceryOffensiveShiftAim");
        }

        private AudioClip LoadClip(string resource, string name, bool boostPlayerShift = false)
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
                    if (boostPlayerShift) ApplyPlayerShiftGain(pcm.Samples);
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

        // Boost the clip rather than pushing the configured AudioSource volume above one.
        internal static void ApplyPlayerShiftGain(float[] samples)
        {
            var peak = 0f;
            foreach (var sample in samples) peak = Math.Max(peak, Math.Abs(sample));
            var gain = peak * PlayerShiftGain > 1f ? 1f / peak : PlayerShiftGain;
            for (var i = 0; i < samples.Length; i++) samples[i] *= gain;
        }

        internal void PlayShift(Vector3 origin) => Play(legacy, origin);

        internal void PlayRustle(Vector3 origin) => Play(rustle, origin);

        internal void PlayCreatureShift(Vector3 origin) => Play(creatureShift, origin);

        // Same current recording as player Shift, without the player-only gain.
        internal void PlayCreatureRustle(Vector3 origin) => Play(creatureRustle, origin);

        internal void UpdateOffensiveAimSound()
        {
            if (disposed || offensiveAimAudioFailed || !offensiveAim) return;
            var volume = config.ShiftSoundVolume.Value * OffensiveAimRelativeVolume;
            if (!config.ShiftSoundEnabled.Value || volume <= 0f)
            {
                StopOffensiveAimSound();
                return;
            }
            try
            {
                if (!offensiveAimSource)
                {
                    offensiveAimSource = SoundRoot().AddComponent<AudioSource>();
                    offensiveAimSource.playOnAwake = false;
                    offensiveAimSource.loop = true;
                    offensiveAimSource.spatialBlend = 0f;
                    offensiveAimSource.bypassEffects = true;
                    offensiveAimSource.bypassListenerEffects = true;
                    offensiveAimSource.bypassReverbZones = true;
                    offensiveAimSource.reverbZoneMix = 0f;
                }
                offensiveAimSource.volume = volume;
                offensiveAimSource.pitch = config.ShiftSoundPitch.Value;
                // Start once per charge; on wraps Unity keeps the same PCM voice.
                if (!offensiveAimSource.clip)
                {
                    offensiveAimSource.clip = offensiveAim;
                    offensiveAimSource.Play();
                }
            }
            catch (Exception exception)
            {
                offensiveAimAudioFailed = true;
                StopOffensiveAimSound();
                logger.LogWarning("Offensive Shift aim sound playback failed: " + exception);
            }
        }

        internal void StopOffensiveAimSound()
        {
            if (!offensiveAimSource || !offensiveAimSource.clip) return;
            offensiveAimSource.Stop();
            offensiveAimSource.clip = null;
        }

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

        private GameObject SoundRoot()
        {
            if (!sounds)
            {
                sounds = new GameObject("UtilitySorceryShiftSounds");
                UnityEngine.Object.DontDestroyOnLoad(sounds);
            }
            return sounds;
        }

        private void PlaySpatialSound(AudioClip sound, Vector3 position, float volume, float pitch, float min, float max)
        {
            var root = SoundRoot();
            var instance = new GameObject("ShiftSound");
            // A stationary world container, never the character that just teleported.
            instance.transform.SetParent(root.transform, false);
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
            StopOffensiveAimSound();
            if (sounds) { sounds.SetActive(false); UnityEngine.Object.Destroy(sounds); }
            if (legacy) UnityEngine.Object.Destroy(legacy);
            if (rustle) UnityEngine.Object.Destroy(rustle);
            if (creatureShift) UnityEngine.Object.Destroy(creatureShift);
            if (creatureRustle) UnityEngine.Object.Destroy(creatureRustle);
            if (offensiveAim) UnityEngine.Object.Destroy(offensiveAim);
            sounds = null;
            legacy = null;
            rustle = null;
            creatureShift = null;
            creatureRustle = null;
            offensiveAim = null;
            offensiveAimSource = null;
        }
    }
}
