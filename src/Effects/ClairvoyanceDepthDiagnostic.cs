using System;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Stage one: separate world occlusion from creature geometry on the GPU.
    // The original final-camera overlay remains the fallback until the new
    // Windows shader bundle is built and embedded.
    internal sealed class ClairvoyanceDepthDiagnostic : IDisposable
    {
        internal const string Resource = "ReddeqsUtilitySorcery.Assets.clairvoyance_depth";
        private const string ShaderAsset = "Assets/ClairvoyanceDepth/ClairvoyanceDepth.shader";
        private static readonly int MaskId = Shader.PropertyToID("_UtilitySorceryClairvoyanceDepthMask");
        private static readonly int AlphaId = Shader.PropertyToID("_DiagnosticAlpha");
        private readonly ManualLogSource log;
        private AssetBundle bundle;
        private Material material;
        private bool probed;
        private Camera depthOwner;
        private DepthTextureMode originalMode, appliedMode;
        private bool addedDepth;

        internal ClairvoyanceDepthDiagnostic(ManualLogSource log) { this.log = log; }

        internal bool Available()
        {
            if (probed) return material;
            probed = true;
            try
            {
                using var stream = typeof(ClairvoyanceDepthDiagnostic).Assembly.GetManifestResourceStream(Resource);
                if (stream == null)
                {
                    log.LogWarning("[ClairvoyanceDepth] Diagnostic bundle not embedded; using previous silhouettes. Run BuildClairvoyanceDepth.ps1 and rebuild DLL.");
                    return false;
                }
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                var shader = bundle ? bundle.LoadAsset<Shader>(ShaderAsset) : null;
                if (!shader || !shader.isSupported || shader.passCount < 2)
                {
                    log.LogWarning("[ClairvoyanceDepth] Unsupported or incomplete shader; using previous silhouettes.");
                    return false;
                }
                material = new Material(shader) { name = "Clairvoyance depth diagnostic" };
                log.LogInfo("[ClairvoyanceDepth] Diagnostic shader loaded: cyan visible / magenta occluded.");
            }
            catch (Exception e) { log.LogWarning("[ClairvoyanceDepth] Bundle unavailable: " + e.Message); }
            return material;
        }

        internal static DepthTextureMode RequestDepth(DepthTextureMode mode) => mode | DepthTextureMode.Depth;

        internal void Attach(Camera target)
        {
            if (!target || target == depthOwner) return;
            Detach();
            depthOwner = target;
            originalMode = target.depthTextureMode;
            appliedMode = RequestDepth(originalMode);
            addedDepth = originalMode != appliedMode;
            target.depthTextureMode = appliedMode;
            log.LogInfo("[ClairvoyanceDepth] camera=" + target.name + "; path=" + target.actualRenderingPath
                + "; depth=" + target.depthTextureMode + "; graphics=" + SystemInfo.graphicsDeviceType
                + "; reversedZ=" + SystemInfo.usesReversedZBuffer);
        }

        internal void Detach()
        {
            // Preserve flags other camera effects requested. If another system
            // changed the mode after us, do not overwrite its settings.
            if (depthOwner && addedDepth && depthOwner.depthTextureMode == appliedMode)
                depthOwner.depthTextureMode = originalMode;
            depthOwner = null;
            addedDepth = false;
        }

        internal void Begin(CommandBuffer buffer, Camera current, float strength)
        {
            material.SetFloat(AlphaId, Mathf.Clamp01(strength) * .65f);
            // Separate color+depth target: only the closest creature fragment
            // at each pixel is stored. No writes to scene depth or native materials.
            buffer.GetTemporaryRT(MaskId, current.pixelWidth, current.pixelHeight, 24,
                FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
            buffer.SetRenderTarget(new RenderTargetIdentifier(MaskId));
            buffer.ClearRenderTarget(true, true, Color.clear);
        }

        internal void Draw(CommandBuffer buffer, Renderer renderer, int submesh)
            => buffer.DrawRenderer(renderer, material, submesh, 0);

        internal void End(CommandBuffer buffer)
        {
            buffer.Blit(new RenderTargetIdentifier(MaskId), BuiltinRenderTextureType.CameraTarget, material, 1);
            buffer.ReleaseTemporaryRT(MaskId);
        }

        public void Dispose()
        {
            Detach();
            if (material) UnityEngine.Object.Destroy(material);
            if (bundle) bundle.Unload(true);
            material = null; bundle = null;
        }
    }
}
