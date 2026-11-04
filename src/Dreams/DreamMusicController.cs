using System;
using System.IO;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Reuses MusicMan's single source, native fades, mixer and master-volume gain.
    // Ownership belongs to the local run, never a disposable room or floor revision.
    internal sealed class DreamMusicController : MonoBehaviour
    {
        internal const float FadeSeconds = 2.5f;
        internal const string TrackFile = "Audio/the_northern_path.ogg";
        private const string DuckParameter = "Music_ontop_ducking";
        private static readonly AccessTools.FieldRef<MusicMan, MusicMan.NamedMusic> CurrentMusic = AccessTools.FieldRefAccess<MusicMan, MusicMan.NamedMusic>("m_currentMusic");
        private static readonly AccessTools.FieldRef<MusicMan, MusicMan.NamedMusic> QueuedMusic = AccessTools.FieldRefAccess<MusicMan, MusicMan.NamedMusic>("m_queuedMusic");
        private static readonly AccessTools.FieldRef<MusicMan, MusicMan.NamedMusic> LastMusic = AccessTools.FieldRefAccess<MusicMan, MusicMan.NamedMusic>("m_lastStartedMusic");
        private static readonly AccessTools.FieldRef<MusicMan, AudioSource> Source = AccessTools.FieldRefAccess<MusicMan, AudioSource>("m_musicSource");
        private static readonly AccessTools.FieldRef<MusicMan, float> FadeTime = AccessTools.FieldRefAccess<MusicMan, float>("m_musicFadeTime");
        private static readonly Func<MusicMan, MusicMan.NamedMusic, bool> StartNative = AccessTools.MethodDelegate<Func<MusicMan, MusicMan.NamedMusic, bool>>(
            AccessTools.Method(typeof(MusicMan), "StartMusic", new[] { typeof(MusicMan.NamedMusic) }));
        private static readonly Action<MusicMan> StopNative = AccessTools.MethodDelegate<Action<MusicMan>>(AccessTools.Method(typeof(MusicMan), "StopMusic"));
        private static DreamMusicController current;
        private readonly DreamMusicPlayback playback = new DreamMusicPlayback();
        private ManualLogSource log;
        private MusicMan owner;
        private MusicMan.NamedMusic track;
        private AudioClip clip;
        private UnityWebRequest request;
        private bool attempted, failed, issuing, ownsDuck;
        private float duckBaseline;
        private UnityEngine.Audio.AudioMixer duckMixer;
        private bool Active => DreamRunManager.Current && DreamRunManager.Current.MusicApplies;
        private static bool Owns(MusicMan music) => current && current.isActiveAndEnabled && current.owner == music && current.playback.Owned;

        internal void Initialize(ManualLogSource logger) { log = logger; current = this; }
        private void OnEnable() { if (log != null) current = this; }
        private void Update()
        {
            if (log == null) return;
            if (!ZNet.instance || !ZNetScene.instance || ZNet.instance.IsDedicated()) { ResetSession(); return; }
            // Also releases resources when MusicMan disappears before the run manager.
            if (owner && MusicMan.instance != owner) Detach();
            if (Active && !attempted) BeginLoad();
            PollLoad();
            if (MusicMan.instance) Select(MusicMan.instance);
        }
        private void BeginLoad()
        {
            attempted = true;
            var path = Path.Combine(Path.GetDirectoryName(typeof(DreamMusicController).Assembly.Location), TrackFile);
            if (!File.Exists(path)) { Fail("missing local file: " + path); return; }
            try
            {
                request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.OGGVORBIS);
                request.timeout = 15;
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true;
                request.SendWebRequest();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException)
            { Fail(error.Message); DisposeRequest(); }
        }
        private void PollLoad()
        {
            if (request == null || !request.isDone) return;
            try
            {
                if (request.result != UnityWebRequest.Result.Success) { Fail(request.error); return; }
                clip = DownloadHandlerAudioClip.GetContent(request);
                if (!clip || clip.loadState == AudioDataLoadState.Failed) { Fail("OGG decoder rejected the track"); return; }
                clip.name = "UtilitySorcery.Dreams.TheNorthernPath";
                track = new MusicMan.NamedMusic { m_name = clip.name, m_clips = new[] { clip }, m_volume = 0.75f,
                    m_fadeInTime = FadeSeconds, m_loop = true, m_resume = false, m_enabled = true, m_ambientMusic = false };
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException || error is UnityException)
            { Fail("OGG loading failed: " + error.Message); }
            finally { DisposeRequest(); }
        }
        private void Fail(string reason)
        {
            if (!failed) log.LogWarning("[DreamMusic] The Northern Path unavailable; this dream will remain silent: " + reason);
            failed = true;
        }
        private void DisposeRequest() { request?.Dispose(); request = null; }
        private void Select(MusicMan music)
        {
            if (owner != music) { Detach(); owner = music; }
            if (clip && clip.loadState == AudioDataLoadState.Failed) Fail("OGG streaming failed");
            var source = Source(music);
            bool stopped = CurrentMusic(music) == null && QueuedMusic(music) == null && (!source || !source.isPlaying);
            if (!playback.Update(Active, track != null && clip && clip.loadState != AudioDataLoadState.Failed, stopped))
            { RestoreDuck(); ReleaseClip(); return; }
            SuppressEventDuck(music);
            issuing = true;
            try
            {
                if (playback.Playing)
                {
                    if (CurrentMusic(music) != track && QueuedMusic(music) != track)
                    {
                        // Avoid the non-continuous ambient cooldown when starting a new run.
                        if (LastMusic(music) == track) LastMusic(music) = null;
                        FadeTime(music) = FadeSeconds;
                        StartNative(music, track);
                    }
                }
                else
                {
                    FadeTime(music) = FadeSeconds;
                    StopNative(music);
                }
            }
            finally { issuing = false; }
        }
        private void SuppressEventDuck(MusicMan music)
        {
            var mixer = music.m_musicMixer ? music.m_musicMixer.audioMixer : null;
            if (mixer != duckMixer) RestoreDuck();
            if (!mixer || !mixer.GetFloat(DuckParameter, out var value)) return;
            if (!ownsDuck) { duckMixer = mixer; duckBaseline = value; ownsDuck = true; }
            else if (Mathf.Abs(value) > .001f) duckBaseline = value;
            mixer.SetFloat(DuckParameter, 0);
        }
        private void RestoreDuck()
        {
            if (ownsDuck && duckMixer && duckMixer.GetFloat(DuckParameter, out var value) && Mathf.Abs(value) < .001f)
                duckMixer.SetFloat(DuckParameter, duckBaseline);
            ownsDuck = false; duckMixer = null;
        }
        private void ReleaseClip()
        {
            DisposeRequest();
            if (owner)
            {
                var source = Source(owner);
                if (source && clip && source.clip == clip) source.clip = null;
                if (track != null && LastMusic(owner) == track) LastMusic(owner) = null;
            }
            if (clip) Destroy(clip);
            clip = null; track = null;
            if (!failed) attempted = false;
        }
        private void Detach()
        {
            if (owner && playback.Owned)
            {
                issuing = true;
                try
                {
                    // Teardown cannot wait for a fade. Never leave a streamed clip attached
                    // to a source or a queued NamedMusic after unloading the plugin/world.
                    StopNative(owner);
                    var source = Source(owner);
                    if (source) source.Stop();
                    CurrentMusic(owner) = null;
                }
                finally { issuing = false; }
            }
            if (owner)
            {
                var source = Source(owner);
                if (source && clip && source.clip == clip) { source.Stop(); source.clip = null; }
                if (track != null && LastMusic(owner) == track) LastMusic(owner) = null;
            }
            RestoreDuck(); playback.Clear(); owner = null;
        }
        internal void ResetSession()
        {
            Detach(); ReleaseClip();
            attempted = failed = false;
        }
        internal static void ResetCurrent() { if (current) current.ResetSession(); }
        private void OnDisable() { ResetSession(); if (current == this) current = null; }
        private void OnDestroy() => OnDisable();

        [HarmonyPatch(typeof(MusicMan), "UpdateCurrentMusic")]
        private static class SelectDream
        {
            private static bool Prefix(MusicMan __instance)
            {
                if (!current || !current.isActiveAndEnabled) return true;
                current.Select(__instance);
                return !Owns(__instance);
            }
        }
        [HarmonyPatch(typeof(MusicMan), "StartMusic", new[] { typeof(string) })]
        private static class BlockNamedSelection
        {
            private static bool Prefix(MusicMan __instance, ref bool __result)
            { if (!Owns(__instance) || current.issuing) return true; __result = true; return false; }
        }
        [HarmonyPatch(typeof(MusicMan), "StartMusic", new[] { typeof(MusicMan.NamedMusic) })]
        private static class BlockOtherTracks
        {
            private static bool Prefix(MusicMan __instance, ref bool __result)
            { if (!Owns(__instance) || current.issuing) return true; __result = true; return false; }
        }
        [HarmonyPatch(typeof(MusicMan), "StopMusic")]
        private static class KeepLooping
        {
            // UpdateMusic otherwise stops even looping tracks near their end when the
            // user's continuous ambient-music option is off. Never change that option.
            private static bool Prefix(MusicMan __instance) => !Owns(__instance) || current.issuing;
        }
        [HarmonyPatch(typeof(MusicMan), "UpdateMusic")]
        private static class IgnoreWorldMusicVolumes
        {
            private static void Prefix(MusicMan __instance, out float __state)
            { __state = __instance.m_currentMusicVolMax; if (Owns(__instance)) __instance.m_currentMusicVolMax = 1; }
            private static void Postfix(MusicMan __instance, float __state) => __instance.m_currentMusicVolMax = __state;
        }
    }
}
