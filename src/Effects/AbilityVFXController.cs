using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class AbilityVFXController : IDisposable
    {
        private readonly SorceryParticles particles;
        private readonly SorceryEffectConfig config;
        private readonly SorceryEffectRegistry registry;
        private readonly Transform root;
        private readonly List<ParticleSystem> bursts = new List<ParticleSystem>();
        internal AbilityVFXController(SorceryParticles particles, SorceryEffectConfig config, SorceryEffectRegistry registry, Transform root)
        { this.particles = particles; this.config = config; this.registry = registry; this.root = root; AbilityEffectEvents.Raised += OnEvent; }
        private void OnEvent(AbilityEffectEvent message)
        {
            if (message.Kind != AbilityEffectKind.Selected || !message.Player) return;
            var anchor = message.Player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            if (config.Particles.Value <= 0f) return;
            var origin = anchor ? anchor.position : message.Player.GetCenterPoint();
            ParticleSystem system = null;
            foreach (var candidate in bursts) if (candidate && candidate.particleCount == 0) { system = candidate; break; }
            if (!system)
            {
                // Hard global cap also bounds simultaneous rapid switches by many players.
                if (bursts.Count >= 16) system = bursts[0];
                else { system = particles.Create(root, "AbilitySwitchBurst"); if (system) bursts.Add(system); }
            }
            if (!system) return;
            system.Clear(); system.Play();
            var color = registry.Resolve(message.AbilityId)?.Primary ?? Color.white;
            var count = Mathf.RoundToInt(16 * config.Particles.Value);
            for (var i = 0; i < count; i++)
                SorceryParticles.Emit(system, origin, particles.RandomDirection() * particles.RandomFloat(0.25f, 0.6f), color, 0.4f, 0.035f);
        }
        public void Dispose()
        {
            AbilityEffectEvents.Raised -= OnEvent;
            foreach (var burst in bursts) if (burst) UnityEngine.Object.Destroy(burst.gameObject);
            bursts.Clear();
        }
    }
}
