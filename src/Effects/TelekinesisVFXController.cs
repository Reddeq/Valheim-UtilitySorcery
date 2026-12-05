using System;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class TelekinesisVFXController : IDisposable
    {
        private readonly SorceryParticles particles;
        private readonly SorceryEffectConfig config;
        private readonly AbilityEffectDefinition palette;
        private readonly Player player;
        private readonly SorcerersMarkVisualController mark;
        private readonly ParticleSystem stream, trail;
        private readonly TelekinesisEnergyTether tether;
        private readonly TelekinesisObjectWrap wrap;
        private readonly TelekinesisRuneBraid braid;
        private readonly ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[128];
        private readonly Rigidbody body;
        private SurfaceGlowSystem.Handle overlay;
        private float started, endedAt, emission, sparks;
        private bool ending, thrown, disposed;
        private readonly bool preparing;
        internal Rigidbody Body => body;
        internal bool Finished => ending && Time.time >= endedAt + 0.9f;
        internal TelekinesisVFXController(Player player, Rigidbody body, SorceryParticles particles,
            SorceryEffectConfig config, AbilityEffectDefinition palette, Transform root, bool preparing = false)
        {
            this.particles = particles; this.body = body; this.config = config; this.palette = palette;
            this.player = player; this.preparing = preparing;
            mark = player.GetComponent<SorcerersMarkVisualController>();
            started = Time.time;
            try
            {
                if (!preparing)
                {
                    stream = particles.Create(root, "TelekinesisStream");
                    tether = new TelekinesisEnergyTether(particles, root, palette);
                    wrap = new TelekinesisObjectWrap(body, particles, root, palette);
                    braid = new TelekinesisRuneBraid(particles, root, palette);
                }
                trail = particles.Create(root, "TelekinesisThrowTrail");
                overlay = SurfaceGlowSystem.Current?.Begin(body.gameObject);
            }
            catch { Dispose(); throw; }
        }
        internal void End(bool wasThrown)
        {
            if (ending) return;
            ending = true; thrown = wasThrown; endedAt = Time.time;
            overlay?.End(wasThrown); overlay = null;
            if (stream) stream.Clear();
            if (wasThrown && tether != null && tether.HasCurve && trail && config.Particles.Value > 0f)
            {
                for (var i = 0; i < 16; i++)
                {
                    var t = (i + 1f) / 17f * tether.VisibleFraction;
                    SorceryParticles.Emit(trail, tether.Sample(t), particles.RandomDirection() * 1.2f,
                        palette.Primary, particles.RandomFloat(0.18f, 0.35f), particles.RandomFloat(0.035f, 0.075f));
                }
            }
            if (wasThrown && config.TelekinesisObjectWrapEnabled.Value && config.Particles.Value > 0f)
                wrap?.Burst(trail);
            emission = 0f;
        }
        internal void QuickEnd()
        {
            overlay?.End(true, true); overlay = null;
            End(true);
            if (trail && body)
                for (var i = 0; i < 12; i++) SorceryParticles.Emit(trail, body.worldCenterOfMass, Vector3.zero, palette.Primary, 0.2f, 0.08f);
        }
        internal void Tick()
        {
            if (!body || !player || player.IsDead() || player.IsTeleporting()) End(false);
            var amount = config.Particles.Value;
            var width = config.TelekinesisTetherWidth.Value;
            if (float.IsNaN(amount) || float.IsInfinity(amount)) amount = 0f;
            if (float.IsNaN(width) || float.IsInfinity(width)) width = 1f;
            amount = Mathf.Clamp(amount, 0f, 2f); width = Mathf.Clamp(width, 0.25f, 2.5f);
            if (ending)
            {
                tether?.Retire(Time.time - endedAt, thrown, amount, width);
                braid?.Retire(Time.time - endedAt, thrown, amount);
                if (config.TelekinesisObjectWrapEnabled.Value) wrap?.Retire(Time.time - endedAt, thrown, amount);
                else wrap?.Hide();
                if (thrown && trail && body && Time.time < endedAt + 0.45f)
                {
                    emission += Time.deltaTime * 35f * amount;
                    var count = Mathf.Min(8, Mathf.FloorToInt(emission)); emission -= count;
                    var velocity = -body.linearVelocity * 0.12f;
                    for (var i = 0; i < count; i++)
                        SorceryParticles.Emit(trail, body.worldCenterOfMass, velocity, palette.Primary, 0.35f, 0.04f);
                }
                return;
            }
            if (preparing)
            {
                if (!trail) return;
                emission += Time.deltaTime * 25f * amount;
                var count = Mathf.Min(8, Mathf.FloorToInt(emission)); emission -= count;
                for (var i = 0; i < count; i++)
                    SorceryParticles.Emit(trail, body.worldCenterOfMass, Vector3.up * 0.2f, palette.Primary, 0.15f, 0.035f);
                return;
            }

            var anchor = mark ? mark.EffectAnchor : null;
            var origin = anchor ? anchor.position : player.GetCenterPoint();
            var destination = body.worldCenterOfMass;
            var dt = Mathf.Min(Time.deltaTime, 0.1f);
            var elapsed = Time.time - started;
            var wrapping = config.TelekinesisObjectWrapEnabled.Value && amount > 0f
                && TelekinesisTetherMotion.Valid(origin, destination);
            if (wrapping) destination = wrap.Anchor(origin, Time.time);
            // Use the rune's live, camera-facing plane after its LateUpdate.
            // If hidden/unavailable, retain the original center-origin effect.
            if (mark && mark.TryGetTetherRoots(braid.Roots, out var runeSize))
                origin = braid.Hold(origin, destination, runeSize, elapsed, amount, width);
            else braid.Hide();
            tether.Hold(origin, destination, dt, elapsed, amount, width);
            if (wrapping && tether.HasCurve) wrap.Hold(elapsed, amount, width);
            else wrap.Hide();
            if (!tether.HasCurve || amount <= 0f)
            {
                braid.Hide();
                if (stream) stream.Clear();
                if (trail) trail.Clear();
                emission = sparks = 0f;
                return;
            }
            // Dense flowing highlights along the simulated curve, not the straight chord.
            if (stream)
            {
                emission += dt * 48f * amount;
                var count = Mathf.Min(12, Mathf.FloorToInt(emission)); emission -= count;
                for (var i = 0; i < count; i++)
                    SorceryParticles.Emit(stream, origin, Vector3.zero,
                        Color.Lerp(palette.Primary, Color.white, particles.RandomFloat(0.25f, 0.85f)),
                        particles.RandomFloat(0.35f, 0.65f), particles.RandomFloat(0.035f, 0.075f) * width);
                var n = stream.GetParticles(buffer);
                for (var i = 0; i < n; i++)
                {
                    var t = 1f - buffer[i].remainingLifetime / buffer[i].startLifetime;
                    buffer[i].position = tether.Sample(t * tether.VisibleFraction);
                }
                stream.SetParticles(buffer, n);
            }
            if (trail)
            {
                sparks += dt * 10f * amount;
                var count = Mathf.Min(4, Mathf.FloorToInt(sparks)); sparks -= count;
                for (var i = 0; i < count; i++)
                    SorceryParticles.Emit(trail, tether.Sample(particles.RandomFloat(0.05f, 0.95f) * tether.VisibleFraction),
                        particles.RandomDirection() * particles.RandomFloat(0.15f, 0.8f), palette.Primary,
                        particles.RandomFloat(0.18f, 0.40f), particles.RandomFloat(0.025f, 0.06f) * width);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            overlay?.Dispose(); overlay = null;
            braid?.Dispose();
            wrap?.Dispose();
            tether?.Dispose();
            particles.Release(stream);
            particles.Release(trail);
        }
    }
}
