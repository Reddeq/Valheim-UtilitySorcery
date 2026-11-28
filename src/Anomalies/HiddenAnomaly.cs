using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private presentation only. The visual envelope does not change the
    // authoritative ticket, interaction point or radius. No light/collider/ZDO.
    internal sealed class HiddenAnomaly : IDisposable
    {
        private readonly SorceryParticles particles;
        private readonly Transform root;
        private readonly AnomalyRiftVisual rift;
        private ParticleSystem system;
        private float nextEmit;
        private static readonly Color Gold = new Color(1f, .82f, .47f, 1f);
        internal HiddenAnomaly(SorceryParticles particles, Transform root, ManualLogSource log)
        { this.particles = particles; this.root = root; rift = new AnomalyRiftVisual(root,log); }

        internal const float SightRadius = 30f;
        internal static bool VisibleAt(bool sight, float distance) => sight && distance >= 0f && distance <= SightRadius;

        internal void Tick(Vector3 center, bool visible, float distance)
        {
            if (!VisibleAt(visible,distance)) { Hide(); return; }
            bool full = rift.Tick(center,distance);
            if (!system) system = particles.Create(root, "PrivateHiddenAnomaly");
            if (!system || Time.unscaledTime < nextEmit) return;
            nextEmit = Time.unscaledTime + .075f;
            float t = Time.unscaledTime;
            // A few large inward sparks surround the continuous rift. Their
            // visibility is supplementary rather than the primary silhouette.
            for (int i = 0; i < (full?5:9); i++)
            {
                float a = t * 1.4f + i * Mathf.PI * 2f / (full?5:9);
                float y = Mathf.Sin(a * 1.7f + t * .45f) * .98f;
                float r = .55f + .27f * Mathf.Cos(y * 1.3f);
                var p = new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r);
                var tangent = new Vector3(-Mathf.Sin(a),.12f,Mathf.Cos(a));
                var velocity = -p*.75f+tangent*.55f;
                SorceryParticles.Emit(system,center+p,velocity,
                    new Color(1f,.88f,.58f,.95f),.7f,particles.RandomFloat(.085f,.17f));
            }
            var spark = particles.RandomDirection() * particles.RandomFloat(.45f,1.05f);
            spark.y *= 1.2f;
            SorceryParticles.Emit(system,center+spark,-spark*1.35f,
                new Color(1f,.97f,.83f,1f),.65f,.14f);
        }
        internal void Hide()
        {
            rift.Hide();
            if (system) particles.Release(system);
            system = null; nextEmit = 0f;
        }
        internal void Collapse(Vector3 center, Vector3 target)
        {
            Hide();
            var burst = particles.Create(root, "PrivateAnomalyCollapse");
            if (!burst) return;
            for (int i = 0; i < 80; i++)
            {
                var offset = particles.RandomDirection() * particles.RandomFloat(.1f,.85f);
                offset.y *= 1.35f;
                SorceryParticles.Emit(burst,center+offset,(target-center-offset)/.55f,
                    Gold,.6f,particles.RandomFloat(.07f,.18f));
            }
            UnityEngine.Object.Destroy(burst.gameObject,1f);
        }
        public void Dispose() { Hide(); rift.Dispose(); }
    }
}
