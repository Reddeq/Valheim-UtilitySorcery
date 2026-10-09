using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Cosmetic only. One component per locally instantiated rendering object;
    // equipment and remote Focus identity stay in the existing generic controller.
    [DisallowMultipleComponent]
    internal sealed class SorcerersMarkVisual : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private SorcerersMarkVisualConfig config;
        private MarkAbilityReactionConfig reactionConfig;
        private AbilityVisualReactionState reaction;
        private Player owner;
        private Renderer rune;
        private Renderer glow;
        private Transform glowTransform;
        private MaterialPropertyBlock properties;
        private Vector3 basePosition;
        private Vector3 baseScale;
        private Quaternion baseRotation;

        internal void Initialize(SorcerersMarkVisualConfig settings, MarkAbilityReactionConfig reactionConfig = null,
            Player owner = null, AbilityVisualReactionState reaction = null)
        {
            gameObject.name = nameof(SorcerersMarkVisual);
            config = settings;
            this.reactionConfig = reactionConfig;
            this.owner = owner;
            this.reaction = reaction;

            rune = transform.Find("RuneQuad").GetComponent<Renderer>();
            glowTransform = transform.Find("Glow");
            glow = glowTransform.GetComponent<Renderer>();
            properties = new MaterialPropertyBlock();
            basePosition = transform.localPosition;
            baseScale = transform.localScale;
            baseRotation = transform.localRotation;
            UpdateAppearance();
        }

        private void LateUpdate() => UpdateAppearance();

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
            transform.localPosition = basePosition + config.Offset.Value
                + Vector3.up * (wave * config.BobAmplitude.Value);
            transform.localScale = baseScale * (config.Size.Value * (1f + pulse));

            // Utils.GetMainCamera caches the camera in Valheim. No bone or scene search.
            // Missing camera is normal in transitions; keep a stable local orientation.
            var camera = Utils.GetMainCamera();
            transform.rotation = camera
                ? camera.transform.rotation * Quaternion.Euler(config.Rotation.Value)
                : (transform.parent ? transform.parent.rotation : Quaternion.identity)
                    * baseRotation * Quaternion.Euler(config.Rotation.Value);

            var tint = Color.Lerp(config.Color.Value, reactionFrame.ActiveColor, weight);
            properties.SetColor(ColorId, tint);
            rune.SetPropertyBlock(properties);
            var boost = reactionConfig == null ? 1f : Mathf.Lerp(1f, reactionConfig.GlowMultiplier.Value, weight);
            tint.a *= config.GlowOpacity.Value * (1f + wave * config.PulseStrength.Value) * boost * (1f + pulse);
            properties.SetColor(ColorId, tint);
            glow.SetPropertyBlock(properties);
            glowTransform.localScale = Vector3.one * config.GlowScale.Value;
        }

        private void OnDisable() => reaction?.Clear();

        private void OnDestroy()
        {
            // The controller owns this timeline. Deferred destruction of an old
            // visual must not clear a reaction already started on its replacement.
            reaction = null;
            reactionConfig = null;
            owner = null;
            properties?.Clear();
            properties = null;
            config = null;
            rune = null;
            glow = null;
            glowTransform = null;
        }
    }
}
