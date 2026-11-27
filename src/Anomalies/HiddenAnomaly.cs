using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private particle presentation only: no collider, light, ZNetView, item
    // or other world object. Invisible really means no emitted particles.
    internal sealed class HiddenAnomaly : IDisposable
    {
        private readonly SorceryParticles particles;
        private readonly Transform root;
        private ParticleSystem system;
        private float nextEmit;
        private static readonly Color Gold = new Color(1f, .82f, .47f, 1f);
        internal HiddenAnomaly(SorceryParticles particles, Transform root)
        { this.particles = particles; this.root = root; }
        internal void Tick(Vector3 center, bool visible)
        {
            if (!visible) { Hide(); return; }
            if (!system) system = particles.Create(root, "PrivateHiddenAnomaly");
            if (!system || Time.unscaledTime < nextEmit) return;
            nextEmit = Time.unscaledTime + .045f;
            float t = Time.time;
            // Three interwoven, slowly turning filaments and inward sparks.
            for (int i = 0; i < 9; i++)
            {
                float a = t * 1.8f + i * Mathf.PI * 2f / 9f;
                float r = .32f + .065f * Mathf.Sin(a * 3f + t);
                var p = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a * 2f + t * .6f) * .24f, Mathf.Sin(a) * r);
                p = Quaternion.Euler(22f, t * 15f, 18f) * p;
                SorceryParticles.Emit(system, center + p, -p * .6f, Gold, .42f, .065f);
            }
            var spark = particles.RandomDirection() * particles.RandomFloat(.25f, .54f);
            SorceryParticles.Emit(system, center + spark, -spark * 2f, new Color(1f, .95f, .75f), .45f, .09f);
        }
        internal void Hide()
        { if (system) particles.Release(system); system = null; }
        internal void Collapse(Vector3 center, Vector3 target)
        {
            Hide();
            var burst = particles.Create(root, "PrivateAnomalyCollapse");
            if (!burst) return;
            for (int i = 0; i < 48; i++)
            {
                var offset = particles.RandomDirection() * particles.RandomFloat(.05f, .38f);
                SorceryParticles.Emit(burst, center + offset, (target - center - offset) / .55f,
                    Gold, .6f, particles.RandomFloat(.04f, .1f));
            }
            UnityEngine.Object.Destroy(burst.gameObject, 1f);
        }
        public void Dispose() => Hide();
    }
}
