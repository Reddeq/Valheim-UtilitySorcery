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
        private readonly ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[128];
        private readonly Rigidbody body;
        private SurfaceGlowSystem.Handle overlay;
        private float started, endedAt, emission;
        private bool ending, thrown, disposed;
        private readonly bool preparing;
        internal Rigidbody Body => body;
        internal bool Finished => ending && Time.time >= endedAt + 0.9f;
        internal TelekinesisVFXController(Player player, Rigidbody body, SorceryParticles particles,
            SorceryEffectConfig config, AbilityEffectDefinition palette, Transform root,bool preparing=false)
        {
            this.particles = particles; this.body = body; this.config = config; this.palette = palette;
            this.player = player;
            this.preparing=preparing;
            mark = player.GetComponent<SorcerersMarkVisualController>();
            started = Time.time;
            try
            {
                stream = particles.Create(root, "TelekinesisStream");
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
            if (stream)
            {
                if (thrown) stream.Clear();
                else
                {
                    var count = stream.GetParticles(buffer);
                    for (var i = 0; i < count; i++) buffer[i].remainingLifetime = Mathf.Min(0.25f, buffer[i].remainingLifetime);
                    stream.SetParticles(buffer, count);
                }
            }
        }
        internal void QuickEnd()
        {
            overlay?.End(true, true); overlay = null;
            End(true);
            if(trail&&body)
                for(var i=0;i<12;i++)SorceryParticles.Emit(trail,body.worldCenterOfMass,Vector3.zero,palette.Primary,0.2f,0.08f);
        }
        internal void Tick()
        {
            if (!body) { End(false); return; }
            if (!player || player.IsDead()) End(false);
            var fade = ending ? 1f - Mathf.Clamp01((Time.time - endedAt) / 0.25f) : Mathf.Clamp01((Time.time - started) / 0.3f);
            if(preparing&&!ending&&trail)
            {
                emission+=Time.deltaTime*25f*config.Particles.Value;
                var count=Mathf.Min(8,Mathf.FloorToInt(emission));emission-=count;
                for(var i=0;i<count;i++)SorceryParticles.Emit(trail,body.worldCenterOfMass,Vector3.up*0.2f,palette.Primary,0.15f,0.035f);
            }
            if (!preparing&&!ending && stream && player)
            {
                var anchor = mark ? mark.EffectAnchor : null;
                var origin = anchor ? anchor.position : player.GetCenterPoint();
                var destination = body.worldCenterOfMass;
                var distance = Vector3.Distance(origin, destination);
                if (distance > 80f) return; // Cosmetic bound, never a gameplay constraint.
                emission += Time.deltaTime * 28f * config.Particles.Value * fade;
                var count = Mathf.Min(8, Mathf.FloorToInt(emission)); emission -= count;
                for (var i = 0; i < count; i++)
                    SorceryParticles.Emit(stream, origin, Vector3.zero, Color.Lerp(palette.Primary, palette.Secondary, particles.RandomFloat() * 0.35f),
                        0.55f, particles.RandomFloat(0.025f, 0.045f));
                // Recompute the curve using live endpoints; particles remain thin even when
                // either endpoint moves. The Rigidbody is read, never written by presentation.
                var n = stream.GetParticles(buffer);
                var direction = destination - origin;
                var side = Vector3.Cross(direction.normalized, Vector3.up).normalized;
                for (var i = 0; i < n; i++)
                {
                    var t = 1f - buffer[i].remainingLifetime / buffer[i].startLifetime;
                    var angle = t * 12f + buffer[i].randomSeed % 100;
                    buffer[i].position = Vector3.Lerp(origin, destination, t)
                        + (side * Mathf.Sin(angle) + Vector3.up * Mathf.Cos(angle)) * (0.045f * Mathf.Sin(t * Mathf.PI));
                }
                stream.SetParticles(buffer, n);
            }
            if (ending && thrown && trail && Time.time < endedAt + 0.45f)
            {
                emission += Time.deltaTime * 35f * config.Particles.Value;
                var count = Mathf.Min(8, Mathf.FloorToInt(emission)); emission -= count;
                var velocity = -body.linearVelocity * 0.12f;
                for (var i = 0; i < count; i++)
                    SorceryParticles.Emit(trail, body.worldCenterOfMass, velocity, palette.Primary, 0.35f, 0.04f);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            overlay?.Dispose(); overlay = null;
            particles.Release(stream);
            particles.Release(trail);
        }
    }
}
