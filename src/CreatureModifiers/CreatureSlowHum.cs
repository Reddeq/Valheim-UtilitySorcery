using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // One world-space loop per bound player, independent of the visual.
    // Shares the ordinary Telekinesis hold clip and its live volume setting.
    internal sealed class CreatureSlowHum : MonoBehaviour
    {
        private Player player;
        private AudioSource voice;
        private float started;
        internal long Until;

        internal static CreatureSlowHum Create(Player player, long until, ManualLogSource log)
        {
            var effects = SorceryEffectSystem.Current;
            if (!player || !effects) return null;
            GameObject root = null;
            try
            {
                root = new GameObject("TelekineticSlowingHum");
                root.transform.SetParent(player.transform, false);
                root.transform.localPosition = Vector3.up * .65f;
                var hum = root.AddComponent<CreatureSlowHum>();
                hum.player = player; hum.Until = until; hum.started = Time.time;
                hum.voice = effects.CreateSpatialTelekinesisHoldAudio(root);
                if (hum.voice) return hum;
            }
            catch (Exception error) { log.LogWarning("Creature slowing hum unavailable: " + error.Message); }
            if (root) { root.SetActive(false); Destroy(root); }
            return null;
        }

        internal static float Gain(float age, float remaining) =>
            Mathf.Clamp01(age / .12f) * Mathf.Clamp01(remaining / .22f);

        private void LateUpdate()
        {
            long now = CreatureSlowBindingsService.Now;
            var effects = SorceryEffectSystem.Current;
            if (!player || !voice || !effects || player.IsDead() || player.IsTeleporting() || now <= 0 || now >= Until)
            { Close(); return; }
            voice.volume = effects.TelekinesisHoldVolume * Gain(Time.time - started,
                (Until - now) / (float)TimeSpan.TicksPerSecond);
        }

        internal void Close()
        {
            if (voice) { voice.Stop(); voice.volume = 0f; }
            gameObject.SetActive(false); Destroy(gameObject);
        }
        private void OnDisable() { if (voice) voice.Stop(); }
        private void OnDestroy() { if (voice) voice.Stop(); }
    }
}
