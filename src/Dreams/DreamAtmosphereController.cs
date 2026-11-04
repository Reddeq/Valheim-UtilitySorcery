using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A camera-scoped visual override. EnvMan, EnvSetup, time and biome keep running.
    // Every frame restores that frame's live values, never the weather at entry time.
    internal sealed class DreamAtmosphereController : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<EnvMan, GameObject[]> Particles = AccessTools.FieldRefAccess<EnvMan, GameObject[]>("m_currentPSystems");
        private static readonly AccessTools.FieldRef<EnvMan, GameObject> Environment = AccessTools.FieldRefAccess<EnvMan, GameObject>("m_currentEnvObject");
        private static readonly int Sun = Shader.PropertyToID("_SunColor"), Ambient = Shader.PropertyToID("_AmbientColor"), SunFog = Shader.PropertyToID("_SunFogColor"), SunDir = Shader.PropertyToID("_SunDir");
        private static readonly int Wet = Shader.PropertyToID("_Wet"), Rain = Shader.PropertyToID("_Rain");
        private static DreamAtmosphereController rendering;
        private DreamRoom room;
        private DreamArenaAtmosphere settings;
        private bool subscribed, applied;
        private bool measured;
        private readonly DreamRenderScope<Camera> scope = new DreamRenderScope<Camera>();
        private Camera camera;
        private CameraClearFlags clearFlags;
        private Color background, fogColor, ambientLight, sunColor, shaderSun, shaderAmbient, shaderFog;
        private Vector4 shaderDirection;
        private bool fog;
        private FogMode fogMode;
        private AmbientMode ambientMode;
        private float density, sunIntensity, wet, rain, reflection;
        private Light sunLight;
        private Quaternion sunRotation;
        private readonly DreamWeatherStamp<UnityEngine.Object> weatherStamp = new DreamWeatherStamp<UnityEngine.Object>();
        private readonly List<Renderer> weather = new List<Renderer>();
        private readonly List<Renderer> renderWeather = new List<Renderer>();
        private readonly List<bool> hidden = new List<bool>();
        internal void Prepare(DreamRoom owner)
        {
            OnDisable();
            room = owner; settings = owner.Layout.arena.atmosphere;
            if (ZNet.instance && ZNet.instance.IsDedicated()) return;
            Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera; subscribed = true;
        }
        private static Color ColorOf(DreamPoint p) => new Color(p.x, p.y, p.z, 1);
        private void CacheWeather(EnvMan env)
        {
            var objects = Particles(env); var instance = Environment(env);
            bool alive = true;
            for (int i = 0; i < weather.Count; i++) if (!weather[i]) { alive = false; break; }
            if (alive && weatherStamp.Matches(env, instance, objects, env.m_clouds, env.m_rainClouds, env.m_rainCloudsDownside, Time.realtimeSinceStartup)) return;
            weatherStamp.Capture(env, instance, objects, env.m_clouds, env.m_rainClouds, env.m_rainCloudsDownside, Time.realtimeSinceStartup);
            weather.Clear();
            void Add(GameObject source)
            {
                if (!source) return;
                foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
                    if (renderer && !weather.Contains(renderer)) weather.Add(renderer);
            }
            Add(instance); if (objects != null) foreach (var source in objects) Add(source);
            foreach (var clouds in new[] { env.m_clouds, env.m_rainClouds, env.m_rainCloudsDownside })
                if (clouds && !weather.Contains(clouds)) weather.Add(clouds);
        }
        private void BeforeCamera(Camera target)
        {
            ReleaseStaleRender();
            if (rendering && rendering != this) return;
            if (applied) { Change(scope.Enter(target)); return; }
            if (!room || !room.Ready || !DreamRunManager.Current || !DreamRunManager.Current.AtmosphereApplies(room)
                || !target || target != Utils.GetMainCamera() || !EnvMan.instance) return;
            long started = measured ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            var env = EnvMan.instance; CacheWeather(env);
            camera = target;
            fog = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogColor = RenderSettings.fogColor; density = RenderSettings.fogDensity;
            ambientMode = RenderSettings.ambientMode; ambientLight = RenderSettings.ambientLight; reflection = RenderSettings.reflectionIntensity;
            clearFlags = camera.clearFlags; background = camera.backgroundColor;
            shaderSun = Shader.GetGlobalColor(Sun); shaderAmbient = Shader.GetGlobalColor(Ambient); shaderFog = Shader.GetGlobalColor(SunFog); shaderDirection = Shader.GetGlobalVector(SunDir);
            wet = Shader.GetGlobalFloat(Wet); rain = Shader.GetGlobalFloat(Rain);
            sunLight = env.m_dirLight;
            if (sunLight) { sunColor = sunLight.color; sunIntensity = sunLight.intensity; sunRotation = sunLight.transform.rotation; }
            renderWeather.Clear(); hidden.Clear();
            for (int i = 0; i < weather.Count; i++)
            { renderWeather.Add(weather[i]); hidden.Add(weather[i] && weather[i].forceRenderingOff); }
            applied = true; rendering = this; scope.Begin(target, Time.frameCount);
            try
            {
                ApplyValues();
                if (!measured)
                {
                    measured = true;
                    double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                    UnityEngine.Debug.Log("[DreamArenaAtmosphere] seed=" + room.Layout.seed + " first_apply_ms="
                        + elapsed.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " scope=local-main-camera");
                }
            }
            catch { Restore(); throw; }
        }
        private void ApplyValues()
        {
                var local = camera.transform.position - room.transform.position;
                float edge = Mathf.InverseLerp(30, 51, Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.z)));
                var mist = ColorOf(settings.fog); var sky = ColorOf(settings.sky); var ambient = ColorOf(settings.ambient);
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = mist;
                RenderSettings.fogDensity = Mathf.Lerp(settings.fogDensity, settings.edgeDensity, edge * edge);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = ambient; RenderSettings.reflectionIntensity = .15f;
                // An opaque local camera backdrop bypasses Valheim's skybox. Clouds and
                // weather geometry are hidden only for this camera. Edge mist blends the
                // finite ground into this backdrop; no world skybox material is changed.
                // TAA owns the camera projection. A per-render far-clip change can
                // disagree with its jittered/depth matrices and the deferred fog pass.
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.Lerp(sky, mist, edge);
                if (sunLight)
                {
                    sunLight.color = new Color(.72f, .81f, .9f); sunLight.intensity = settings.lightIntensity;
                    sunLight.transform.rotation = Quaternion.Euler(25, 120, 0);
                    Shader.SetGlobalVector(SunDir, -sunLight.transform.forward);
                }
                Shader.SetGlobalColor(Sun, new Color(.72f, .81f, .9f) * settings.lightIntensity);
                Shader.SetGlobalColor(Ambient, ambient); Shader.SetGlobalColor(SunFog, mist);
                Shader.SetGlobalFloat(Wet, 0); Shader.SetGlobalFloat(Rain, 0);
                for (int i = 0; i < renderWeather.Count; i++) if (renderWeather[i]) renderWeather[i].forceRenderingOff = true;
        }
        private void Change(DreamRenderChange change)
        {
            try
            {
                if (change == DreamRenderChange.Suspend) RestoreValues();
                else if (change == DreamRenderChange.Resume) ApplyValues();
                else if (change == DreamRenderChange.End) Restore();
            }
            catch { Restore(); throw; }
        }
        private void AfterCamera(Camera target) { if (applied) Change(scope.Exit(target)); }
        internal static void RestoreCurrent() { if (rendering) rendering.Restore(); }
        private static void ReleaseStaleRender()
        { if (rendering && rendering.scope.Frame != Time.frameCount) RestoreCurrent(); }
        private void Update()
        {
            ReleaseStaleRender();
            if (applied && (!room || !DreamRunManager.Current || !DreamRunManager.Current.AtmosphereApplies(room))) Restore();
        }
        private void Restore()
        {
            if (!applied) return;
            applied = false; scope.Clear(); if (rendering == this) rendering = null;
            try { RestoreValues(); }
            finally { camera = null; sunLight = null; renderWeather.Clear(); hidden.Clear(); }
        }
        private void RestoreValues()
        {
            RenderSettings.fog = fog; RenderSettings.fogMode = fogMode; RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = density;
            RenderSettings.ambientMode = ambientMode; RenderSettings.ambientLight = ambientLight; RenderSettings.reflectionIntensity = reflection;
            if (camera) { camera.clearFlags = clearFlags; camera.backgroundColor = background; }
            if (sunLight) { sunLight.color = sunColor; sunLight.intensity = sunIntensity; sunLight.transform.rotation = sunRotation; }
            Shader.SetGlobalColor(Sun, shaderSun); Shader.SetGlobalColor(Ambient, shaderAmbient); Shader.SetGlobalColor(SunFog, shaderFog); Shader.SetGlobalVector(SunDir, shaderDirection);
            Shader.SetGlobalFloat(Wet, wet); Shader.SetGlobalFloat(Rain, rain);
            for (int i = 0; i < renderWeather.Count; i++) if (renderWeather[i]) renderWeather[i].forceRenderingOff = hidden[i];
        }
        private void OnDisable()
        {
            Restore();
            if (subscribed) { Camera.onPreCull -= BeforeCamera; Camera.onPostRender -= AfterCamera; subscribed = false; }
        }
        private void OnEnable()
        {
            if (room && !subscribed && (!ZNet.instance || !ZNet.instance.IsDedicated()))
            { Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera; subscribed = true; }
        }
        private void OnDestroy() { OnDisable(); }
        [HarmonyPatch(typeof(EnvMan), "Update")]
        private static class ReleaseAbortedRender
        { private static void Prefix() => ReleaseStaleRender(); }
        [HarmonyPatch(typeof(EnvMan), "FixedUpdate")]
        private static class ReleaseBeforeEnvironment
        { private static void Prefix() => ReleaseStaleRender(); }
    }
}
