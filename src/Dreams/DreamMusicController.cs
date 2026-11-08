using System;
using System.IO;
using System.Collections.Generic;
using SoftReferenceableAssets;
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
        private static readonly AccessTools.FieldRef<MusicMan, bool> StopRequested = AccessTools.FieldRefAccess<MusicMan, bool>("m_stopMusic");
        private static readonly AccessTools.FieldRef<MusicMan, float> FadeTime = AccessTools.FieldRefAccess<MusicMan, float>("m_musicFadeTime");
        private static readonly Func<MusicMan, MusicMan.NamedMusic, bool> StartNative = AccessTools.MethodDelegate<Func<MusicMan, MusicMan.NamedMusic, bool>>(
            AccessTools.Method(typeof(MusicMan), "StartMusic", new[] { typeof(MusicMan.NamedMusic) }));
        private static readonly Action<MusicMan> StopNative = AccessTools.MethodDelegate<Action<MusicMan>>(AccessTools.Method(typeof(MusicMan), "StopMusic"));
        private static DreamMusicController current;
        private readonly DreamMusicPlayback playback = new DreamMusicPlayback();
        private ManualLogSource log;
        private MusicMan owner;
        private MusicMan.NamedMusic track;
        private readonly Dictionary<string, SoftReference<AudioClip>> safeClips = new Dictionary<string, SoftReference<AudioClip>>(StringComparer.Ordinal);
        private readonly Dictionary<string, MusicMan.NamedMusic> safeTracks = new Dictionary<string, MusicMan.NamedMusic>(StringComparer.Ordinal);
        private bool safeFailed;
        private float safeDeadline;
        private readonly DreamSafeRoomMusicState safeRoom = new DreamSafeRoomMusicState();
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
            foreach (var id in DreamEncounterMusic.Assets)
            {
                if (!AssetID.TryParse(id, out var asset)) throw new InvalidOperationException("Invalid native dream music asset ID.");
                var reference = new SoftReference<AudioClip>(asset); reference.LoadAsync(); safeClips.Add(id, reference);
            }
            safeDeadline = Time.realtimeSinceStartup + 15;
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
                    m_fadeInTime = FadeSeconds, m_loop = true, m_resume = true, m_enabled = true, m_ambientMusic = false };
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException || error is UnityException)
            { Fail("OGG loading failed: " + error.Message); }
            finally { DisposeRequest(); }
        }
        private void Fail(string reason)
        {
            if (!failed) log.LogWarning("[DreamMusic] The Northern Path unavailable; dungeon music will remain silent: " + reason);
            failed = true;
        }
        private void DisposeRequest() { request?.Dispose(); request = null; }
        private void Select(MusicMan music)
        {
            if (owner != music) { Detach(); owner = music; }
            if (clip && clip.loadState == AudioDataLoadState.Failed) Fail("OGG streaming failed");
            if (!safeFailed)
            {
                foreach (var entry in safeClips)
                    if (!safeTracks.ContainsKey(entry.Key) && entry.Value.IsLoaded && entry.Value.Asset)
                        safeTracks.Add(entry.Key, new MusicMan.NamedMusic { m_name = "UtilitySorcery.Dreams.Safe." + entry.Key,
                            m_clips = new[] { entry.Value.Asset }, m_volume = .5f, m_fadeInTime = FadeSeconds, m_loop = true,
                            m_resume = true, m_enabled = true, m_ambientMusic = false });
                if (safeTracks.Count != safeClips.Count && Time.realtimeSinceStartup >= safeDeadline)
                { safeFailed = true; log.LogWarning("[DreamMusic] Native encounter clip unavailable; affected safe rooms retain the dungeon track."); }
            }
            var manager = DreamRunManager.Current;
            var run = manager ? manager.DisplayRun : null;
            DreamEncounterKind? candidate = DreamSafeRoom.TryLocal(out _, out var encounter) ? encounter.kind : (DreamEncounterKind?)null;
            var kind = safeRoom.Update(Active && run != null ? run.id : null, run?.revision ?? 0, candidate, Time.realtimeSinceStartup);
            var selected = track;
            var assetId = kind.HasValue ? DreamEncounterMusic.Asset(kind.Value) : null;
            if (assetId != null && safeTracks.TryGetValue(assetId, out var safeTrack)) selected = safeTrack;
            bool ready = selected != null && (selected != track || clip && clip.loadState != AudioDataLoadState.Failed);
            var source = Source(music);
            bool stopped = CurrentMusic(music) == null && QueuedMusic(music) == null && (!source || !source.isPlaying);
            if (!playback.Update(Active, ready, stopped))
            { RestoreDuck(); ReleaseClip(); return; }
            SuppressEventDuck(music);
            issuing = true;
            try
            {
                if (playback.Playing)
                {
                    var selection = DreamMusicPlayback.Select(CurrentMusic(music) == selected, QueuedMusic(music) == selected,
                        QueuedMusic(music) != null, StopRequested(music));
                    if (selection == DreamMusicSelection.CancelPending)
                    {
                        // Native StartMusic returns early for the current name and
                        // otherwise leaves an obsolete queued track running its fade.
                        QueuedMusic(music) = null; StopRequested(music) = false;
                    }
                    else if (selection == DreamMusicSelection.Queue)
                    {
                        // Avoid the non-continuous ambient cooldown when starting a new run.
                        if (LastMusic(music) == selected) LastMusic(music) = null;
                        FadeTime(music) = FadeSeconds;
                        StartNative(music, selected);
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
                if (source && IsOurClip(source.clip)) source.clip = null;
                if (LastMusic(owner) != null && (LastMusic(owner) == track || safeTracks.ContainsValue(LastMusic(owner)))) LastMusic(owner) = null;
            }
            if (clip) Destroy(clip);
            clip = null; track = null; safeTracks.Clear();
            foreach (var reference in safeClips.Values) reference.Release();
            safeClips.Clear(); safeFailed = false; safeRoom.Clear();
            if (!failed) attempted = false;
        }
        private bool IsOurClip(AudioClip value)
        {
            if (!value) return false;
            if (value == clip) return true;
            foreach (var reference in safeClips.Values) if (reference.IsLoaded && value == reference.Asset) return true;
            return false;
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
                if (source && IsOurClip(source.clip)) { source.Stop(); source.clip = null; }
                if (LastMusic(owner) != null && (LastMusic(owner) == track || safeTracks.ContainsValue(LastMusic(owner)))) LastMusic(owner) = null;
            }
            RestoreDuck(); playback.Clear(); safeRoom.Clear(); owner = null;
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
