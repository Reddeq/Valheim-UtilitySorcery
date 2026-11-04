using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamAmbientController : MonoBehaviour
    {
        private const float Transition = 2;
        private static readonly AccessTools.FieldRef<AudioMan, AudioSource> Loop = AccessTools.FieldRefAccess<AudioMan, AudioSource>("m_ambientLoopSource");
        private static readonly AccessTools.FieldRef<AudioMan, AudioSource> Wind = AccessTools.FieldRefAccess<AudioMan, AudioSource>("m_windLoopSource");
        private static readonly AccessTools.FieldRef<AudioMan, AudioSource> Ocean = AccessTools.FieldRefAccess<AudioMan, AudioSource>("m_oceanAmbientSource");
        private static readonly AccessTools.FieldRef<AudioMan, List<ZSFX>> Lava = AccessTools.FieldRefAccess<AudioMan, List<ZSFX>>("m_ambientLavaLoops");
        private static readonly AccessTools.FieldRef<EnvMan, GameObject[]> Particles = AccessTools.FieldRefAccess<EnvMan, GameObject[]>("m_currentPSystems");
        private static readonly AccessTools.FieldRef<EnvMan, GameObject> Environment = AccessTools.FieldRefAccess<EnvMan, GameObject>("m_currentEnvObject");
        private static readonly List<ZSFX> Events = new List<ZSFX>();
        private static int eventScope;
        private static DreamAmbientController current;
        private ManualLogSource log;
        private AudioMan owner;
        private EnvMan envOwner;
        private string profile;
        private EnvSetup environment;
        private AudioMan.BiomeAmbients events;
        private bool owned, issuing;
        private readonly Dictionary<AudioSource, bool> weather = new Dictionary<AudioSource, bool>();
        private DreamWeatherStamp<UnityEngine.Object> weatherStamp = new DreamWeatherStamp<UnityEngine.Object>();
        private static DreamFloorLayout Layout => DreamRunManager.Current ? DreamRunManager.Current.AmbientLayout : null;
        private static bool Active => current && current.isActiveAndEnabled && Layout != null;

        internal void Initialize(ManualLogSource logger) { log = logger; current = this; }
        private void OnEnable() { if (log != null) current = this; }
        private void Update() => Sync();
        private void Sync(bool queue = true)
        {
            if (!Active || !AudioMan.instance || !EnvMan.instance) { Release(); return; }
            var name = DreamAmbientProfile.EnvironmentName(Layout);
            if (owner != AudioMan.instance || envOwner != EnvMan.instance || profile != name || !owned)
            {
                if (owner != AudioMan.instance) Release();
                RestoreWeather(); weatherStamp = new DreamWeatherStamp<UnityEngine.Object>();
                owner = AudioMan.instance; envOwner = EnvMan.instance; profile = name; owned = true;
                environment = envOwner.m_environments.Find(e => e.m_name == profile);
                var list = DreamAmbientProfile.EventList(profile);
                events = owner.m_randomAmbients.Find(e => e.m_name == list);
                StopEvents();
                // These are exactly the loops owned by AudioMan's lava subsystem.
                foreach (var lava in Lava(owner)) if (lava) lava.Stop();
                log.LogInfo("[DreamAmbient] profile=" + (profile == "" ? "neutral" : profile) + "; events=" + (events?.m_name ?? "none"));
                if (environment == null || list != "" && events == null)
                    log.LogWarning("[DreamAmbient] Native profile incomplete; missing loop/events remain silent: " + profile);
            }
            if (queue) Queue();
            MuteWeather();
        }
        private void Queue()
        {
            issuing = true;
            try
            {
                if (environment?.m_ambientLoop) owner.QueueAmbientLoop(environment.m_ambientLoop, environment.m_ambientVol);
                else owner.StopAmbientLoop();
            }
            finally { issuing = false; }
        }
        private static void StopEvents()
        {
            // Only ZSFX.Play calls inside native random/lava-ambient methods are recorded.
            foreach (var sound in Events) if (sound) sound.Stop();
            Events.Clear();
        }
        private void MuteWeather()
        {
            var objects = Particles(envOwner); var root = Environment(envOwner);
            if (weatherStamp.Matches(envOwner, root, objects, envOwner.m_clouds, envOwner.m_rainClouds,
                envOwner.m_rainCloudsDownside, Time.realtimeSinceStartup)) return;
            RestoreWeather();
            weatherStamp.Capture(envOwner, root, objects, envOwner.m_clouds, envOwner.m_rainClouds,
                envOwner.m_rainCloudsDownside, Time.realtimeSinceStartup);
            void Mute(GameObject go)
            {
                if (!go) return;
                foreach (var source in go.GetComponentsInChildren<AudioSource>(true))
                    if (source && !weather.ContainsKey(source)) { weather.Add(source, source.mute); source.mute = true; }
            }
            Mute(root); if (objects != null) foreach (var go in objects) Mute(go);
        }
        private void RestoreWeather()
        {
            foreach (var entry in weather) if (entry.Key) entry.Key.mute = entry.Value;
            weather.Clear();
        }
        private void Release()
        {
            if (!owned) return;
            owned = false; StopEvents(); RestoreWeather();
            if (owner)
            {
                // An abort/disable cannot leave a crypt clip playing in the ordinary world.
                var source = Loop(owner); if (source) { source.Stop(); source.clip = null; }
                var ordinary = EnvMan.instance ? EnvMan.instance.GetCurrentEnvironment() : null;
                issuing = true;
                try
                {
                    if (ordinary?.m_ambientLoop) owner.QueueAmbientLoop(ordinary.m_ambientLoop, ordinary.m_ambientVol);
                    else owner.StopAmbientLoop();
                }
                finally { issuing = false; }
            }
            owner = null; envOwner = null; environment = null; events = null; profile = null;
        }
        private void OnDisable() { if (current == this) current = null; Release(); }
        private void OnDestroy() => OnDisable();
        private static void Fade(AudioSource source, float dt)
        { if (source) source.volume = Mathf.MoveTowards(source.volume, 0, dt / Transition); }
        private static bool WeatherOwns(Transform source)
        {
            var env = EnvMan.instance; if (!env) return false;
            var root = Environment(env);
            if (root && source.IsChildOf(root.transform)) return true;
            var objects = Particles(env);
            if (objects != null) foreach (var go in objects) if (go && source.IsChildOf(go.transform)) return true;
            return false;
        }

        [HarmonyPatch(typeof(AudioMan), "QueueAmbientLoop")]
        private static class SelectLoop
        {
            private static void Prefix(ref AudioClip clip, ref float vol)
            {
                if (!Active || current.issuing) return;
                current.Sync(false); clip = current.environment?.m_ambientLoop; vol = current.environment?.m_ambientVol ?? 0;
            }
        }
        [HarmonyPatch(typeof(AudioMan), "StopAmbientLoop")]
        private static class KeepLoop
        { private static bool Prefix() => !Active || current.issuing || current.environment?.m_ambientLoop == null; }
        [HarmonyPatch(typeof(AudioMan), "UpdateAmbientLoop")]
        private static class LoopTransition
        {
            private static void Prefix(AudioMan __instance, out float __state)
            { __state = __instance.m_ambientFadeTime; if (current) current.Sync(); if (Active) __instance.m_ambientFadeTime = Transition; }
            private static Exception Finalizer(AudioMan __instance, float __state, Exception __exception)
            { __instance.m_ambientFadeTime = __state; return __exception; }
        }
        [HarmonyPatch(typeof(AudioMan), "SelectRandomAmbientClip")]
        private static class SelectEvents
        {
            private static bool Prefix(ref AudioClip clip, ref float fadeoutDuration, ref bool __result)
            {
                if (!Active) return true;
                current.Sync(); clip = null; fadeoutDuration = current.events?.m_forceFadeout ?? 0;
                // Crypt lists use their time-independent native entries. Never add the
                // outside biome's day/night pools or fall back to GetBiomeAmbients.
                var clips = current.events?.m_randomAmbientClips;
                __result = clips != null && clips.Count > 0;
                if (__result) clip = clips[UnityEngine.Random.Range(0, clips.Count)];
                return false;
            }
        }
        [HarmonyPatch]
        private static class CaptureEvents
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(AudioMan), "UpdateRandomAmbient");
                yield return AccessTools.Method(typeof(AudioMan), "UpdateLavaAmbient");
            }
            private static void Prefix(out int __state)
            { __state = eventScope; eventScope++; Events.RemoveAll(s => !s); }
            private static Exception Finalizer(int __state, Exception __exception) { eventScope = __state; return __exception; }
        }
        [HarmonyPatch(typeof(ZSFX), nameof(ZSFX.Play))]
        private static class RememberEvent
        {
            private static void Postfix(ZSFX __instance)
            {
                if (eventScope > 0 && AudioMan.instance && __instance.transform.parent == AudioMan.instance.transform
                    && !Events.Contains(__instance)) Events.Add(__instance);
            }
        }
        [HarmonyPatch(typeof(AudioMan), "UpdateWindAmbience")]
        private static class SuppressWind
        { private static bool Prefix(AudioMan __instance, float dt) { if (!Active) return true; Fade(Wind(__instance), dt); return false; } }
        [HarmonyPatch(typeof(AudioMan), "UpdateOceanAmbiance")]
        private static class SuppressOcean
        { private static bool Prefix(AudioMan __instance, float dt) { if (!Active) return true; Fade(Ocean(__instance), dt); return false; } }
        [HarmonyPatch(typeof(AudioMan), "UpdateLavaAmbient")]
        private static class SuppressLava
        { private static bool Prefix() => !Active; }
        [HarmonyPatch(typeof(Thunder), "DoThunder")]
        private static class SuppressWeatherThunder
        { private static bool Prefix(Thunder __instance) => !Active || !WeatherOwns(__instance.transform); }
        [HarmonyPatch(typeof(EnvMan), "FixedUpdate")]
        private static class RefreshWeather
        { private static void Postfix() { if (current) current.Sync(); } }
    }
}
