using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class RecallItemVfx : MonoBehaviour
    {
        private static SorceryParticles pool;
        private static int observers;
        private bool counted;
        private ParticleSystem particles;
        private ZNetView view;
        private float nextPoll;
        private bool active;
        private SurfaceGlowSystem.Handle overlay;
        private readonly Color color = new Color(85f/255f,207f/255f,1);
        private void Awake()
        {
            if (observers >= 128) { enabled = false; Destroy(this); return; }
            observers++; counted = true;
            view=GetComponent<ZNetView>();
        }
        private void Update()
        {
            try
            {
                if (Time.time < nextPoll) return;
                nextPoll = Time.time + 0.05f;
                if (!view) view = GetComponent<ZNetView>();
                var returning = view && view.IsValid() && RecallLease.ReturningVisual(view.GetZDO());
                if (!returning)
                {
                    Destroy(this); return;
                }
                if (RecallService.Current?.Config.EnableVfx.Value != true)
                { overlay?.Dispose(); overlay = null; return; }
                if (overlay == null) overlay = SurfaceGlowSystem.Current?.Begin(gameObject);
                if (!particles)
                {
                    if (pool == null) pool = new SorceryParticles(RecallService.Current.Log);
                    particles = pool.Create(null, "RecallTrail");
                    for (var i=0;i<6;i++) SorceryParticles.Emit(particles, transform.position, Vector3.zero, color, 0.2f, 0.08f);
                }
                active = true;
                SorceryParticles.Emit(particles, transform.position, Vector3.zero, color, 0.2f, 0.04f);
            }
            catch (Exception error) { RecallService.Current?.Log.LogWarning("Recall particles stopped: " + error); Destroy(this); }
        }
        private void Release(bool fade = false)
        {
            overlay?.Dispose(); overlay = null;
            if (particles && pool != null)
            {
                if (fade) particles.gameObject.AddComponent<RecallParticleTail>().Initialize(pool, particles);
                else pool.Release(particles);
            }
            particles = null;
        }
        private void OnDisable() { overlay?.Dispose(); overlay = null; }
        private void OnDestroy() { Release(active); if (counted) { observers--; counted = false; } }
        internal static void Shutdown()
        {
            foreach (var effect in FindObjectsByType<RecallItemVfx>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { effect.Release(); effect.enabled = false; Destroy(effect); }
            foreach (var tail in FindObjectsByType<RecallParticleTail>(FindObjectsInactive.Include, FindObjectsSortMode.None)) tail.Finish();
            pool?.Dispose(); pool = null;
        }
    }
    internal sealed class RecallParticleTail : MonoBehaviour
    {
        private SorceryParticles pool;
        private ParticleSystem system;
        internal void Initialize(SorceryParticles pool, ParticleSystem system)
        { this.pool = pool; this.system = system; Invoke(nameof(Finish), 0.25f); }
        internal void Finish()
        {
            var previous = system; system = null;
            if (previous) pool.Release(previous);
            Destroy(this);
        }
        private void OnDisable() { if (system) Finish(); }
    }
}
