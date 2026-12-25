using UnityEngine;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Effects;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Cosmetic only. One component per locally instantiated rendering object;
    // permanent ownership and remote state stay in the character controller.
    [DisallowMultipleComponent]
    internal sealed class SorcerersMarkVisual : MonoBehaviour
    {
        private static readonly int TextureId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        // Offensive-aim agitation: the urn pulses and trembles while the player holds
        // an offensive Shift aim. Purely cosmetic; driven only for the local owner.
        private const float AimPulseSpeed = 9f;         // ~1.4 Hz size/glow breathe
        private const float AimPulseScale = 0.15f;      // ±15% size/glow oscillation
        private const float AimShakeFrequency = 24f;    // tremble noise speed
        private const float AimShakeAmplitude = 0.025f; // metres per axis
        private const float AimShakeAngle = 3f;         // degrees per axis
        private SorcerersMarkVisualConfig config;
        private MarkAbilityReactionConfig reactionConfig;
        private AbilityVisualReactionState reaction;
        private Player owner;
        private MarkVisualController state;
        private SorceryEffectConfig effects;
        private Texture2D activeTexture;
        private MarkRuneManager knowledgeRunes;
        private ArcaneKnowledgeReceiptFx knowledgeReceipt;
        private readonly Vector3[] tetherRoots = new Vector3[TelekinesisRuneBraidGeometry.StrandCount];
        private bool tetherRootsValid;

        internal bool TryGetTetherRoots(Vector3[] worldRoots, out float runeSize)
        {
            runeSize = 0f;
            if (!visible || !rune || !rune.enabled || !tetherRootsValid
                || worldRoots == null || worldRoots.Length < tetherRoots.Length) return false;
            var plane = rune.transform;
            for (var i = 0; i < tetherRoots.Length; i++)
                worldRoots[i] = plane.TransformPoint(tetherRoots[i] + Vector3.back * 0.002f);
            runeSize = Mathf.Max(plane.TransformVector(Vector3.right).magnitude, plane.TransformVector(Vector3.up).magnitude);
            return true;
        }
        private Renderer rune;
        private Renderer glow;
        private Transform glowTransform;
        private MaterialPropertyBlock properties;
        private Vector3 basePosition;
        private Vector3 baseScale;
        private Quaternion baseRotation;
        private bool visible = true;
        private AbilityController aimController;
        private MarkContextSymbol primaryContext, alternativeContext, holdContext;
        private AbilityContextPreview contextPreview;
        private string contextAbility;
        private float nextContext, contextBrightness = 1f;
        private float contextBrightnessFrom = 1f, contextBrightnessTarget = 1f, contextBrightnessStart;
        private bool contextFailed;
        internal void InitializeContext(MarkRuneManager runes)
        {
            knowledgeRunes = runes;
            if (!owner || owner != Player.m_localPlayer) return;
            primaryContext = new MarkContextSymbol(transform.Find("ContextPrimary").GetComponent<Renderer>(), runes, MarkContextSlot.Primary);
            alternativeContext = new MarkContextSymbol(transform.Find("ContextAlternative").GetComponent<Renderer>(), runes, MarkContextSlot.Alternative);
            holdContext = new MarkContextSymbol(transform.Find("ContextHold").GetComponent<Renderer>(), runes, MarkContextSlot.Hold);
        }

        private float UpdateContext()
        {
            if (primaryContext == null || reactionConfig == null) return 1f;
            if (!aimController && owner) aimController = owner.GetComponent<AbilityController>();
            bool allowed = false;
            try
            {
                allowed = !contextFailed && visible && owner == Player.m_localPlayer && aimController
                    && reactionConfig.ContextEnabled.Value && aimController.ContextActivityAvailable(reactionConfig.ContextSeconds.Value, reactionConfig.ContextUseActivityTimer.Value);
                var now = Time.unscaledTime;
                if (!allowed) { contextPreview = default; contextAbility = null; nextContext = 0f; }
                else if (now >= nextContext || contextAbility != aimController.SelectedAbilityId)
                {
                    if (contextAbility != aimController.SelectedAbilityId)
                    { primaryContext.Hide(); alternativeContext.Hide(); holdContext.Hide(); }
                    contextAbility = aimController.SelectedAbilityId;
                    nextContext = now + 1f / reactionConfig.ContextHz.Value;
                    contextPreview = aimController.PreviewContext();
                }
            }
            catch (System.Exception exception)
            {
                // Optional cosmetic feature must never break the existing Mark or casts.
                contextFailed = true; allowed = false; contextPreview = default;
                Debug.LogWarning("Utility Sorcery context preview disabled for this Mark: " + exception);
            }
            // A held ability may have a nonzero reaction weight for its entire lifetime.
            // Only a short flash/error suppresses the symbols; sustained use must show suspension.
            var transient = state?.HasTransient(Time.time) == true;
            // Losing activity requests a normal fade-out rather than abruptly hiding the slots.
            // Hidden marks, disable, and explicit error/flash still hide immediately.
            var canRender = !contextFailed && visible && owner == Player.m_localPlayer
                && reactionConfig.ContextEnabled.Value && !transient && knowledgeReceipt?.Active != true;
            primaryContext.Render(contextPreview.Primary, reactionConfig, canRender);
            alternativeContext.Render(contextPreview.Alternative, reactionConfig, canRender);
            holdContext.Render(contextPreview.Hold, reactionConfig, canRender);
            var target = !allowed ? 1f : contextPreview.Active ? reactionConfig.ActiveBrightness.Value
                : contextPreview.Ready ? reactionConfig.ReadyBrightness.Value : 1f;
            if (contextBrightnessTarget != target)
            {
                contextBrightnessFrom = contextBrightness;
                contextBrightnessTarget = target;
                contextBrightnessStart = Time.unscaledTime;
            }
            contextBrightness = Mathf.Lerp(contextBrightnessFrom, contextBrightnessTarget,
                Mathf.Clamp01((Time.unscaledTime - contextBrightnessStart) / reactionConfig.ContextFade.Value));
            return transient ? 1f : contextBrightness;
        }
        internal void SetVisible(bool value)
        {
            visible = value;
            if (rune) rune.enabled = visible && activeTexture != null;
            if (glow) glow.enabled = visible && activeTexture != null;
            // Hide or restore orbits in this callback, without waiting for LateUpdate.
            PassiveIndicators?.Render(visible);
            if (!visible) { knowledgeReceipt?.Clear(); primaryContext?.Hide(); alternativeContext?.Hide(); holdContext?.Hide(); }
        }
        internal bool TryShowKnowledge(long amount)
        {
            if (!isActiveAndEnabled || !visible || !rune || !glow || !activeTexture || !owner || owner != Player.m_localPlayer
                || owner.IsDead() || knowledgeRunes == null) return false;
            if (knowledgeReceipt == null)
                knowledgeReceipt = new ArcaneKnowledgeReceiptFx(transform, rune, glow, knowledgeRunes.ResolveKnowledge());
            return knowledgeReceipt.Begin(amount);
        }

        internal PassiveEffectOrbitController PassiveIndicators { get; private set; }
        internal void InitializePassiveIndicators(PassiveIndicatorConfig settings, SorceryParticles particles)
        {
            PassiveIndicators?.Dispose();
            PassiveIndicators = new PassiveEffectOrbitController(transform, settings, particles);
        }

        internal void Initialize(SorcerersMarkVisualConfig settings, MarkAbilityReactionConfig reactionConfig = null,
            Player owner = null, AbilityVisualReactionState reaction = null, MarkVisualController state = null, SorceryEffectConfig effects = null)
        {
            gameObject.name = nameof(SorcerersMarkVisual);
            config = settings;
            this.reactionConfig = reactionConfig;
            this.owner = owner;
            this.reaction = reaction;
            this.state = state;
            this.effects = effects;

            rune = transform.Find("RuneQuad").GetComponent<Renderer>();
            glowTransform = transform.Find("Glow");
            glow = glowTransform.GetComponent<Renderer>();
            properties = new MaterialPropertyBlock();
            basePosition = transform.localPosition;
            baseScale = transform.localScale;
            baseRotation = transform.localRotation;
            UpdateAppearance();
        }

        internal void SetRune(Texture2D texture)
        {
            if (activeTexture == texture && rune.enabled == (visible && texture != null)) return;
            if (activeTexture != texture)
            {
                tetherRootsValid = false;
                if (texture && texture.isReadable && texture.name == ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.TelekinesisRune)
                {
                    try { tetherRootsValid = TelekinesisRuneBraidGeometry.FindRoots(texture.GetPixels32(), texture.width, texture.height, tetherRoots); }
                    catch (System.Exception) { tetherRootsValid = false; } // Cosmetic fallback to center.
                }
            }
            activeTexture = texture;
            rune.enabled = glow.enabled = visible && texture != null;
            if (texture) properties.SetTexture(TextureId, texture);
            UpdateAppearance();
        }

        private static Vector3 WithoutBoneScale(Vector3 value, Vector3 scale) => new Vector3(
            value.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            value.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            value.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));

        private void LateUpdate()
        {
            UpdateAppearance();
            PassiveIndicators?.Render(visible);
        }

        private void UpdateAppearance()
        {
            if (config == null || !rune || !glow) return;
            var reactionFrame = default(AbilityVisualReactionFrame);
            if (reaction != null)
            {
                if (reactionConfig == null || !reactionConfig.Enabled.Value || (owner && owner.IsDead())) reaction.Clear();
                else reactionFrame = reaction.Sample(Time.time);
            }
            var weight = reactionFrame.Weight;
            var pulse = reactionConfig == null ? 0f
                : Mathf.Sin(Time.time * Mathf.PI * 2f * reactionConfig.PulseSpeed.Value)
                    * reactionConfig.PulseScale.Value * weight;
            var phase = Time.time * (Mathf.PI * 2f / Mathf.Max(0.5f, config.BobPeriod.Value));
            var wave = Mathf.Sin(phase);
            // Player.prefab's Armature is scaled 100, then Visual by 0.95. Config uses metres,
            // in the verified Spine2 axes, so compensate inherited scale for both offset and size.
            var parentScale = transform.parent ? transform.parent.lossyScale : Vector3.one;
            // While holding an offensive Shift aim the urn pulses and trembles noticeably.
            var aiming = OffensiveAiming();
            var aimPulse = aiming ? AimPulse(Time.time) : 0f;
            var aimShake = aiming ? AimTrembleOffset(Time.time) : Vector3.zero;
            transform.localPosition = basePosition + WithoutBoneScale(config.Offset
                + Vector3.up * (wave * config.BobAmplitude.Value) + aimShake, parentScale);
            transform.localScale = WithoutBoneScale(baseScale * (config.Size.Value * config.MarkScale.Value * (1f + pulse + aimPulse)), parentScale);

            // Utils.GetMainCamera caches the camera in Valheim. No bone or scene search.
            // Missing camera is normal in transitions; keep a stable local orientation.
            var camera = Utils.GetMainCamera();
            transform.rotation = camera
                ? camera.transform.rotation * Quaternion.Euler(config.Rotation.Value)
                : (transform.parent ? transform.parent.rotation : Quaternion.identity)
                    * baseRotation * Quaternion.Euler(config.Rotation.Value);
            if (aiming) transform.rotation *= Quaternion.Euler(AimTrembleEuler(Time.time));

            var tint = state != null ? state.Color(Time.time) : Color.Lerp(config.Color.Value, reactionFrame.ActiveColor, weight);
            var brightness = effects == null ? 1f : effects.BaseBrightness.Value * (state?.VisualBrightness(Time.time, effects.HoldBrightness.Value) ?? 1f);
            // Take the maximum rather than stacking with the existing hold/flash timeline.
            var context = UpdateContext();
            if (context > 1f) brightness = Mathf.Max(brightness, (effects?.BaseBrightness.Value ?? 1f) * context);
            brightness *= Anomalies.AnomalyManager.Resonance(owner, Time.time);
            brightness *= Progression.OdinRitual.MarkGlow(owner);
            tint *= brightness;
            tint.a *= config.Color.Value.a;
            var knowledgeBlend = knowledgeReceipt?.Render(visible && owner && owner == Player.m_localPlayer && !owner.IsDead(),
                config.Color.Value.a) ?? 0f;
            // Do not change activeTexture, state or tether roots while showing the receipt.
            tint.a *= 1f - knowledgeBlend;
            properties.SetColor(ColorId, tint);
            rune.SetPropertyBlock(properties);
            var boost = reactionConfig == null ? 1f : Mathf.Lerp(1f, reactionConfig.GlowMultiplier.Value, weight);
            tint.a *= config.GlowOpacity.Value * (1f + wave * config.PulseStrength.Value) * boost * (1f + pulse + aimPulse);
            properties.SetColor(ColorId, tint);
            glow.SetPropertyBlock(properties);
            glowTransform.localScale = Vector3.one * config.GlowScale.Value;
        }

        // Local-owner offensive aim detection; cache the controller to avoid a per-frame lookup.
        private bool OffensiveAiming()
        {
            if (!owner || owner != Player.m_localPlayer) return false;
            if (!aimController) aimController = owner.GetComponent<AbilityController>();
            return aimController && aimController.OffensiveAimActive;
        }
        // Pure agitation math for the managed checks. Managed sine-sum noise only
        // (Mathf.PerlinNoise / Quaternion.Euler are native ECalls); bounded by the
        // coefficient sum 0.5 + 0.3 + 0.2 = 1.
        private static float Shake(float t, float seed)
            => Mathf.Sin(t + seed) * .5f + Mathf.Sin(t * 2.13f + seed * 1.7f) * .3f + Mathf.Sin(t * 4.7f + seed * .31f) * .2f;
        internal static float AimPulse(float time) => Mathf.Sin(time * AimPulseSpeed) * AimPulseScale;
        internal static Vector3 AimTrembleOffset(float time)
        {
            var f = time * AimShakeFrequency;
            return new Vector3(Shake(f, 17.3f), Shake(f, 31.7f), Shake(f, 53.1f)) * AimShakeAmplitude;
        }
        internal static Vector3 AimTrembleEuler(float time)
        {
            var f = time * AimShakeFrequency;
            return new Vector3(Shake(f, 91.2f), Shake(f, 13.5f), Shake(f, 7.7f)) * AimShakeAngle;
        }
        internal void ReleasePassiveIndicators()
        {
            PassiveIndicators?.Dispose();
            PassiveIndicators = null;
        }

        private void OnDisable() { reaction?.Clear(); knowledgeReceipt?.Clear(); }

        private void OnDestroy()
        {
            ReleasePassiveIndicators();
            knowledgeReceipt?.Dispose(); knowledgeReceipt = null; knowledgeRunes = null;
            // The controller owns this timeline. Deferred destruction of an old
            // visual must not clear a reaction already started on its replacement.
            reaction = null;
            reactionConfig = null;
            owner = null;
            aimController = null;
            state = null;
            effects = null;
            properties?.Clear();
            properties = null;
            config = null;
            activeTexture = null;
            rune = null;
            glow = null;
            glowTransform = null;
        }
    }
}
