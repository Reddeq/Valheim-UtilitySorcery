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
        internal const string IntroFile = "Audio/the_northern_path_intro.ogg";
        internal const string TrackFile = "Audio/the_northern_path_seamless_loop.ogg";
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
        private MusicMan.NamedMusic track, introTrack;
        private readonly Dictionary<string, SoftReference<AudioClip>> safeClips = new Dictionary<string, SoftReference<AudioClip>>(StringComparer.Ordinal);
        private readonly Dictionary<string, MusicMan.NamedMusic> safeTracks = new Dictionary<string, MusicMan.NamedMusic>(StringComparer.Ordinal);
        private bool safeFailed;
        private float safeDeadline;
        private readonly DreamSafeRoomMusicState safeRoom = new DreamSafeRoomMusicState();
        private AudioClip clip, introClip, campfireClip;
        private UnityWebRequest request, introRequest, campfireRequest;
        private bool attempted, failed, campfireFailed, issuing, ownsDuck;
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
            request = BeginRequest(TrackFile, AudioType.OGGVORBIS, out var error);
            if (error != null) Fail(error);
            introRequest = BeginRequest(IntroFile, AudioType.OGGVORBIS, out error);
            if (error != null) Fail(error);
            campfireRequest = BeginRequest(DreamEncounterMusic.CampfireFile, AudioType.WAV, out error);
            if (error != null) FailCampfire(error);
        }
        private static UnityWebRequest BeginRequest(string relativePath, AudioType type, out string error)
        {
            error = null;
            var path = Path.Combine(Path.GetDirectoryName(typeof(DreamMusicController).Assembly.Location), relativePath);
            if (!File.Exists(path)) { error = "missing local file: " + path; return null; }
            UnityWebRequest loading = null;
            try
            {
                loading = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
                loading.timeout = 15;
                ((DownloadHandlerAudioClip)loading.downloadHandler).streamAudio = true;
                loading.SendWebRequest();
                return loading;
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException || failure is ArgumentException || failure is InvalidOperationException)
            { error = failure.Message; loading?.Dispose(); return null; }
        }
        private static bool PollRequest(ref UnityWebRequest loading, out AudioClip loaded, out string error)
        {
            loaded = null; error = null;
            if (loading == null || !loading.isDone) return false;
            try
            {
                if (loading.result != UnityWebRequest.Result.Success) { error = loading.error ?? "Audio request failed"; return false; }
                loaded = DownloadHandlerAudioClip.GetContent(loading);
                if (!loaded || loaded.loadState == AudioDataLoadState.Failed)
                {
                    error = "Audio decoder rejected the track";
                    if (loaded) Destroy(loaded);
                    loaded = null; return false;
                }
                return true;
            }
            catch (Exception failure) when (failure is InvalidOperationException || failure is ArgumentException || failure is UnityException)
            {
                error = "Audio loading failed: " + failure.Message;
                if (loaded) Destroy(loaded);
                loaded = null; return false;
            }
            finally { loading.Dispose(); loading = null; }
        }
        private void PollLoad()
        {
            if (PollRequest(ref request, out var loaded, out var error))
            {
                clip = loaded; clip.name = "UtilitySorcery.Dreams.TheNorthernPath";
                track = new MusicMan.NamedMusic { m_name = clip.name, m_clips = new[] { clip }, m_volume = 0.75f,
                    m_fadeInTime = FadeSeconds, m_loop = true, m_resume = true, m_enabled = true, m_ambientMusic = false };
            }
            if (error != null) Fail(error);
            if (PollRequest(ref introRequest, out loaded, out error))
            {
                introClip = loaded; introClip.name = "UtilitySorcery.Dreams.TheNorthernPath.Intro";
                // Keep native position saving across safe rooms; disable the actual
                // source loop after native playback starts.
                introTrack = new MusicMan.NamedMusic { m_name = introClip.name, m_clips = new[] { introClip }, m_volume = 0.75f,
                    m_fadeInTime = FadeSeconds, m_loop = true, m_resume = true, m_enabled = true, m_ambientMusic = false };
            }
            if (error != null) Fail(error);
            if (PollRequest(ref campfireRequest, out loaded, out error))
            {
                campfireClip = loaded; campfireClip.name = "UtilitySorcery.Dreams.CampfireHarp";
                safeTracks.Add(DreamEncounterMusic.CampfireFile, new MusicMan.NamedMusic { m_name = campfireClip.name,
                    m_clips = new[] { campfireClip }, m_volume = .5f, m_fadeInTime = FadeSeconds, m_loop = true,
                    m_resume = true, m_enabled = true, m_ambientMusic = false });
            }
            if (error != null) FailCampfire(error);
        }
        private void FailCampfire(string reason)
        {
            if (!campfireFailed) log.LogWarning("[DreamMusic] Campfire harp unavailable; campfire rooms retain the dungeon track: " + reason);
            campfireFailed = true;
        }
        private void Fail(string reason)
        {
            if (!failed) log.LogWarning("[DreamMusic] The Northern Path unavailable; dungeon music will remain silent: " + reason);
            failed = true;
        }
        private void DisposeRequest()
        { request?.Dispose(); request = null; introRequest?.Dispose(); introRequest = null; campfireRequest?.Dispose(); campfireRequest = null; }
        private void Select(MusicMan music)
        {
            if (owner != music) { Detach(); owner = music; }
            if (clip && clip.loadState == AudioDataLoadState.Failed) Fail("OGG streaming failed");
            if (introClip && introClip.loadState == AudioDataLoadState.Failed) Fail("Intro OGG streaming failed");
            if (campfireClip && campfireClip.loadState == AudioDataLoadState.Failed) FailCampfire("WAV streaming failed");
            if (!safeFailed)
            {
                bool missingNative = false;
                foreach (var entry in safeClips)
                {
                    if (safeTracks.ContainsKey(entry.Key)) continue;
                    if (entry.Value.IsLoaded && entry.Value.Asset)
                        safeTracks.Add(entry.Key, new MusicMan.NamedMusic { m_name = "UtilitySorcery.Dreams.Safe." + entry.Key,
                            m_clips = new[] { entry.Value.Asset }, m_volume = .5f, m_fadeInTime = FadeSeconds, m_loop = true,
                            m_resume = true, m_enabled = true, m_ambientMusic = false });
                    else missingNative = true;
                }
                if (missingNative && Time.realtimeSinceStartup >= safeDeadline)
                { safeFailed = true; log.LogWarning("[DreamMusic] Native encounter clip unavailable; affected safe rooms retain the dungeon track."); }
            }
            var manager = DreamRunManager.Current;
            var run = manager ? manager.DisplayRun : null;
            DreamEncounterKind? candidate = DreamSafeRoom.TryLocal(out _, out var encounter) ? encounter.kind : (DreamEncounterKind?)null;
            var kind = safeRoom.Update(Active && run != null ? run.id : null, run?.revision ?? 0, candidate, Time.realtimeSinceStartup);
            var source = Source(music);
            var selected = playback.IntroCompleted ? track : introTrack;
            var assetId = kind.HasValue ? DreamEncounterMusic.Asset(kind.Value) : null;
            if (assetId != null && (assetId != DreamEncounterMusic.CampfireFile || !campfireFailed)
                && safeTracks.TryGetValue(assetId, out var safeTrack)) selected = safeTrack;
            bool mainSelected = selected != null && (selected == track || selected == introTrack);
            bool introEnded = playback.AdvanceIntro(Active,
                source && introClip && source.clip == introClip, source && source.isPlaying,
                StopRequested(music));
            if (mainSelected) selected = playback.IntroCompleted ? track : introTrack;
            if (introEnded && mainSelected && QueuedMusic(music) == null)
            {
                if (!failed && clip)
                {
                    // Preserve native gain: no second fade-out/fade-in between parts.
                    source.clip = clip; source.loop = true; source.Play();
                    CurrentMusic(music) = track; LastMusic(music) = track;
                }
            }
            bool ready = selected != null && (!mainSelected || !failed && clip && introClip);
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
                        // Native resume expires after twice the clip length. A long
                        // safe-room visit must not restart an interrupted intro.
                        if (selected == introTrack) introTrack.m_lastPlayedTime = Time.time;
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
                if (LastMusic(owner) != null && (LastMusic(owner) == track || LastMusic(owner) == introTrack || safeTracks.ContainsValue(LastMusic(owner)))) LastMusic(owner) = null;
            }
            if (clip) Destroy(clip);
            if (introClip) Destroy(introClip);
            if (campfireClip) Destroy(campfireClip);
            clip = introClip = campfireClip = null; track = introTrack = null; safeTracks.Clear();
            foreach (var reference in safeClips.Values) reference.Release();
            safeClips.Clear(); safeFailed = false; safeRoom.Clear();
            campfireFailed = false;
            if (!failed) attempted = false;
        }
        private bool IsOurClip(AudioClip value)
        {
            if (!value) return false;
            if (value == clip || value == introClip || value == campfireClip) return true;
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
                if (LastMusic(owner) != null && (LastMusic(owner) == track || LastMusic(owner) == introTrack || safeTracks.ContainsValue(LastMusic(owner)))) LastMusic(owner) = null;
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
            private static void Postfix(MusicMan __instance, float __state)
            {
                __instance.m_currentMusicVolMax = __state;
                if (!Owns(__instance)) return;
                var source = Source(__instance);
                if (source && current.introClip && source.clip == current.introClip) source.loop = false;
            }
        }
    }
}
