using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // One successful Blink event drives both independent cosmetic systems.
    internal sealed class BlinkEffectsSystem : IDisposable
    {
        private readonly ModConfig config;
        private readonly AbilityRegistry abilities;
        private readonly ManualLogSource logger;
        private readonly BlinkAudioSystem audio;
        private readonly BlinkVfxSystem vfx;
        private bool disposed;
        internal float MaximumBlinkRange => Mathf.Max(config.BlinkBaseDistance.Value, config.BlinkMaxDistance.Value);
        internal float MaximumDefensiveRange
        {
            get
            {
                var defense = Abilities.Blink.DefensiveShiftService.Current?.Config;
                return defense == null ? 10 : Mathf.Max(defense.ActiveDefensiveShiftDistance.Value,
                    Mathf.Max(defense.PassiveDefensiveShiftMinDistance.Value, defense.PassiveDefensiveShiftMaxDistance.Value));
            }
        }

        internal BlinkEffectsSystem(ModConfig config, ManualLogSource logger, AbilityRegistry abilities)
        {
            this.config = config;
            this.abilities = abilities;
            this.logger = logger;
            audio = new BlinkAudioSystem(config, logger);
            vfx = new BlinkVfxSystem(config, logger);
            BlinkEffectsEmitter.System = this;
        }

        internal void AttachPlayer(Player player)
        {
            try { if (!disposed) BlinkEffectsEmitter.Attach(player); }
            catch (Exception exception) { logger.LogWarning("Blink effects receiver unavailable; gameplay is unaffected: " + exception); }
        }

        internal void Emit(Player player, Vector3 origin, Vector3 destination)
        {
            try
            {
                if (disposed || !PlayerAuthority.IsLocalOwner(player)) return;
                var emitter = BlinkEffectsEmitter.Attach(player);
                if (emitter) emitter.Broadcast(origin, destination);
            }
            catch (Exception exception) { logger.LogWarning("Blink effects event failed; cast succeeded: " + exception); }
        }

        internal void PlaySound(Vector3 origin)
        {
            if (!disposed) audio.PlayBlink(origin);
        }
        internal void EmitDefensive(Player player, Vector3 origin, Vector3 destination, bool passive)
        {
            try
            {
                if (disposed || !PlayerAuthority.IsLocalOwner(player)) return;
                BlinkEffectsEmitter.Attach(player)?.BroadcastDefensive(origin, destination, passive);
            }
            catch (Exception error) { logger.LogWarning("Defensive Shift effects failed; gameplay succeeded: " + error); }
        }
        internal void PlayDefensive(Player player, Vector3 origin, Vector3 destination, bool passive)
        {
            if (disposed) return;
            audio.PlayBlink(origin);
            vfx.PlayDefensive(origin, destination, passive);
            try
            {
                if (passive && player) player.GetComponent<SorceryFocusVisualController>()?.FlashPassiveShift();
                if (player && abilities.TryGet(ModConstants.BlinkId, out var ability))
                    player.GetComponent<SorceryFocusVisualController>()?.StartInstantAbilityVisual(ability.Definition);
            }
            catch (Exception error) { logger.LogWarning("Defensive Shift Mark reaction failed: " + error); }
        }
        // Deer Blink shares the player's sound asset, spatial playback and audio settings.
        internal void PlayCreatureBlink(Vector3 origin, Vector3 destination)
        {
            if (disposed) return;
            audio.PlayBlink(origin);
            vfx.PlayBlinkDepartureVfx(origin);
            vfx.PlayBlinkArrivalVfx(destination);
        }

        internal void Play(Player player, Vector3 origin, Vector3 destination)
        {
            if (disposed) return;
            // Each system contains its own failure handling; muted/missing audio
            // must not suppress VFX and failed VFX must not suppress the sound.
            audio.PlayBlink(origin);
            vfx.PlayBlinkDepartureVfx(origin);
            vfx.PlayBlinkArrivalVfx(destination);
            try
            {
                if (player && abilities.TryGet(ModConstants.BlinkId, out var ability))
                    player.GetComponent<SorceryFocusVisualController>()?.StartInstantAbilityVisual(ability.Definition);
            }
            catch (Exception exception) { logger.LogWarning("Mark ability reaction failed; Blink succeeded: " + exception); }

        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (BlinkEffectsEmitter.System == this) BlinkEffectsEmitter.System = null;
            foreach (var emitter in UnityEngine.Object.FindObjectsByType<BlinkEffectsEmitter>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                emitter.Detach();
                UnityEngine.Object.Destroy(emitter);
            }
            audio.Dispose();
            vfx.Dispose();
        }
    }
}
