using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Returning weapons retain only surface glow and energy threads.
    // The shared material owner never creates a ParticleSystem for Recall.
    internal sealed class RecallItemVfx : MonoBehaviour
    {
        private static SorceryParticles materials;
        private static int observers;
        private bool counted, active, wrapFailed, glowFailed;
        private ZNetView view;
        private float nextPoll;
        private SurfaceGlowSystem.Handle overlay;
        private TelekinesisObjectWrap wrap;
        private float wrapStarted;
        private ZDOID character;

        private void Awake()
        {
            if (observers >= 128) { enabled = false; Destroy(this); return; }
            observers++; counted = true;
            view = GetComponent<ZNetView>();
        }

        private void Update()
        {
            try
            {
                if (Time.unscaledTime < nextPoll) return;
                nextPoll = Time.unscaledTime + 0.05f;
                if (!view) view = GetComponent<ZNetView>();
                RecallLeaseMarker marker = default;
                if (!view || !view.IsValid() || !RecallLease.Read(view.GetZDO(), out marker, false)
                    || marker.Kind != RecallObjectKind.ReturningItem)
                {
                    Release(); Destroy(this); return;
                }
                character = marker.Character;
                active = RecallService.Current?.Config.EnableVfx.Value == true;
                if (!active) { Release(); return; }
            }
            catch (Exception error)
            {
                RecallService.Current?.Log.LogWarning("Recall visual observation stopped: " + error);
                Release(); Destroy(this); return;
            }

            // Glow is independent of the thread intensity and of thread failures.
            if (!glowFailed && overlay == null)
            {
                try { overlay = SurfaceGlowSystem.Current?.Begin(gameObject); }
                catch (Exception error)
                {
                    glowFailed = true;
                    ReleaseGlow();
                    RecallService.Current?.Log.LogWarning("Recall weapon glow stopped: " + error);
                }
            }
        }

        private void LateUpdate()
        {
            if (wrapFailed) return;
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
                    if (!body || palette == null) return;
                    if (materials == null) materials = new SorceryParticles(RecallService.Current.Log);
                    wrap = new TelekinesisObjectWrap(body, materials, transform, palette);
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
            {
                // A failed ribbon must never remove the working surface glow.
                wrapFailed = true;
                ReleaseWrap();
                RecallService.Current?.Log.LogWarning("Recall weapon threads stopped: " + error);
            }
        }

        private void ReleaseWrap()
        {
            var previous = wrap; wrap = null;
            previous?.Dispose();
        }
        private void ReleaseGlow()
        {
            var previous = overlay; overlay = null;
            previous?.Dispose();
        }
        private void Release()
        {
            active = false;
            try { ReleaseWrap(); }
            finally { ReleaseGlow(); }
        }
        private void OnDisable() { Release(); nextPoll = 0f; }
        private void OnDestroy() { try { Release(); } finally { if (counted) { observers--; counted = false; } } }
        internal static void Shutdown()
        {
            foreach (var effect in FindObjectsByType<RecallItemVfx>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { effect.Release(); effect.enabled = false; Destroy(effect); }
            materials?.Dispose(); materials = null;
        }
    }
}
