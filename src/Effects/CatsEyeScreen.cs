using System;
using System.IO;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class CatsEyeScreen : MonoBehaviour
    {
        internal const string BundleResource = "ReddeqsUtilitySorcery.Assets.catseye";
        private CatsEyeReserve reserve;
        private SorceryUI trance;
        private ManualLogSource log;
        private Player owner;
        private Camera camera;
        private CatsEyeImage image;
        private CatsEyeWeatherFog weatherFog;
        private AssetBundle bundle;
        private Material material;
        private bool attempted;
        private Func<bool> debugEnabled;
        private Player debugOwner;
        private bool? debugOverride;

        internal void Initialize(CatsEyeReserve reserve, SorceryUI trance, ManualLogSource log, Func<bool> debugEnabled)
        { this.debugEnabled = debugEnabled; this.reserve = reserve; this.trance = trance; this.log = log; }

        // Session-local visual override; never changes progression or the resource pool.
        internal string DebugCommand(string action)
        {
            var player = Player.m_localPlayer;
            if (debugEnabled?.Invoke() != true || !PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player))
                return "Cat's Eye: debug commands disabled or no owned local player.";
            if (debugOwner != player) { debugOverride = null; debugOwner = player; }
            switch (action)
            {
                case "on": debugOverride = true; break;
                case "off": debugOverride = false; break;
                case "toggle": debugOverride = !(debugOverride ?? reserve.IsReserved(player)); break;
                case "auto": debugOverride = null; break;
                case "status": break;
                default: return "Usage: rus_debug catseye [on|off|toggle|auto|status]";
            }
            LateUpdate();
            var mode = debugOverride.HasValue ? (debugOverride.Value ? "forced on" : "forced off") : "auto";
            var active = image && image.enabled && weatherFog && weatherFog.enabled;
            return "Cat's Eye: " + mode + "; visual effect " + (active ? "active" : "inactive");
        }

        private void LateUpdate()
        {
            var player = Player.m_localPlayer;
            if (debugOwner != player || !PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player)
                || debugEnabled?.Invoke() != true)
            { debugOwner = null; debugOverride = null; }
            if (reserve == null || !PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player)
                || !(debugOverride ?? reserve.IsReserved(player)) || player.IsDead() || player.IsTeleporting() || player.InCutscene()
                || (trance && trance.IsOpen) || OdinAwakeningEncounter.IsEncounterActive || OdinRitual.Atmosphere)
            { ResetImage(); return; }

            var native = Utils.GetMainCamera();
            if (!native) { ResetImage(); return; }
            if (camera != native || owner != player) ResetImage();
            if (image) return;
            LoadMaterial();
            if (!material) return;
            owner = player;
            camera = native;
            image = camera.gameObject.AddComponent<CatsEyeImage>();
            image.Initialize(camera, material, log);
            weatherFog = camera.gameObject.AddComponent<CatsEyeWeatherFog>();
        }

        private void LoadMaterial()
        {
            if (attempted) return;
            attempted = true;
            try
            {
                using var stream = typeof(CatsEyeScreen).Assembly.GetManifestResourceStream(BundleResource);
                if (stream == null) throw new InvalidOperationException("embedded shader bundle is missing");
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                var shader = bundle ? bundle.LoadAsset<Shader>("catseye") : null;
                if (!shader || !shader.isSupported || shader.passCount != CatsEyeRender.PassCount)
                    throw new InvalidOperationException("shader is unsupported on this graphics device");
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception error) { log.LogWarning("[CatsEye] Night vision unavailable: " + error.Message); }
        }

        private void ResetImage()
        {
            if (image) { image.enabled = false; Destroy(image); }
            if (weatherFog) { weatherFog.enabled = false; Destroy(weatherFog); }
            weatherFog = null;
            image = null;
            camera = null;
            owner = null;
        }
        private void OnDisable() => ResetImage();
        private void OnDestroy()
        {
            ResetImage();
            if (material) Destroy(material);
            if (bundle) bundle.Unload(true);
        }
    }

    // Runs only on the local game camera. Reduces surface coverage before adapting;
    // never reads pixels back to the CPU or touches the native camera profile.
    internal sealed class CatsEyeImage : MonoBehaviour
    {

        private RenderTexture previous, current;
        private Camera camera;
        private Material material;
        private ManualLogSource log;
        private bool hasHistory, requestedDepth;

        internal void Initialize(Camera owner, Material material, ManualLogSource log)
        {
            camera = owner;
            this.material = material;
            this.log = log;
            OnPreCull();
        }

        private void OnPreCull()
        {
            if (!camera || (camera.depthTextureMode & DepthTextureMode.Depth) != 0) return;
            camera.depthTextureMode |= DepthTextureMode.Depth;
            requestedDepth = true;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!material) { Graphics.Blit(source, destination); return; }
            try
            {
                if (!previous || !current || !previous.IsCreated() || !current.IsCreated())
                {
                    FreeHistory();
                    var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                        ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                    previous = Meter(format);
                    current = Meter(format);
                    if (!previous.Create() || !current.Create()) throw new InvalidOperationException("cannot allocate adaptation textures");
                }
                CatsEyeRender.Frame(source, hasHistory ? (Texture)previous : Texture2D.blackTexture,
                    current, destination, material, Mathf.Min(Time.unscaledDeltaTime, .05f));
                (previous, current) = (current, previous);
                hasHistory = true;
            }
            catch (Exception error)
            {
                log.LogWarning("[CatsEye] Image pass disabled: " + error.Message);
                enabled = false;
                Graphics.Blit(source, destination);
            }
        }

        private static RenderTexture Meter(RenderTextureFormat format) =>
            new RenderTexture(1, 1, 0, format, RenderTextureReadWrite.Linear)
            { name = "Cat's Eye adaptation", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };

        private void FreeHistory()
        {
            Free(ref previous);
            Free(ref current);
            hasHistory = false;
        }
        private static void Free(ref RenderTexture texture)
        {
            if (texture) { texture.Release(); Destroy(texture); }
            texture = null;
        }
        private void OnDisable()
        {
            FreeHistory();
            // Keep depth already requested by the native camera, and preserve other flags.
            if (requestedDepth && camera) camera.depthTextureMode &= ~DepthTextureMode.Depth;
            requestedDepth = false;
        }
    }
}
