using System;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class BlinkVfxSystem : IDisposable
    {
        private readonly ModConfig config;
        private readonly ManualLogSource logger;
        private Material material;
        private Texture2D texture;
        private GameObject effects;
        private bool disposed;

        internal BlinkVfxSystem(ModConfig config, ManualLogSource logger)
        {
            this.config = config;
            this.logger = logger;
            // Same resource-ready lifecycle as the existing rune visual.
            PrefabManager.OnVanillaPrefabsAvailable += CreateMaterial;
        }

        private static bool Headless => Application.isBatchMode
            || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
            || (ZNet.instance && ZNet.instance.IsDedicated());

        private void CreateMaterial()
        {
            if (disposed || material || Headless) return;
            try
            {
                // Use the native unlit/alpha shader already used successfully for
                // the rune. Avoid guessing stripped particle shader names.
                var native = Canvas.GetDefaultCanvasMaterial();
                if (!native || !native.shader || !native.shader.isSupported
                    || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                    throw new InvalidOperationException("Native transparent unlit material is unavailable.");
                texture = new Texture2D(32, 32, TextureFormat.RGBA32, false)
                {
                    name = "BlinkParticleTexture", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var pixels = new Color32[32 * 32];
                for (var y = 0; y < 32; ++y)
                for (var x = 0; x < 32; ++x)
                {
                    // A small feathered diamond, not a smoke sprite or external asset.
                    var diamond = Mathf.Abs((x + 0.5f) / 16f - 1f) + Mathf.Abs((y + 0.5f) / 16f - 1f);
                    var alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - diamond) * 4f));
                    pixels[y * 32 + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                material = new Material(native)
                {
                    name = "BlinkParticlesUnlit", mainTexture = texture, color = Color.white, renderQueue = 3000
                };
                // World particles must be occluded by walls, unlike overlay UI.
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                material.DisableKeyword("UNITY_UI_ALPHACLIP");
                logger.LogDebug("Blink VFX uses native transparent shader: " + material.shader.name);
            }
            catch (Exception exception)
            {
                ReleaseMaterial();
                logger.LogWarning("Blink VFX unavailable; gameplay and sound are unaffected: " + exception);
            }
        }

        internal void PlayBlinkDepartureVfx(Vector3 position) => Play(position, false);
        internal void PlayBlinkArrivalVfx(Vector3 position) => Play(position, true);

        internal void PlayDefensive(Vector3 origin, Vector3 destination, bool passive)
        {
            Play(origin, false, passive ? 1.1f : 0.65f, passive ? 0.6f : 0.35f, true);
            Play(destination, true, passive ? 1.1f : 0.65f, passive ? 0.6f : 0.35f, true);
        }
        private void Play(Vector3 position, bool arrival, float burstScale = 1, float burstLifetime = 1, bool defensive = false)
        {
            if (disposed || !config.BlinkVfxEnabled.Value || !material || Headless) return;
            GameObject instance = null;
            try
            {
                if (!effects)
                {
                    effects = new GameObject("UtilitySorceryBlinkVfx");
                    UnityEngine.Object.DontDestroyOnLoad(effects);
                }
                instance = new GameObject(arrival ? "BlinkArrivalVfx" : "BlinkDepartureVfx");
                instance.SetActive(false); // Configure before the component can auto-play.
                instance.transform.SetParent(effects.transform, false);
                var scale = config.BlinkVfxScale.Value * burstScale;
                // Player origin is at the feet; centre the small burst around the body.
                instance.transform.position = position + Vector3.up * 0.9f;
                var particles = instance.AddComponent<ParticleSystem>();
                var main = particles.main;
                var lifetime = config.BlinkVfxLifetimeMultiplier.Value * burstLifetime;
                var maximumLifetime = 1.6f * lifetime;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.1f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.35f * lifetime, maximumLifetime);
                var speed = config.BlinkVfxStartSpeedMultiplier.Value * (arrival ? 0.85f : 1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * speed, 1.4f * speed);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f * scale, 0.09f * scale);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 0f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = config.BlinkVfxParticleCount.Value;
                var palette = new Gradient();
                palette.SetKeys(new[] {
                    new GradientColorKey(new Color(0.541f, 0.169f, 0.886f), 0f),
                    new GradientColorKey(new Color(0.698f, 0.4f, 1f), 0.35f),
                    new GradientColorKey(new Color(0.353f, 0.094f, 0.604f), 0.8f),
                    new GradientColorKey(new Color(0.118f, 0.059f, 0.18f), 0.95f)
                }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                main.startColor = new ParticleSystem.MinMaxGradient(palette) { mode = ParticleSystemGradientMode.RandomColor };
                if (defensive) main.startColor = new Color(164f / 255f, 117f / 255f, 1f);
                var emission = particles.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.rateOverDistance = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)config.BlinkVfxParticleCount.Value) });
                var shape = particles.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.35f * scale;
                shape.scale = new Vector3(1f, 1.5f, 1f);
                var fade = new Gradient();
                fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.3f), new GradientAlphaKey(0f, 1f) });
                var color = particles.colorOverLifetime;
                color.enabled = true;
                color.color = new ParticleSystem.MinMaxGradient(fade);
                var size = particles.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));
                var renderer = particles.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                instance.SetActive(true);
                particles.Play();
                UnityEngine.Object.Destroy(instance, main.duration + maximumLifetime + 0.15f);
            }
            catch (Exception exception)
            {
                if (instance) UnityEngine.Object.Destroy(instance);
                logger.LogWarning("Blink VFX playback failed; gameplay and sound are unaffected: " + exception);
            }
        }

        private void ReleaseMaterial()
        {
            if (material) UnityEngine.Object.Destroy(material);
            if (texture) UnityEngine.Object.Destroy(texture);
            material = null;
            texture = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            PrefabManager.OnVanillaPrefabsAvailable -= CreateMaterial;
            if (effects) { effects.SetActive(false); UnityEngine.Object.Destroy(effects); }
            effects = null;
            ReleaseMaterial();
        }
    }
}
