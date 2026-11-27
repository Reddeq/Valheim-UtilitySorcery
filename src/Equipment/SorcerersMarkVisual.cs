using UnityEngine;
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
        private SorcerersMarkVisualConfig config;
        private MarkAbilityReactionConfig reactionConfig;
        private AbilityVisualReactionState reaction;
        private Player owner;
        private MarkVisualController state;
        private SorceryEffectConfig effects;
        private Texture2D activeTexture;
        private Renderer rune;
        private Renderer glow;
        private Transform glowTransform;
        private MaterialPropertyBlock properties;
        private Vector3 basePosition;
        private Vector3 baseScale;
        private Quaternion baseRotation;
        private bool visible = true;
        internal void SetVisible(bool value)
        {
            visible = value;
            if (rune) rune.enabled = visible && activeTexture != null;
            if (glow) glow.enabled = visible && activeTexture != null;
            // Hide or restore orbits in this callback, without waiting for LateUpdate.
            PassiveIndicators?.Render(visible);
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
            transform.localPosition = basePosition + WithoutBoneScale(config.Offset
                + Vector3.up * (wave * config.BobAmplitude.Value), parentScale);
            transform.localScale = WithoutBoneScale(baseScale * (config.Size.Value * config.MarkScale.Value * (1f + pulse)), parentScale);

            // Utils.GetMainCamera caches the camera in Valheim. No bone or scene search.
            // Missing camera is normal in transitions; keep a stable local orientation.
            var camera = Utils.GetMainCamera();
            transform.rotation = camera
                ? camera.transform.rotation * Quaternion.Euler(config.Rotation.Value)
                : (transform.parent ? transform.parent.rotation : Quaternion.identity)
                    * baseRotation * Quaternion.Euler(config.Rotation.Value);

            var tint = state != null ? state.Color(Time.time) : Color.Lerp(config.Color.Value, reactionFrame.ActiveColor, weight);
            var brightness = effects == null ? 1f : effects.BaseBrightness.Value * (state?.VisualBrightness(Time.time, effects.HoldBrightness.Value) ?? 1f);
            brightness *= Anomalies.AnomalyManager.Resonance(owner, Time.time);
            brightness *= Progression.OdinRitual.MarkGlow(owner);
            tint *= brightness;
            tint.a *= config.Color.Value.a;
            properties.SetColor(ColorId, tint);
            rune.SetPropertyBlock(properties);
            var boost = reactionConfig == null ? 1f : Mathf.Lerp(1f, reactionConfig.GlowMultiplier.Value, weight);
            tint.a *= config.GlowOpacity.Value * (1f + wave * config.PulseStrength.Value) * boost * (1f + pulse);
            properties.SetColor(ColorId, tint);
            glow.SetPropertyBlock(properties);
            glowTransform.localScale = Vector3.one * config.GlowScale.Value;
        }

        internal void ReleasePassiveIndicators()
        {
            PassiveIndicators?.Dispose();
            PassiveIndicators = null;
        }

        private void OnDisable() => reaction?.Clear();

        private void OnDestroy()
        {
            ReleasePassiveIndicators();
            // The controller owns this timeline. Deferred destruction of an old
            // visual must not clear a reaction already started on its replacement.
            reaction = null;
            reactionConfig = null;
            owner = null;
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
