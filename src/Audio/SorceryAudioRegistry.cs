using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    internal sealed class SorceryAudioRegistry : IDisposable
    {
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly ManualLogSource log;
        internal SorceryAudioRegistry(ManualLogSource log) { this.log = log; }
        internal void Register(string id, string resource = null, Func<Pcm16AudioData, float[]> prepare = null)
        {
            if (clips.ContainsKey(id) || aliases.ContainsKey(id)) throw new InvalidOperationException("Duplicate sorcery sound: " + id);
            AudioClip clip = null;
            try
            {
                if (resource == null) log.LogDebug("Sorcery sound has no asset yet: " + id);
                else using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (stream == null) throw new FileNotFoundException("Embedded audio is missing: " + resource);
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        var pcm = WavPcm16.Decode(buffer.ToArray());
                        var samples = prepare != null ? prepare(pcm) : pcm.Samples;
                        clip = AudioClip.Create(id, samples.Length / pcm.Channels, pcm.Channels, pcm.SampleRate, false);
                        if (!clip.SetData(samples, 0)) throw new InvalidDataException("AudioClip rejected PCM: " + id);
                        log.LogInfo("Loaded sorcery audio: " + id);
                    }
                }
            }
            catch (Exception error)
            {
                if (clip) UnityEngine.Object.Destroy(clip);
                clip = null;
                log.LogWarning("Sorcery sound unavailable: " + id + "; " + error.Message);
            }
            clips.Add(id, clip); // Cache absent/invalid assets; no per-frame retry or logging.
        }
        internal void RegisterGenerated(string id, float[] samples, int sampleRate)
        {
            if (clips.ContainsKey(id) || aliases.ContainsKey(id)) throw new InvalidOperationException("Duplicate sorcery sound: " + id);
            AudioClip clip = null;
            try
            {
                clip = AudioClip.Create(id, samples.Length, 1, sampleRate, false);
                if (!clip.SetData(samples, 0)) throw new InvalidDataException("AudioClip rejected generated PCM: " + id);
                log.LogInfo("Generated temporary sorcery audio: " + id);
            }
            catch (Exception error)
            {
                if (clip) UnityEngine.Object.Destroy(clip);
                clip = null;
                log.LogWarning("Generated sorcery sound unavailable: " + id + "; " + error.Message);
            }
            clips.Add(id, clip);
        }
        internal void RegisterAlias(string id, string clipId)
        {
            if (clips.ContainsKey(id) || aliases.ContainsKey(id)) throw new InvalidOperationException("Duplicate sorcery sound: " + id);
            if (!clips.ContainsKey(clipId)) throw new InvalidOperationException("Sorcery alias target is not registered: " + clipId);
            aliases.Add(id, clipId);
        }
        internal string ClipId(string id) => aliases.TryGetValue(id, out var target) ? target : id;
        internal AudioClip Resolve(string id) => id != null && clips.TryGetValue(ClipId(id), out var clip) ? clip : null;
        public void Dispose()
        {
            foreach (var clip in clips.Values) if (clip) UnityEngine.Object.Destroy(clip);
            clips.Clear();
            aliases.Clear();
        }
    }
}
