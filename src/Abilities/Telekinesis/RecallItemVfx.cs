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
        private TelekinesisObjectWrap wrap;
        private float wrapStarted;
        private ZDOID character;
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
                RecallLeaseMarker marker = default;
                var returning = view && view.IsValid() && RecallLease.Read(view.GetZDO(), out marker, false)
                    && marker.Kind == RecallObjectKind.ReturningItem;
                if (!returning)
                {
                    active = false; ReleaseWrap(); Destroy(this); return;
                }
                character = marker.Character;
                if (RecallService.Current?.Config.EnableVfx.Value != true)
                { active = false; Release(); return; }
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
        private void LateUpdate()
        {
            try
            {
                var system = SorceryEffectSystem.Current;
                var config = system ? system.EffectConfig : null;
                var amount = config?.Particles.Value ?? 0f;
                if (!active || RecallService.Current?.Config.EnableVfx.Value != true
                    || config == null || !config.TelekinesisObjectWrapEnabled.Value
                    || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
                { ReleaseWrap(); return; }
                if (wrap == null)
                {
                    var body = GetComponent<Rigidbody>();
                    var palette = system.RecallPalette;
                    if (!body || palette == null || pool == null) return;
                    wrap = new TelekinesisObjectWrap(body, pool, transform, palette);
                    wrapStarted = Time.time;
                }
                var owner = ZNetScene.instance ? ZNetScene.instance.FindInstance(character) : null;
                var player = owner ? owner.GetComponent<Player>() : null;
                var equipment = player ? player.GetVisEquipment() : null;
                var hand = equipment ? equipment.m_rightHand : null;
                var origin = hand ? hand.position : player ? player.GetCenterPoint() : transform.position + transform.up;
                var width = config.TelekinesisTetherWidth.Value;
                if (float.IsNaN(width) || float.IsInfinity(width)) width = 1f;
                wrap.HoldRecallWeapon(origin, Time.time - wrapStarted, Mathf.Min(2f, amount), Mathf.Clamp(width, 0.25f, 2.5f));
            }
            catch (Exception error)
            { RecallService.Current?.Log.LogWarning("Recall wrapping stopped: " + error); Destroy(this); }
        }
        private void ReleaseWrap() { wrap?.Dispose(); wrap = null; }
        private void Release(bool fade = false)
        {
            ReleaseWrap();
            overlay?.Dispose(); overlay = null;
            if (particles && pool != null)
            {
                if (fade) particles.gameObject.AddComponent<RecallParticleTail>().Initialize(pool, particles);
                else pool.Release(particles);
            }
            particles = null;
        }
        private void OnDisable() { ReleaseWrap(); overlay?.Dispose(); overlay = null; }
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
