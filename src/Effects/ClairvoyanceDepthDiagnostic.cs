using System;
using System.IO;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Pixel-accurate world occlusion plus the stage 2E drifting hidden spectral artwork.
    // The original final-camera overlay remains the fallback until the new
    // Windows shader bundle is built and embedded.
    internal sealed class ClairvoyanceDepthDiagnostic : IDisposable
    {
        internal const string Resource = "ReddeqsUtilitySorcery.Assets.clairvoyance_depth";
        private const string ShaderAsset = "Assets/ClairvoyanceDepth/ClairvoyanceDepth.shader";
        private static readonly int MaskId = Shader.PropertyToID("_UtilitySorceryClairvoyanceDepthMask");
        private static readonly int AlphaId = Shader.PropertyToID("_DiagnosticAlpha");
        internal const int StyleRevision = 8;
        internal const int HiddenStylePass = 1, CompositePass = 2;
        private static readonly int HiddenStyleId = Shader.PropertyToID("_UtilitySorceryClairvoyanceHiddenStyle");
        private static readonly int ModifiedStyleId = Shader.PropertyToID("_UtilitySorceryClairvoyanceModifiedStyle");
        private static readonly int ModifiedId = Shader.PropertyToID("_ModifiedCreature");
        private static readonly int SpecialArtId = Shader.PropertyToID("_SpecialArt");
        private static readonly int HasModifiedId = Shader.PropertyToID("_HasModified");
        private bool classificationFrame, modifiedFrame, supportsModified;
        private int maskWidth, maskHeight;
        internal const float HiddenJitterPixels = 5f, HiddenPulseAmount = .16f, HiddenTremorHz = 1.1f, HiddenBlurMix = .48f, HiddenOutlineBlurPixels = 1.65f;
        private static readonly int HiddenOutlineBlurPixelsId = Shader.PropertyToID("_HiddenOutlineBlurPixels");
        private static readonly int HiddenJitterPixelsId = Shader.PropertyToID("_HiddenJitterPixels");
        private static readonly int HiddenPulseAmountId = Shader.PropertyToID("_HiddenPulseAmount");
        private static readonly int HiddenTremorHzId = Shader.PropertyToID("_HiddenTremorHz");
        private static readonly int HiddenBlurMixId = Shader.PropertyToID("_HiddenBlurMix");
        private static readonly int StyleTimeId = Shader.PropertyToID("_StyleTime");
        internal const float VisibleOutline = .58f, HiddenOutline = .78f, OutlineBacking = .5f;
        internal static Color OutlineTint => ClairvoyanceAbility.RuneTint;
        private static readonly int RuneTintId = Shader.PropertyToID("_RuneTint");
        private static readonly int VisibleOutlineId = Shader.PropertyToID("_VisibleOutline");
        private static readonly int HiddenOutlineId = Shader.PropertyToID("_HiddenOutline");
        private static readonly int OutlineBackingId = Shader.PropertyToID("_OutlineBacking");
        internal const float HiddenDepthHalfDistance = 3.5f, HiddenDepthFloor = .28f, HiddenFeatherPixels = 1.25f;
        private static readonly int HiddenDepthHalfDistanceId = Shader.PropertyToID("_HiddenDepthHalfDistance");
        private static readonly int HiddenDepthFloorId = Shader.PropertyToID("_HiddenDepthFloor");
        private static readonly int HiddenFeatherPixelsId = Shader.PropertyToID("_HiddenFeatherPixels");
        private static readonly int RevisionId = Shader.PropertyToID("_StyleRevision");
        private static readonly int ShowClassificationId = Shader.PropertyToID("_ShowClassification");
        private static readonly int FactionTintId = Shader.PropertyToID("_FactionTint");
        private static readonly int EffectStrengthId = Shader.PropertyToID("_EffectStrength");
        private readonly ManualLogSource log;
        private AssetBundle bundle;
        private Material friendly, hostile, modifiedFriendly, modifiedHostile, modifiedArt;
        private bool probed;
        private Camera depthOwner;
        private DepthTextureMode originalMode, appliedMode;
        private bool addedDepth, reportedCamera;

        internal ClairvoyanceDepthDiagnostic(ManualLogSource log) { this.log = log; }

        internal bool Available()
        {
            if (probed) return friendly && hostile;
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
                if (!shader || !shader.isSupported || shader.passCount < 3)
                {
                    log.LogWarning("[ClairvoyanceDepth] Unsupported or incomplete shader; using previous silhouettes.");
                    return false;
                }
                var candidate = new Material(shader) { name = "Clairvoyance depth friendly" };
                float revision = candidate.HasProperty(RevisionId) ? candidate.GetFloat(RevisionId) : 0f;
                if (revision != StyleRevision && revision != 7f && revision != 6f)
                {
                    UnityEngine.Object.Destroy(candidate);
                    log.LogWarning("[ClairvoyanceDepth] Stale bundle (expected style revision 6, 7 or 8); rebuild with BuildClairvoyanceDepth.ps1 and rebuild DLL. Using previous silhouettes.");
                    return false;
                }
                friendly = candidate;
                hostile = new Material(shader) { name = "Clairvoyance depth hostile" };
                friendly.SetColor(FactionTintId, FactionTint(false));
                hostile.SetColor(FactionTintId, FactionTint(true));
                foreach (var material in new[] { friendly, hostile })
                {
                    material.SetFloat(HiddenDepthHalfDistanceId, HiddenDepthHalfDistance);
                    material.SetFloat(HiddenDepthFloorId, HiddenDepthFloor);
                    material.SetFloat(HiddenFeatherPixelsId, HiddenFeatherPixels);
                    material.SetColor(RuneTintId, OutlineTint);
                    material.SetFloat(VisibleOutlineId, VisibleOutline);
                    material.SetFloat(HiddenOutlineId, HiddenOutline);
                    material.SetFloat(OutlineBackingId, OutlineBacking);
                    material.SetFloat(HiddenJitterPixelsId, HiddenJitterPixels);
                    material.SetFloat(HiddenPulseAmountId, HiddenPulseAmount);
                    material.SetFloat(HiddenTremorHzId, HiddenTremorHz);
                    material.SetFloat(HiddenBlurMixId, HiddenBlurMix);
                    material.SetFloat(HiddenOutlineBlurPixelsId, HiddenOutlineBlurPixels);
                }
                supportsModified = revision >= 7f;
                if (supportsModified)
                {
                    modifiedFriendly = new Material(friendly) { name = "Clairvoyance modified friendly" };
                    modifiedHostile = new Material(hostile) { name = "Clairvoyance modified hostile" };
                    modifiedFriendly.SetFloat(ModifiedId, 1);
                    modifiedHostile.SetFloat(ModifiedId, 1);
                    modifiedArt = new Material(friendly) { name = "Clairvoyance angular artwork" };
                    modifiedArt.SetFloat(SpecialArtId, 1);
                    if (revision == StyleRevision)
                        log.LogInfo("[ClairvoyanceDepth] Style revision 8 loaded; visible and hidden angular creature outlines available.");
                    else log.LogWarning("[ClairvoyanceDepth] Style revision 7 loaded; hidden angular outlines remain active. Rebuild shader bundle for fragmented visible outlines.");
                }
                else log.LogWarning("[ClairvoyanceDepth] Style revision 6 loaded; normal outlines remain active. Rebuild shader bundle for angular creature outlines.");
            }
            catch (Exception e)
            {
                // A partially initialized material pair must never be selected.
                Dispose();
                log.LogWarning("[ClairvoyanceDepth] Bundle unavailable: " + e.Message);
            }
            return friendly && hostile;
        }

        internal static Color FactionTint(bool enemy)
            => enemy ? new Color(.73f,.34f,.34f,1f) : new Color(.26f,.68f,.60f,1f);

        internal static DepthTextureMode RequestDepth(DepthTextureMode mode) => mode | DepthTextureMode.Depth;

        internal void Attach(Camera target, bool debugLogging)
        {
            if (!target || target == depthOwner) return;
            Detach();
            depthOwner = target;
            originalMode = target.depthTextureMode;
            appliedMode = RequestDepth(originalMode);
            addedDepth = originalMode != appliedMode;
            target.depthTextureMode = appliedMode;
            if (!reportedCamera || debugLogging)
            {
                string message = "[ClairvoyanceDepth] camera=" + target.name + "; path=" + target.actualRenderingPath
                    + "; depth=" + target.depthTextureMode + "; graphics=" + SystemInfo.graphicsDeviceType
                    + "; reversedZ=" + SystemInfo.usesReversedZBuffer;
                if (!reportedCamera) log.LogInfo(message);
                else log.LogDebug(message);
                reportedCamera = true;
            }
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

        internal static (float Jitter, float Pulse, float Tremor) MotionStyle(bool reduced)
            => reduced ? (1.5f, .04f, .5f) : (HiddenJitterPixels, HiddenPulseAmount, HiddenTremorHz);

        internal void Begin(CommandBuffer buffer, Camera current, float strength, bool showClassification, bool reducedMotion)
        {
            float fade = Mathf.Clamp01(strength);
            classificationFrame = showClassification; modifiedFrame = false;
            maskWidth = current.pixelWidth; maskHeight = current.pixelHeight;
            // Independent materials avoid queued draw calls sharing a mutable
            // faction color. Update only once per camera/frame.
            float styleTime = Time.unscaledTime;
            Configure(friendly, fade, showClassification, styleTime, reducedMotion);
            Configure(hostile, fade, showClassification, styleTime, reducedMotion);
            if (supportsModified)
            {
                Configure(modifiedFriendly, fade, showClassification, styleTime, reducedMotion);
                Configure(modifiedHostile, fade, showClassification, styleTime, reducedMotion);
                Configure(modifiedArt, fade, showClassification, styleTime, reducedMotion);
            }
            // Separate color+depth target: only the closest creature fragment
            // at each pixel is stored. No writes to scene depth or native materials.
            buffer.GetTemporaryRT(MaskId, current.pixelWidth, current.pixelHeight, 24,
                FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
            buffer.SetRenderTarget(new RenderTargetIdentifier(MaskId));
            buffer.ClearRenderTarget(true, true, Color.clear);
        }

        private static void Configure(Material material, float fade, bool showClassification, float styleTime, bool reducedMotion)
        {
            var motion = MotionStyle(reducedMotion);
            material.SetFloat(HiddenJitterPixelsId, motion.Jitter);
            material.SetFloat(HiddenPulseAmountId, motion.Pulse);
            material.SetFloat(HiddenTremorHzId, motion.Tremor);
            material.SetFloat(AlphaId, fade * .65f);
            material.SetFloat(EffectStrengthId, fade);
            material.SetFloat(ShowClassificationId, showClassification ? 1f : 0f);
            material.SetFloat(StyleTimeId, styleTime);
        }

        internal void Draw(CommandBuffer buffer, Renderer renderer, int submesh, bool enemy, bool modified)
        {
            bool special = supportsModified && modified && !classificationFrame;
            modifiedFrame |= special;
            buffer.DrawRenderer(renderer, special ? (enemy ? modifiedHostile : modifiedFriendly)
                : (enemy ? hostile : friendly), submesh, 0);
        }

        internal void End(CommandBuffer buffer)
        {
            if (supportsModified) friendly.SetFloat(HasModifiedId, modifiedFrame ? 1f : 0f);
            if (!classificationFrame)
            {
                // Resolve the categorical point mask to ordinary premultiplied
                // RGBA before allowing any bilinear distortion or blur.
                buffer.GetTemporaryRT(HiddenStyleId, maskWidth, maskHeight, 0,
                    FilterMode.Bilinear, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
                buffer.Blit(new RenderTargetIdentifier(MaskId), new RenderTargetIdentifier(HiddenStyleId), friendly, HiddenStylePass);
                buffer.SetGlobalTexture(HiddenStyleId, new RenderTargetIdentifier(HiddenStyleId));
                if (modifiedFrame)
                {
                    buffer.GetTemporaryRT(ModifiedStyleId, maskWidth, maskHeight, 0,
                        FilterMode.Bilinear, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
                    buffer.Blit(new RenderTargetIdentifier(MaskId), new RenderTargetIdentifier(ModifiedStyleId), modifiedArt, HiddenStylePass);
                    buffer.SetGlobalTexture(ModifiedStyleId, new RenderTargetIdentifier(ModifiedStyleId));
                }
            }
            buffer.Blit(new RenderTargetIdentifier(MaskId), BuiltinRenderTextureType.CameraTarget, friendly, CompositePass);
            if (modifiedFrame) buffer.ReleaseTemporaryRT(ModifiedStyleId);
            if (!classificationFrame) buffer.ReleaseTemporaryRT(HiddenStyleId);
            buffer.ReleaseTemporaryRT(MaskId);
        }

        public void Dispose()
        {
            Detach();
            if (friendly) UnityEngine.Object.Destroy(friendly);
            if (hostile) UnityEngine.Object.Destroy(hostile);
            if (bundle) bundle.Unload(true);
            if (modifiedFriendly) UnityEngine.Object.Destroy(modifiedFriendly);
            if (modifiedHostile) UnityEngine.Object.Destroy(modifiedHostile);
            if (modifiedArt) UnityEngine.Object.Destroy(modifiedArt);
            friendly = hostile = modifiedFriendly = modifiedHostile = modifiedArt = null; bundle = null;
            supportsModified = false;
        }
    }
}
