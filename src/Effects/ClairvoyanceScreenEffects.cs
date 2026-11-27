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
        private ConfigEntry<bool> effectEnabled;
        private ConfigEntry<float> saturation, vignette, transition;
        private ManualLogSource log;
        private GameCamera cameraOwner;
        private PostProcessingBehaviour post;
        private PostProcessingProfile profile;
        private float blend;
        private float baseSaturation, appliedSaturation, baseIntensity, appliedIntensity,
            baseSmoothness, appliedSmoothness;
        private bool baseColorOn, appliedColorOn, baseVignetteOn, appliedVignetteOn;
        private bool ownsColor, ownsVignette, warned;
        private VignetteModel.Settings originalVignette, lastVignette;

        internal void Initialize(ConfigFile config, ManualLogSource logger)
        {
            log = logger;
            var section = SorceryConfigSections.ClairvoyanceEffects;
            effectEnabled = config.Bind(section, "VisualEnabled", true, "Enable local Clairvoyance camera effects.");
            saturation = Number(config, section, "Saturation", .65f, "Fraction of the original world color saturation retained.");
            vignette = Number(config, section, "VignetteIntensity", .25f, "Soft vignette strength at full activation.");
            transition = config.Bind(section, "TransitionSeconds", 1.5f,
                new ConfigDescription("Clairvoyance visual and audio transition duration in seconds.", new AcceptableValueRange<float>(.1f, 5f)));
        }

        private static ConfigEntry<float> Number(ConfigFile config, string section, string name, float value, string description) =>
            config.Bind(section, name, value, new ConfigDescription(description, new AcceptableValueRange<float>(0f, 1f)));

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
                || player.IsDead() || player.IsTeleporting() || !camera)
            { ResetEffects(); return; }
            if (cameraOwner != camera)
            {
                Restore();
                cameraOwner = camera;
                post = camera.GetComponent<PostProcessingBehaviour>();
                if (!post) post = camera.GetComponentInChildren<PostProcessingBehaviour>();
            }
            var active = effectEnabled.Value && (ClairvoyanceSession.IsActive(player) || Progression.OdinRitual.Atmosphere || Progression.OdinRitual.Preview(player));
            blend = Mathf.MoveTowards(blend, active ? 1f : 0f, Time.unscaledDeltaTime / transition.Value);
            if (blend <= 0f) { Restore(); return; }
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
                ApplyColor(strength);
                ApplyVignette(strength);
            }
            catch (System.Exception error)
            {
                Restore();
                if (!warned) { warned = true; log.LogWarning("Clairvoyance post-processing unavailable: " + error.Message); }
            }
        }

        private void ApplyColor(float strength)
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
            var value = Saturation(baseColorOn ? baseSaturation : 1f, saturation.Value, strength);
            if (saturation.Value >= 1f) value = baseSaturation;
            if (settings.basic.saturation != value)
            {
                settings.basic.saturation = value;
                model.settings = settings;
            }
            appliedSaturation = value;
            appliedColorOn = baseColorOn || saturation.Value < 1f;
            if (model.enabled != appliedColorOn) model.enabled = appliedColorOn;
        }

        private void ApplyVignette(float strength)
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
            if (!baseVignetteOn && vignette.Value > 0f)
            {
                desired.mode = VignetteModel.Mode.Classic;
                desired.color = Color.black;
                desired.center = new Vector2(.5f, .5f);
            }
            desired.intensity = vignette.Value > 0f
                ? Vignette(baseVignetteOn ? baseIntensity : 0f, vignette.Value, strength) : baseIntensity;
            desired.smoothness = vignette.Value > 0f
                ? Mathf.Lerp(baseSmoothness, Mathf.Max(baseSmoothness, .65f), strength) : baseSmoothness;
            if (!desired.Equals(settings)) model.settings = desired;
            lastVignette = desired;
            appliedIntensity = desired.intensity;
            appliedSmoothness = desired.smoothness;
            appliedVignetteOn = baseVignetteOn || vignette.Value > 0f;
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
        private void ResetEffects() { Restore(); blend = 0f; cameraOwner = null; post = null; }
        private void OnDisable() => ResetEffects();
        private void OnDestroy() => ResetEffects();
    }
}
