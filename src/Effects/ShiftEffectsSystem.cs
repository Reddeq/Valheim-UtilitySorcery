using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // One successful Shift event drives both independent cosmetic systems.
    internal sealed class ShiftEffectsSystem : IDisposable
    {
        private readonly ModConfig config;
        private readonly AbilityRegistry abilities;
        private readonly ManualLogSource logger;
        private readonly ShiftAudioSystem audio;
        private readonly ShiftVfxSystem vfx;
        private bool disposed;
        internal float MaximumShiftRange => AbilityBalance.Calculate(AbilityIds.Shift, null, Progression.SorceryProgression.MaximumElementLevel, 0).Range;
        internal float MaximumDefensiveRange
        {
            get
            {
                var defense = Abilities.Shift.DefensiveShiftService.Current?.Config;
                return defense == null ? 10 : Mathf.Max(defense.ActiveDefensiveShiftDistance.Value,
                    Mathf.Max(defense.PassiveDefensiveShiftMinDistance.Value, defense.PassiveDefensiveShiftMaxDistance.Value));
            }
        }

        internal ShiftEffectsSystem(ModConfig config, ManualLogSource logger, AbilityRegistry abilities)
        {
            this.config = config;
            this.abilities = abilities;
            this.logger = logger;
            audio = new ShiftAudioSystem(config, logger);
            vfx = new ShiftVfxSystem(config, logger);
            ShiftEffectsEmitter.System = this;
        }

        internal void AttachPlayer(Player player)
        {
            try { if (!disposed) ShiftEffectsEmitter.Attach(player); }
            catch (Exception exception) { logger.LogWarning("Shift effects receiver unavailable; gameplay is unaffected: " + exception); }
        }

        internal void Emit(Player player, Vector3 origin, Vector3 destination, bool arrivalSound = false)
        {
            try
            {
                if (disposed || !PlayerAuthority.IsLocalOwner(player)) return;
                var emitter = ShiftEffectsEmitter.Attach(player);
                if (emitter) emitter.Broadcast(origin, destination, arrivalSound);
            }
            catch (Exception exception) { logger.LogWarning("Shift effects event failed; cast succeeded: " + exception); }
        }

        internal void PlaySound(Vector3 origin)
        {
            if (disposed) return;
            if (config.UseLegacyShiftEffects.Value) audio.PlayShift(origin);
            else audio.PlayRustle(origin);
        }

        internal void UpdateOffensiveAimSound() => audio.UpdateOffensiveAimSound();
        internal void StopOffensiveAimSound() => audio.StopOffensiveAimSound();

        internal void EmitDefensive(Player player, Vector3 origin, Vector3 destination, bool passive)
        {
            try
            {
                if (disposed || !PlayerAuthority.IsLocalOwner(player)) return;
                ShiftEffectsEmitter.Attach(player)?.BroadcastDefensive(origin, destination, passive);
            }
            catch (Exception error) { logger.LogWarning("Defensive Shift effects failed; gameplay succeeded: " + error); }
        }

        // Deer uses the original recording without the player-only boost.
        internal void PlayCreatureShift(Vector3 origin, Vector3 destination)
        {
            if (disposed) return;
            audio.PlayCreatureShift(origin);
            vfx.PlayShiftDepartureVfx(origin);
            vfx.PlayShiftArrivalVfx(destination);
        }

        // Shifted is not a legacy deer. Use the same spectral presentation as
        // current player Shift, with a creature-sized snapshot and spatial rustle.
        // Called synchronously before owner movement, while bones and skin
        // matrices still describe the departure pose. A failed movement cancels it.
        internal SpectralShiftVfx PrepareModifiedCreatureShift(Character creature, Vector3 origin, Vector3 destination)
        {
            if (disposed || !creature || ShiftVfxSystem.Headless || !config.ShiftVfxEnabled.Value) return null;
            try
            {
                var prepared = SpectralShiftVfx.PlayCreature(creature, origin, destination);
                if (prepared && !prepared.HasDeparture) { prepared.Cancel(); return null; }
                return prepared;
            }
            catch (Exception error) { logger.LogWarning("Creature Shift departure capture failed: " + error); return null; }
        }

        internal void PlayModifiedCreatureShift(Character creature, Vector3 origin, Vector3 destination, bool prepared = false)
        {
            if (disposed || !creature || ShiftVfxSystem.Headless) return;
            audio.PlayCreatureRustle(origin);
            if (prepared || !config.ShiftVfxEnabled.Value) return;
            try { SpectralShiftVfx.PlayCreature(creature, origin, destination); }
            catch (Exception error) { logger.LogWarning("Creature spectral Shift playback failed; Shift succeeded: " + error); }
        }

        internal void Play(Player player, Vector3 origin, Vector3 destination, bool passive = false)
        {
            if (disposed) return;
            // Each system contains its own failure handling; muted/missing audio
            // must not suppress VFX and failed VFX must not suppress the sound.
            PlaySound(origin);
            if (config.UseLegacyShiftEffects.Value)
            {
                vfx.PlayShiftDepartureVfx(origin);
                vfx.PlayShiftArrivalVfx(destination);
            }
            else if (config.ShiftVfxEnabled.Value && player && !ShiftVfxSystem.Headless)
            {
                try { SpectralShiftVfx.Play(player, origin, destination); }
                catch (Exception error) { logger.LogWarning("Spectral Shift playback failed; Shift succeeded: " + error); }
            }
            try
            {
                if (passive && player) player.GetComponent<SorcerersMarkVisualController>()?.FlashPassiveShift();
                if (player && abilities.TryGet(AbilityIds.Shift, out var ability))
                    player.GetComponent<SorcerersMarkVisualController>()?.StartInstantAbilityVisual(ability.Definition);
            }
            catch (Exception exception) { logger.LogWarning("Mark ability reaction failed; Shift succeeded: " + exception); }

        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (ShiftEffectsEmitter.System == this) ShiftEffectsEmitter.System = null;
            foreach (var emitter in UnityEngine.Object.FindObjectsByType<ShiftEffectsEmitter>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                emitter.Detach();
                UnityEngine.Object.Destroy(emitter);
            }
            audio.Dispose();
            vfx.Dispose();
            SpectralShiftVfx.Dispose();
        }
    }
}
