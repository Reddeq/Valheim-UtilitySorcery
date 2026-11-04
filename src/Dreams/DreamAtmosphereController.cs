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
        private int renderFrame;
        private Camera camera;
        private CameraClearFlags clearFlags;
        private Color background, fogColor, ambientLight, sunColor, shaderSun, shaderAmbient, shaderFog;
        private Vector4 shaderDirection;
        private bool fog;
        private FogMode fogMode;
        private AmbientMode ambientMode;
        private float density, farClip, sunIntensity, wet, rain, reflection;
        private Light sunLight;
        private Quaternion sunRotation;
        private EnvMan cachedEnv;
        private GameObject cachedObject;
        private GameObject[] cachedParticles;
        private readonly List<Renderer> weather = new List<Renderer>();
        private readonly List<bool> hidden = new List<bool>();
        internal void Prepare(DreamRoom owner)
        {
            room = owner; settings = owner.Layout.arena.atmosphere;
            if (ZNet.instance && ZNet.instance.IsDedicated()) return;
            Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera; subscribed = true;
        }
        private static Color ColorOf(DreamPoint p) => new Color(p.x, p.y, p.z, 1);
        private void CacheWeather(EnvMan env)
        {
            var objects = Particles(env); var instance = Environment(env);
            if (cachedEnv == env && cachedObject == instance && ReferenceEquals(cachedParticles, objects)) return;
            cachedEnv = env; cachedObject = instance; cachedParticles = objects; weather.Clear(); hidden.Clear();
            void Add(GameObject source)
            {
                if (!source) return;
                foreach (var renderer in source.GetComponentsInChildren<Renderer>(true))
                    if (renderer && !weather.Contains(renderer)) { weather.Add(renderer); hidden.Add(false); }
            }
            Add(instance); if (objects != null) foreach (var source in objects) Add(source);
            foreach (var clouds in new[] { env.m_clouds, env.m_rainClouds, env.m_rainCloudsDownside })
                if (clouds && !weather.Contains(clouds)) { weather.Add(clouds); hidden.Add(false); }
        }
        private void BeforeCamera(Camera target)
        {
            if (rendering && rendering.camera == target && rendering.renderFrame == Time.frameCount) return;
            // Also release an abandoned render before another camera or another frame.
            RestoreCurrent();
            if (!room || !room.Ready || !DreamRunManager.Current || !DreamRunManager.Current.AtmosphereApplies(room)
                || !target || target != Utils.GetMainCamera() || !EnvMan.instance) return;
            long started = measured ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            var env = EnvMan.instance; CacheWeather(env);
            camera = target;
            fog = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogColor = RenderSettings.fogColor; density = RenderSettings.fogDensity;
            ambientMode = RenderSettings.ambientMode; ambientLight = RenderSettings.ambientLight; reflection = RenderSettings.reflectionIntensity;
            clearFlags = camera.clearFlags; background = camera.backgroundColor; farClip = camera.farClipPlane;
            shaderSun = Shader.GetGlobalColor(Sun); shaderAmbient = Shader.GetGlobalColor(Ambient); shaderFog = Shader.GetGlobalColor(SunFog); shaderDirection = Shader.GetGlobalVector(SunDir);
            wet = Shader.GetGlobalFloat(Wet); rain = Shader.GetGlobalFloat(Rain);
            sunLight = env.m_dirLight;
            if (sunLight) { sunColor = sunLight.color; sunIntensity = sunLight.intensity; sunRotation = sunLight.transform.rotation; }
            for (int i = 0; i < weather.Count; i++) hidden[i] = weather[i] && weather[i].forceRenderingOff;
            applied = true; rendering = this; renderFrame = Time.frameCount;
            try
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
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.Lerp(sky, mist, edge); camera.farClipPlane = 180;
                if (sunLight)
                {
                    sunLight.color = new Color(.72f, .81f, .9f); sunLight.intensity = settings.lightIntensity;
                    sunLight.transform.rotation = Quaternion.Euler(25, 120, 0);
                    Shader.SetGlobalVector(SunDir, -sunLight.transform.forward);
                }
                Shader.SetGlobalColor(Sun, new Color(.72f, .81f, .9f) * settings.lightIntensity);
                Shader.SetGlobalColor(Ambient, ambient); Shader.SetGlobalColor(SunFog, mist);
                Shader.SetGlobalFloat(Wet, 0); Shader.SetGlobalFloat(Rain, 0);
                for (int i = 0; i < weather.Count; i++) if (weather[i]) weather[i].forceRenderingOff = true;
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
        private void AfterCamera(Camera target) { if (applied && camera == target) Restore(); }
        internal static void RestoreCurrent() { if (rendering) rendering.Restore(); }
        private void Restore()
        {
            if (!applied) return;
            applied = false; if (rendering == this) rendering = null;
            RenderSettings.fog = fog; RenderSettings.fogMode = fogMode; RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = density;
            RenderSettings.ambientMode = ambientMode; RenderSettings.ambientLight = ambientLight; RenderSettings.reflectionIntensity = reflection;
            if (camera) { camera.clearFlags = clearFlags; camera.backgroundColor = background; camera.farClipPlane = farClip; }
            if (sunLight) { sunLight.color = sunColor; sunLight.intensity = sunIntensity; sunLight.transform.rotation = sunRotation; }
            Shader.SetGlobalColor(Sun, shaderSun); Shader.SetGlobalColor(Ambient, shaderAmbient); Shader.SetGlobalColor(SunFog, shaderFog); Shader.SetGlobalVector(SunDir, shaderDirection);
            Shader.SetGlobalFloat(Wet, wet); Shader.SetGlobalFloat(Rain, rain);
            for (int i = 0; i < weather.Count; i++) if (weather[i]) weather[i].forceRenderingOff = hidden[i];
            camera = null; sunLight = null;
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
        { private static void Prefix() => RestoreCurrent(); }
    }
}
