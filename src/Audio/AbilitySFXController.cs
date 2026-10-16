using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    internal sealed class AbilitySFXController : IDisposable
    {
        private readonly SorceryAudioRegistry registry;
        private readonly SorceryEffectConfig config;
        private readonly AudioSource source;
        private readonly AudioSource holdSource;
        private Player holdingPlayer;
        private Rigidbody heldBody;
        private float nextError;
        internal AbilitySFXController(SorceryAudioRegistry registry, SorceryEffectConfig config, GameObject owner)
        {
            this.registry = registry; this.config = config;
            // Keep feedback away from any filters attached to the plugin object.
            var sounds = new GameObject("SorceryAbilityFeedbackAudio");
            sounds.transform.SetParent(owner.transform, false);
            source = sounds.AddComponent<AudioSource>();
            holdSource = sounds.AddComponent<AudioSource>();
            ConfigureDrySource(source);
            ConfigureDrySource(holdSource);
            holdSource.loop = true;
            AbilityEffectEvents.Raised += OnEvent;
        }
        private static void ConfigureDrySource(AudioSource source)
        {
            source.playOnAwake = false; source.loop = false; source.spatialBlend = 0f;
            // New Unity sources participate in environmental reverb by default.
            // These supplied feedback clips must play dry, including inside buildings.
            source.outputAudioMixerGroup = null;
            source.bypassEffects = true;
            source.bypassListenerEffects = true;
            source.bypassReverbZones = true;
            source.reverbZoneMix = 0f;
            source.dopplerLevel = 0f;
            source.pitch = 1f;
        }
        private void OnEvent(AbilityEffectEvent message)
        {
            // UI feedback and errors belong exclusively to the initiating player.
            if (!message.Player || message.Player != Player.m_localPlayer) return;
            if (message.AbilityId == TelekinesisIds.Ability)
            {
                if (message.Kind == AbilityEffectKind.Grabbed) StartHolding(message.Player, message.Body);
                else if (message.Kind == AbilityEffectKind.Released || message.Kind == AbilityEffectKind.Thrown
                    || message.Kind == AbilityEffectKind.Interrupted || message.Kind == AbilityEffectKind.Deactivated) StopHolding();
            }
            if (message.Kind == AbilityEffectKind.Selected) StopHolding();
            string id;
            switch (message.Kind)
            {
                case AbilityEffectKind.Failed:
                    if (Time.unscaledTime < nextError) return;
                    nextError = Time.unscaledTime + 0.4f; id = ModConstants.AbilityErrorSound; break;
                case AbilityEffectKind.Selected: id = ModConstants.AbilitySwitchSound; break;
                case AbilityEffectKind.Grabbed: id = ModConstants.TelekinesisGrabSound; break;
                case AbilityEffectKind.Thrown: id = ModConstants.TelekinesisThrowSound; break;
                case AbilityEffectKind.Released: id = ModConstants.TelekinesisReleaseSound; break;
                default: return;
            }
            var clip = registry.Resolve(id);
            if (!source || !clip || config.Volume.Value <= 0f) return;
            // PlayOneShot stacks voices: the one-second error clip outlives its
            // 0.4-second cooldown and repeated presses produce delayed overlapping tails.
            // One feedback voice replaces the previous sound instead of accumulating it.
            source.Stop();
            source.clip = clip;
            source.volume = config.Volume.Value;
            source.Play();
        }
        private void StartHolding(Player player, Rigidbody body)
        {
            if (holdingPlayer == player && heldBody == body && holdSource && holdSource.isPlaying) return;
            StopHolding();
            var clip = registry.Resolve(ModConstants.TelekinesisLoopSound);
            if (!holdSource || !clip || !body) return;
            holdingPlayer = player;
            heldBody = body;
            holdSource.clip = clip;
            holdSource.volume = config.Volume.Value;
            holdSource.Play();
        }
        private void StopHolding()
        {
            if (holdSource) { holdSource.Stop(); holdSource.clip = null; }
            holdingPlayer = null;
            heldBody = null;
        }
        internal void Tick()
        {
            // Apply volume even when only a one-shot is playing, or no hold exists.
            if (source) source.volume = config.Volume.Value;
            // Events normally stop the loop. Guard destroyed Unity objects/world changes
            // too, including destruction before an end event can identify the player.
            if (!holdingPlayer) { if (!ReferenceEquals(holdingPlayer, null)) StopHolding(); return; }
            if (!heldBody || holdingPlayer != Player.m_localPlayer || !PlayerAuthority.IsLocalOwner(holdingPlayer)
                || holdingPlayer.IsDead() || holdingPlayer.IsTeleporting()) { StopHolding(); return; }
            if (holdSource) holdSource.volume = config.Volume.Value;
        }
        public void Dispose()
        {
            AbilityEffectEvents.Raised -= OnEvent;
            StopHolding();
            if (source) { source.Stop(); UnityEngine.Object.Destroy(source.gameObject); }
        }
    }
}
