using System;
using BepInEx.Logging;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Shared material and texture; each controller reuses a bounded ParticleSystem.
    internal sealed class SorceryParticles : IDisposable
    {
        private readonly System.Random random = new System.Random();
        private readonly Stack<ParticleSystem> pool = new Stack<ParticleSystem>();
        private readonly ManualLogSource log;
        private bool unavailable;
        internal SorceryParticles(ManualLogSource log) { this.log = log; }
        private Material material;
        private Texture2D texture;
        private Material tetherMaterial;
        private Texture2D tetherTexture;
        private bool tetherUnavailable;

        // Shared, soft cross-section (UV.y is across the LineRenderer ribbon).
        // Use the same native transparent shader as the existing world-space particles.
        internal Material TetherMaterial()
        {
            if (tetherMaterial || tetherUnavailable) return tetherMaterial;
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported)
            {
                tetherUnavailable = true;
                log.LogWarning("Telekinesis energy tether unavailable: native transparent shader missing.");
                return null;
            }
            tetherTexture = new Texture2D(2, 64, TextureFormat.RGBA32, false)
            { name = "UtilitySorcery Energy Ribbon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[128];
            for (var y = 0; y < 64; y++)
            {
                var edge = 1f - Mathf.Abs((y / 63f) * 2f - 1f);
                var color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, edge));
                pixels[y * 2] = pixels[y * 2 + 1] = color;
            }
            tetherTexture.SetPixels(pixels); tetherTexture.Apply(false, true);
            tetherMaterial = new Material(native)
            { name = "UtilitySorcery Energy Tether", mainTexture = tetherTexture, color = Color.white, renderQueue = 3000 };
            tetherMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            tetherMaterial.DisableKeyword("UNITY_UI_CLIP_RECT");
            tetherMaterial.DisableKeyword("UNITY_UI_ALPHACLIP");
            return tetherMaterial;
        }
        internal ParticleSystem Create(Transform parent, string name)
        {
            if (unavailable) return null;
            if (!material)
            {
                var native = Canvas.GetDefaultCanvasMaterial();
                if (!native || !native.shader || !native.shader.isSupported)
                {
                    unavailable = true;
                    log.LogWarning("Sorcery particles unavailable: native transparent shader is missing.");
                    return null;
                }
                texture = new Texture2D(16, 16, TextureFormat.RGBA32, false);
                var pixels = new Color[256];
                for (var y = 0; y < 16; y++)
                for (var x = 0; x < 16; x++)
                {
                    var radius = new Vector2((x - 7.5f) / 8f, (y - 7.5f) / 8f).magnitude;
                    pixels[y * 16 + x] = new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - radius), 2f));
                }
                texture.SetPixels(pixels); texture.Apply(false, true);
                material = new Material(native) { mainTexture = texture, color = Color.white, renderQueue = 3000 };
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                material.DisableKeyword("UNITY_UI_ALPHACLIP");
            }
            while (pool.Count > 0)
            {
                var cached = pool.Pop();
                if (!cached) continue;
                cached.transform.SetParent(parent, false);
                cached.gameObject.name = name;
                cached.gameObject.SetActive(true);
                cached.Clear(); cached.Play();
                return cached;
            }
            var obj = new GameObject(name);
            obj.SetActive(false);
            obj.transform.SetParent(parent, false);
            var system = obj.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = 128;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f; main.startLifetime = 0.35f; main.startSize = 0.045f;
            var emission = system.emission; emission.enabled = false;
            var shape = system.shape; shape.enabled = false;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.15f), new GradientAlphaKey(0, 1) });
            var fade = system.colorOverLifetime; fade.enabled = true; fade.color = gradient;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false; renderer.lightProbeUsage = LightProbeUsage.Off;
            obj.SetActive(true); system.Play();
            return system;
        }
        internal float RandomFloat(float min = 0f, float max = 1f) => min + (max - min) * (float)random.NextDouble();
        internal Vector3 RandomDirection()
        {
            var z = RandomFloat(-1f, 1f);
            var angle = RandomFloat(0f, Mathf.PI * 2f);
            var radius = Mathf.Sqrt(1f - z * z);
            return new Vector3(radius * Mathf.Cos(angle), z, radius * Mathf.Sin(angle));
        }
        internal static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, Color color, float lifetime, float size)
        {
            if (!system) return;
            var particle = new ParticleSystem.EmitParams
            { position = position, velocity = velocity, startColor = color, startLifetime = lifetime, startSize = size };
            system.Emit(particle, 1);
        }
        internal void Release(ParticleSystem system)
        {
            if (!system) return;
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            system.gameObject.SetActive(false);
            if (pool.Count < 32) pool.Push(system); else UnityEngine.Object.Destroy(system.gameObject);
        }
        public void Dispose()
        {
            foreach (var system in pool) if (system) UnityEngine.Object.Destroy(system.gameObject);
            pool.Clear();
            if (material) UnityEngine.Object.Destroy(material);
            if (texture) UnityEngine.Object.Destroy(texture);
            if (tetherMaterial) UnityEngine.Object.Destroy(tetherMaterial);
            if (tetherTexture) UnityEngine.Object.Destroy(tetherTexture);
            tetherMaterial = null; tetherTexture = null;
            material = null; texture = null;
        }
    }
}
