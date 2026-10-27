using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Owned by the existing Mark visual, never a second character attachment.
    internal sealed class PassiveEffectOrbitController : IDisposable
    {
        private readonly List<PassiveEffectIndicator> indicators = new List<PassiveEffectIndicator>();
        private readonly Transform anchor;
        private readonly PassiveIndicatorConfig config;
        private readonly SorceryParticles particles;

        internal PassiveEffectOrbitController(Transform anchor, PassiveIndicatorConfig config, SorceryParticles particles)
        { this.anchor = anchor; this.config = config; this.particles = particles; }

        internal void SetState(string id, Color color, PassiveEffectState state)
        {
            foreach (var indicator in indicators)
                if (indicator.Id == id) { indicator.SetState(state); return; }
            if (state == PassiveEffectState.Disabled) return;
            var added = new PassiveEffectIndicator(id, color, particles.Create(anchor, id + "Orb"), particles, config);
            indicators.Add(added);
            added.SetState(state);
        }

        internal void Flash(string id)
        {
            foreach (var indicator in indicators)
                if (indicator.Id == id) { indicator.Flash(); return; }
        }

        internal void Render(bool visible = true)
        {
            var count = 0;
            foreach (var indicator in indicators)
                if (indicator.State != PassiveEffectState.Disabled) count++;
            var index = 0;
            foreach (var indicator in indicators)
            {
                var active = indicator.State != PassiveEffectState.Disabled;
                indicator.Render(anchor, visible && config.Enabled.Value && active,
                    active ? index++ * Mathf.PI * 2f / Mathf.Max(1, count) : 0f);
            }
        }

        public void Dispose()
        {
            foreach (var indicator in indicators) indicator.Dispose();
            indicators.Clear();
        }
    }
}
