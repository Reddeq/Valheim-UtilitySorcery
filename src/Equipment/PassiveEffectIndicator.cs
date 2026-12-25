using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    internal sealed class PassiveEffectIndicator : IDisposable
    {
        internal string Id { get; }
        internal PassiveEffectState State { get; private set; }
        private readonly Color color;
        private readonly ParticleSystem system;
        private readonly SorceryParticles pool;
        private readonly PassiveIndicatorConfig config;
        private readonly ParticleSystem.Particle[] motes = new ParticleSystem.Particle[4];
        private float brightness, flashUntil;
        private bool wasVisible;

        internal PassiveEffectIndicator(string id, Color color, ParticleSystem system,
            SorceryParticles pool, PassiveIndicatorConfig config)
        {
            Id = id; this.color = color; this.system = system; this.pool = pool; this.config = config;
            if (!system) return;
            var main = system.main;
            main.maxParticles = motes.Length;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var fade = system.colorOverLifetime; fade.enabled = false;
            system.Clear();
            system.Pause();
        }

        internal void SetState(PassiveEffectState state)
        {
            State = state;
            if (state == PassiveEffectState.Disabled)
            {
                flashUntil = 0;
                brightness = 0;
                if (system) system.gameObject.SetActive(false);
            }
        }

        internal void Flash()
        {
            if (State != PassiveEffectState.Disabled && config.Enabled.Value)
                flashUntil = Time.time + 0.2f;
        }

        // Called AFTER the Mark updates its camera-facing transform. All positions
        // are analytic in its plane: no trailing one frame behind a moving bone,
        // and no world-space trail stretching across a teleport.
        internal void Render(Transform anchor, bool visible, float phase)
        {
            if (!system) return;
            var target = State == PassiveEffectState.Ready ? config.ReadyBrightness.Value
                : State == PassiveEffectState.Cooldown ? config.CooldownBrightness.Value : config.UnavailableBrightness.Value;
            if (!visible)
            {
                system.gameObject.SetActive(false);
                flashUntil = 0;
                brightness = target;
                wasVisible = false;
                return;
            }
            if (!wasVisible) brightness = target;
            wasVisible = true;
            if (!system.gameObject.activeSelf) system.gameObject.SetActive(true);
            var scale = anchor.lossyScale;
            system.transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                1f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
            var now = Time.time;
            brightness = Mathf.Lerp(brightness, target, 1f - Mathf.Exp(-Time.deltaTime / 0.18f));
            var intensity = brightness * (State == PassiveEffectState.Unavailable
                ? Mathf.Clamp01((Mathf.Sin(now * 7.3f) + Mathf.Sin(now * 11.7f) - 0.2f) * 0.65f + 0.35f)
                : 0.97f + 0.03f * Mathf.Sin(now * 2.7f));
            var flash = Mathf.Clamp01((flashUntil - now) / 0.2f);
            intensity = Mathf.Lerp(intensity, 1.35f, flash);
            var count = config.EnableTrail.Value && State == PassiveEffectState.Ready ? motes.Length : 1;
            var angle = now * (2f * Mathf.PI / config.OrbitPeriod.Value) + phase;
            for (var i = 0; i < count; i++)
            {
                var theta = angle - i * 0.16f;
                var tint = color;
                tint.a = Mathf.Clamp01(intensity) * (i == 0 ? 0.9f : 0.13f / i);
                motes[i].position = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), -0.03f) * config.OrbitRadius.Value;
                motes[i].startColor = tint;
                motes[i].startSize = config.OrbSize.Value * 2f * (i == 0 ? 1f + flash * 0.3f : 0.55f);
                motes[i].startLifetime = motes[i].remainingLifetime = 1f;
            }
            system.SetParticles(motes, count);
        }

        public void Dispose()
        {
            if (!system) return;
            // The Mark is about to be destroyed; keep pooled renderers outside its
            // hierarchy so replacing the visual can actually reuse them.
            system.transform.SetParent(null, false);
            pool.Release(system);
        }
    }
}
