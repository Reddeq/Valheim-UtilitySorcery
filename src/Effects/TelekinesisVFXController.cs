using System;
using System.Collections.Generic;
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
        private readonly List<HighlightSlot> highlights = new List<HighlightSlot>();
        private readonly Rigidbody body;
        private Light fallback;
        private float started, endedAt, emission;
        private bool ending, thrown, disposed;
        private readonly bool preparing;
        private sealed class HighlightSlot
        {
            internal Renderer Renderer;
            internal int Index;
            internal MaterialPropertyBlock Original, Working;
            internal Color Color;
        }
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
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
                // Cache bounded slots once, never instantiate or mutate shared materials.
                var renderers = new List<Renderer>();
                body.GetComponentsInChildren(false, renderers);
                var inspected = 0;
                foreach (var renderer in renderers)
                {
                    if (highlights.Count >= 12 || ++inspected > 32) break;
                    if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                    var materials = renderer.sharedMaterials;
                    for (var i = 0; i < materials.Length && i < 16 && highlights.Count < 12; i++)
                    {
                        var material = materials[i];
                        if (!material || !material.HasProperty(EmissionId) || !material.IsKeywordEnabled("_EMISSION")) continue;
                        var original = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(original, i);
                        var working = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(working, i);
                        // Indexed blocks override the renderer-wide block. Preserve its
                        // inherited values too when there was no indexed override.
                        if (working.isEmpty) renderer.GetPropertyBlock(working);
                        highlights.Add(new HighlightSlot { Renderer = renderer, Index = i, Original = original,
                            Working = working, Color = working.HasColor(EmissionId) ? working.GetColor(EmissionId) : material.GetColor(EmissionId) });
                    }
                }
                if (highlights.Count == 0)
                {
                    // Keep a zero-intensity fallback too, so enabling highlight during
                    // an existing hold does not require rebuilding the effect/session.
                    // Unsupported shaders retain their original appearance. A small shadowed
                    // light is the compatible fallback; it never outlines through walls.
                    var obj = new GameObject("TelekinesisSoftLight");
                    obj.transform.SetParent(root, false);
                    fallback = obj.AddComponent<Light>();
                    fallback.type = LightType.Point; fallback.color = palette.Primary;
                    fallback.range = 1.5f; fallback.shadows = LightShadows.Hard;
                }
            }
            catch { Dispose(); throw; }
        }
        internal void End(bool wasThrown)
        {
            if (ending) return;
            ending = true; thrown = wasThrown; endedAt = Time.time;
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
            End(true);
            if(trail&&body)
                for(var i=0;i<12;i++)SorceryParticles.Emit(trail,body.worldCenterOfMass,Vector3.zero,palette.Primary,0.2f,0.08f);
        }
        internal void Tick()
        {
            if (!body) { End(false); Restore(); return; }
            if (!player || player.IsDead()) End(false);
            var fade = ending ? 1f - Mathf.Clamp01((Time.time - endedAt) / 0.25f) : Mathf.Clamp01((Time.time - started) / 0.3f);
            foreach (var slot in highlights)
            {
                if (!slot.Renderer) continue;
                // Read other properties afresh so another effect's unrelated live values survive.
                slot.Renderer.GetPropertyBlock(slot.Working, slot.Index);
                slot.Working.SetColor(EmissionId, slot.Color + palette.Primary * (config.Highlight.Value * fade));
                slot.Renderer.SetPropertyBlock(slot.Working, slot.Index);
            }
            if (fallback)
            {
                fallback.transform.position = body.worldCenterOfMass + Vector3.up * 0.3f;
                fallback.intensity = config.Highlight.Value * fade;
                fallback.enabled = fallback.intensity > 0f;
            }
            if (ending && fade <= 0f) Restore();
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
        private void Restore()
        {
            foreach (var slot in highlights) if (slot.Renderer) slot.Renderer.SetPropertyBlock(slot.Original.isEmpty ? null : slot.Original, slot.Index);
            highlights.Clear();
            if (fallback) UnityEngine.Object.Destroy(fallback.gameObject);
            fallback = null;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Restore();
            particles.Release(stream);
            particles.Release(trail);
        }
    }
}
