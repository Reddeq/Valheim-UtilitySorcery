using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.PostProcessing;

namespace ReddeqsUtilitySorcery.Effects
{
    // Client-only native camera post-processing. Do not edit the game's
    // permanent settings, HUD, render pipeline or other post-processing effects.
    internal sealed class ClairvoyanceScreenEffects : MonoBehaviour
    {
        private TuningValue<bool> effectEnabled;
        private TuningValue<float> saturation, vignette, transition;
        private ConfigEntry<bool> reduceEffects;
        private ManualLogSource log;
        private GameCamera cameraOwner;
        private PostProcessingBehaviour post;
        private PostProcessingProfile profile;
        private float blend, ritualBlend;
        private float baseSaturation, appliedSaturation, baseIntensity, appliedIntensity,
            baseSmoothness, appliedSmoothness;
        private bool baseColorOn, appliedColorOn, baseVignetteOn, appliedVignetteOn;
        private bool ownsColor, ownsVignette, warned;
        private VignetteModel.Settings originalVignette, lastVignette;

        internal void Initialize(ConfigFile config, ManualLogSource logger)
        {
            log = logger;
            effectEnabled = new TuningValue<bool>(true);
            saturation = new TuningValue<float>(.65f);
            vignette = new TuningValue<float>(.25f);
            transition = new TuningValue<float>(1.5f);
            reduceEffects = ConfigBindings.ReduceScreenEffects(config);
        }

        internal static float Saturation(float baseline, float retained, float strength) =>
            baseline * (1f - (1f - retained) * strength);

        internal static float Vignette(float baseline, float intensity, float strength) =>
            baseline + (System.Math.Max(baseline, intensity) - baseline) * strength;

        private void LateUpdate()
        {
            if (effectEnabled == null) return;
            var player = Player.m_localPlayer;
            var camera = GameCamera.instance;
            // Do not carry a fading profile across worlds, character death or cameras.
            if (!PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.IsTeleporting() || player.InCutscene() || !camera)
            { ResetEffects(); return; }
            if (cameraOwner != camera)
            {
                Restore();
                cameraOwner = camera;
                post = camera.GetComponent<PostProcessingBehaviour>();
                if (!post) post = camera.GetComponentInChildren<PostProcessingBehaviour>();
            }
            // The free sight preview has a softer visual exit, without reducing
            // the ten-second perception grant or changing ordinary ability fades.
            float sightTarget = effectEnabled.Value
                ? (ClairvoyanceSession.IsActive(player) ? 1f : Progression.OdinRitual.PreviewVisualStrength(player)) : 0f;
            float ritualTarget = effectEnabled.Value ? Progression.OdinRitual.AtmosphereStrength : 0f;
            float studyStrength = effectEnabled.Value ? Anomalies.AnomalyRuneVision.AtmosphereStrength : 0f;
            if (reduceEffects.Value) { sightTarget *= .35f; ritualTarget *= .35f; }
            var active = sightTarget > 0f || ritualTarget > 0f || studyStrength > 0f;
            blend = Mathf.MoveTowards(blend, sightTarget, Time.unscaledDeltaTime / transition.Value);
            ritualBlend = Mathf.MoveTowards(ritualBlend, ritualTarget, Time.unscaledDeltaTime / 0.65f);
            if (blend <= 0f && ritualBlend <= 0f && studyStrength <= 0f) { Restore(); return; }
            if (!post || !post.isActiveAndEnabled || !post.profile)
            {
                Restore();
                if (active && !warned)
                {
                    warned = true;
                    log.LogWarning("Clairvoyance camera effects unavailable: no active native post-processing profile.");
                }
                return;
            }
            if (profile != post.profile) { Restore(); profile = post.profile; }
            var strength = Mathf.SmoothStep(0f, 1f, blend);
            try
            {
                ApplyColor(strength, Mathf.Max(ritualBlend, studyStrength));
                ApplyVignette(strength, Mathf.Max(ritualBlend, studyStrength));
            }
            catch (System.Exception error)
            {
                Restore();
                if (!warned) { warned = true; log.LogWarning("Clairvoyance post-processing unavailable: " + error.Message); }
            }
        }

