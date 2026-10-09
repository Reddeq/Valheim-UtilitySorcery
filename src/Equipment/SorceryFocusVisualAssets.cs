using System;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Local, inactive rendering template. Never registered as a network or inventory prefab.
    internal sealed class SorceryFocusVisualAssets : IDisposable
    {
        private readonly ManualLogSource logger;
        private readonly SorcerersMarkVisualConfig settings;
        internal MarkAbilityReactionConfig ReactionSettings { get; }
        private GameObject markTemplate;
        private Texture2D texture;
        private Material material;
        private Mesh mesh;

        internal SorceryFocusVisualAssets(ManualLogSource logger, ConfigFile config)
        {
            this.logger = logger;
            settings = new SorcerersMarkVisualConfig(config);
            ReactionSettings = new MarkAbilityReactionConfig(config);
            PrefabManager.OnVanillaPrefabsAvailable += CreateRune;
        }

        public GameObject GetPrefab(string id) =>
            id == ModConstants.SorcerersMarkVisualPrefab ? markTemplate : null;

        internal void ConfigureInstance(GameObject instance, Player owner = null, AbilityVisualReactionState reaction = null)
        {
            var rune = instance.GetComponent<SorcerersMarkVisual>();
            if (rune) rune.Initialize(settings, ReactionSettings, owner, reaction);
        }

        private void CreateRune()
        {
            if (markTemplate || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            try
            {
                byte[] png;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ModConstants.MarkRuneTextureResource))
                {
                    if (stream == null) throw new InvalidOperationException("Embedded rune PNG is missing.");
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        png = buffer.ToArray();
                    }
                }
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = "SorcerersMarkT1Texture",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                if (!ImageConversion.LoadImage(texture, png, true))
                    throw new InvalidOperationException("Embedded rune PNG could not be decoded.");

                // Obtain the actual native unlit/alpha shader used by Unity's game UI.
                // Do not assume that an arbitrary Shader.Find name survived shader stripping.
                var native = Canvas.GetDefaultCanvasMaterial();
                if (!native || !native.shader || !native.shader.isSupported
                    || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                    throw new InvalidOperationException("Native transparent canvas shader is unavailable.");
                material = new Material(native) { name = "SorcerersMarkT1Unlit", mainTexture = texture, renderQueue = 3000 };
                // UI's shader also renders ordinary vertex-coloured meshes. World depth must
                // occlude this mesh, rather than using the overlay canvas depth mode.
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                material.DisableKeyword("UNITY_UI_ALPHACLIP");
                material.color = Color.white;

                // A direct mesh has no transient primitive collider or physics component.
                mesh = new Mesh
                {
                    name = "SorcerersMarkRuneQuad",
                    vertices = new[] { new Vector3(-0.5f,-0.5f,0f), new Vector3(0.5f,-0.5f,0f),
                        new Vector3(0.5f,0.5f,0f), new Vector3(-0.5f,0.5f,0f) },
                    uv = new[] { new Vector2(0f,0f), new Vector2(1f,0f), new Vector2(1f,1f), new Vector2(0f,1f) },
                    colors = new[] { Color.white, Color.white, Color.white, Color.white },
                    triangles = new[] { 0, 2, 1, 0, 3, 2 }
                };
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);

                markTemplate = new GameObject(ModConstants.SorcerersMarkVisualPrefab);
                markTemplate.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(markTemplate);
                AddPlane("RuneQuad", Vector3.zero, 1);
                AddPlane("Glow", new Vector3(0f, 0f, 0.001f), 0);
                markTemplate.AddComponent<SorcerersMarkVisual>();
                logger.LogInfo("Loaded embedded Sorcerer's Mark T1 rune; shader=" + material.shader.name);
            }
            catch (Exception exception)
            {
                ReleaseResources();
                logger.LogWarning("Focus rune visual unavailable; gameplay is unaffected: " + exception);
                // Avoid repeating identical asset failures on every world/prefab event.
                PrefabManager.OnVanillaPrefabsAvailable -= CreateRune;
            }
        }

        private void AddPlane(string name, Vector3 position, int order)
        {
            var plane = new GameObject(name);
            plane.transform.SetParent(markTemplate.transform, false);
            plane.transform.localPosition = position;
            plane.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = plane.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void ReleaseResources()
        {
            if (markTemplate) UnityEngine.Object.Destroy(markTemplate);
            if (material) UnityEngine.Object.Destroy(material);
            if (texture) UnityEngine.Object.Destroy(texture);
            if (mesh) UnityEngine.Object.Destroy(mesh);
            markTemplate = null;
            material = null;
            texture = null;
            mesh = null;
        }

        public void Dispose()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= CreateRune;
            ReleaseResources();
        }
    }
}