        private void ApplyColor(float strength, float ritualStrength)
        {
            var model = profile.colorGrading;
            if (model == null) return;
            var settings = model.settings;
            if (!ownsColor)
            {
                baseColorOn = appliedColorOn = model.enabled;
                baseSaturation = appliedSaturation = settings.basic.saturation;
                ownsColor = true;
            }
            // Respect live settings changes instead of multiplying the already
            // attenuated value or restoring stale snapshots over unrelated edits.
            if (settings.basic.saturation != appliedSaturation) baseSaturation = settings.basic.saturation;
            if (model.enabled != appliedColorOn) baseColorOn = model.enabled;
            // Ritual color grading is intentionally much stronger than normal sight.
            float retained = Mathf.Min(Mathf.Lerp(1f, saturation.Value, strength), Mathf.Lerp(1f, .18f, ritualStrength));
            var value = (baseColorOn ? baseSaturation : 1f) * retained;
            if (retained >= 1f) value = baseSaturation;
            if (settings.basic.saturation != value)
            {
                settings.basic.saturation = value;
                model.settings = settings;
            }
            appliedSaturation = value;
            appliedColorOn = baseColorOn || retained < 1f;
            if (model.enabled != appliedColorOn) model.enabled = appliedColorOn;
        }

        private void ApplyVignette(float strength, float ritualStrength)
        {
            var model = profile.vignette;
            if (model == null) return;
            var settings = model.settings;
            if (!ownsVignette)
            {
                originalVignette = lastVignette = settings;
                baseVignetteOn = appliedVignetteOn = model.enabled;
                baseIntensity = appliedIntensity = settings.intensity;
                baseSmoothness = appliedSmoothness = settings.smoothness;
                ownsVignette = true;
            }
            if (settings.intensity != appliedIntensity) baseIntensity = settings.intensity;
            if (settings.smoothness != appliedSmoothness) baseSmoothness = settings.smoothness;
            if (model.enabled != appliedVignetteOn) baseVignetteOn = model.enabled;
            // Do not replace another mod's custom masked vignette.
            if (baseVignetteOn && settings.mode != VignetteModel.Mode.Classic) return;
            var desired = settings;
            float target = Mathf.Max(vignette.Value * strength, .48f * ritualStrength);
            float weight = Mathf.Max(strength, ritualStrength);
            bool enabled = target > 0f;
            if (!baseVignetteOn && enabled)
            {
                desired.mode = VignetteModel.Mode.Classic;
                desired.color = Color.black;
                desired.center = new Vector2(.5f, .5f);
            }
            float baseline = baseVignetteOn ? baseIntensity : 0f;
            // Blend each effect independently, retaining the native vignette.
            desired.intensity = enabled ? Mathf.Max(Vignette(baseline, vignette.Value, strength),
                Vignette(baseline, .48f, ritualStrength)) : baseIntensity;
            desired.smoothness = enabled
                ? Mathf.Lerp(baseSmoothness, Mathf.Max(baseSmoothness, .65f), weight) : baseSmoothness;
            if (!desired.Equals(settings)) model.settings = desired;
            lastVignette = desired;
            appliedIntensity = desired.intensity;
            appliedSmoothness = desired.smoothness;
            appliedVignetteOn = baseVignetteOn || enabled;
            if (model.enabled != appliedVignetteOn) model.enabled = appliedVignetteOn;
        }

        private void Restore()
        {
            if (profile)
            {
                if (ownsColor && profile.colorGrading != null)
                {
                    var model = profile.colorGrading;
                    var settings = model.settings;
                    if (settings.basic.saturation == appliedSaturation && settings.basic.saturation != baseSaturation)
                    { settings.basic.saturation = baseSaturation; model.settings = settings; }
                    if (model.enabled == appliedColorOn && model.enabled != baseColorOn) model.enabled = baseColorOn;
                }
                if (ownsVignette && profile.vignette != null)
                {
                    var model = profile.vignette;
                    var settings = model.settings;
                    if (settings.intensity == appliedIntensity) settings.intensity = baseIntensity;
                    if (settings.smoothness == appliedSmoothness) settings.smoothness = baseSmoothness;
                    if (settings.mode == lastVignette.mode) settings.mode = originalVignette.mode;
                    if (settings.color == lastVignette.color) settings.color = originalVignette.color;
                    if (settings.center == lastVignette.center) settings.center = originalVignette.center;
                    if (!settings.Equals(model.settings)) model.settings = settings;
                    if (model.enabled == appliedVignetteOn && model.enabled != baseVignetteOn) model.enabled = baseVignetteOn;
                }
            }
            ownsColor = ownsVignette = false;
            profile = null;
        }
        private void ResetEffects() { Restore(); blend = ritualBlend = 0f; cameraOwner = null; post = null; }
        private void OnDisable() => ResetEffects();
        private void OnDestroy() => ResetEffects();
    }
}
