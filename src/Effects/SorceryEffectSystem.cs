using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    [DefaultExecutionOrder(100)]
    internal sealed class SorceryEffectSystem : MonoBehaviour
    {
        private SorceryParticles particles;
        private AbilityVFXController vfx;
        private SorceryAudioRegistry audio;
        private AbilitySFXController sfx;
        private readonly List<Player> finishedPlayers = new List<Player>();
        private SorceryEffectConfig config;
        private SorceryEffectRegistry registry;
        private ManualLogSource log;
        private readonly Dictionary<Player, TelekinesisVFXController> active = new Dictionary<Player, TelekinesisVFXController>();
        private readonly List<TelekinesisVFXController> retiring = new List<TelekinesisVFXController>();
        private readonly Dictionary<string, Player> remote = new Dictionary<string, Player>();
        private readonly Dictionary<string, ZNetView> remoteViews = new Dictionary<string, ZNetView>();
        private readonly List<string> removed = new List<string>();
        private float nextRemotePoll;
        internal void Initialize(SorceryEffectConfig config, SorceryEffectRegistry registry, ManualLogSource log)
        {
            this.config = config; this.registry = registry; this.log = log;
            particles = new SorceryParticles(log);
            vfx = new AbilityVFXController(particles, config, registry, transform);
            AbilityEffectEvents.Raised += OnEvent;
            audio = new SorceryAudioRegistry(log);
            audio.Register(ModConstants.AbilityErrorSound, ModConstants.AbilityErrorSoundResource);
            audio.Register(ModConstants.AbilitySwitchSound, ModConstants.AbilitySwitchSoundResource);
            audio.Register(ModConstants.TelekinesisGrabSound, ModConstants.TelekinesisGrabSoundResource);
            audio.Register(ModConstants.TelekinesisThrowSound, ModConstants.TelekinesisThrowSoundResource);
            audio.Register(ModConstants.TelekinesisReleaseSound);
            audio.Register(ModConstants.TelekinesisLoopSound, ModConstants.TelekinesisLoopSoundResource);
            // Existing BlinkAudioSystem already owns blink.wav and its spatial multiplayer event.
            audio.Register(ModConstants.BlinkCastSound);
            sfx = new AbilitySFXController(audio, config, gameObject);
        }
        private void OnEvent(AbilityEffectEvent message)
        {
            if (!message.Player) return;
            if (message.Kind == AbilityEffectKind.Grabbed && message.Body)
            {
                if (active.TryGetValue(message.Player, out var old)) { old.Dispose(); active.Remove(message.Player); }
                for (var i = retiring.Count - 1; i >= 0; i--)
                    if (retiring[i].Body == message.Body) { retiring[i].Dispose(); retiring.RemoveAt(i); }
                var palette = registry.Resolve(message.AbilityId);
                if (palette != null) active[message.Player] = new TelekinesisVFXController(message.Player, message.Body, particles, config, palette, transform);
            }
            if ((message.Kind == AbilityEffectKind.Released || message.Kind == AbilityEffectKind.Interrupted || message.Kind == AbilityEffectKind.Thrown)
                && active.TryGetValue(message.Player, out var effect))
            {
                active.Remove(message.Player); effect.End(message.Kind == AbilityEffectKind.Thrown);
                if (retiring.Count >= 16) { retiring[0].Dispose(); retiring.RemoveAt(0); }
                retiring.Add(effect);
            }
        }
        private void LateUpdate()
        {
            if (config == null) return;
            try
            {
                sfx?.Tick();
                if (Time.unscaledTime >= nextRemotePoll)
                { nextRemotePoll = Time.unscaledTime + 0.1f; ObserveRemote(); }
                finishedPlayers.Clear();
                foreach (var pair in active)
                {
                    pair.Value.Tick();
                    if (!pair.Key || pair.Value.Finished) finishedPlayers.Add(pair.Key);
                }
                foreach (var player in finishedPlayers) { active[player].Dispose(); active.Remove(player); }
                for (var i = retiring.Count - 1; i >= 0; i--)
                {
                    retiring[i].Tick();
                    if (!retiring[i].Finished) continue;
                    retiring[i].Dispose(); retiring.RemoveAt(i);
                }
            }
            catch (Exception error)
            {
                log.LogWarning("Sorcery effects disabled after presentation failure: " + error);
                Shutdown(); enabled = false;
            }
        }
        private void ObserveRemote()
        {
            var network = TelekinesisNetworkManager.Current;
            removed.Clear();
            foreach (var pair in remote)
            {
                var lease = network ? network.Get(pair.Key) : null;
                if (lease != null && (lease.Phase == TelekinesisPhase.Held || lease.Phase == TelekinesisPhase.Launching)
                    && pair.Value && !pair.Value.IsDead() && !pair.Value.IsTeleporting()
                    && remoteViews.TryGetValue(pair.Key, out var view) && view && view.IsValid()
                    && view.GetZDO().GetOwner() == lease.Peer) continue;
                AbilityEffectEvents.Emit(lease != null && (lease.Phase == TelekinesisPhase.Launched || lease.Phase == TelekinesisPhase.Settling) ? AbilityEffectKind.Thrown : AbilityEffectKind.Released,
                    pair.Value, TelekinesisIds.Ability);
                removed.Add(pair.Key);
            }
            foreach (var id in removed) { remote.Remove(id); remoteViews.Remove(id); }
            if (!network || !network.Ready || !ZNetScene.instance) return;
            foreach (var lease in network.Leases.Values)
            {
                if (lease.Peer == ZNet.GetUID() || remote.ContainsKey(lease.Id)
                    || lease.Phase != TelekinesisPhase.Held && lease.Phase != TelekinesisPhase.Launching) continue;
                var character = ZNetScene.instance.FindInstance(lease.Character);
                var player = character ? character.GetComponent<Player>() : null;
                var obj = ZNetScene.instance.FindInstance(lease.Object);
                var body = obj ? obj.GetComponent<Rigidbody>() : null;
                var view = obj ? obj.GetComponent<ZNetView>() : null;
                if (!player || player.IsDead() || player.IsTeleporting() || !body || !view || !view.IsValid()) continue;
                var zdo = view.GetZDO();
                if (zdo.GetOwner() != lease.Peer || zdo.DataRevision < lease.MinimumRevision) continue;
                remote.Add(lease.Id, player);
                remoteViews.Add(lease.Id, view);
                AbilityEffectEvents.Emit(AbilityEffectKind.Grabbed, player, TelekinesisIds.Ability, body);
            }
        }
        internal void Shutdown()
        {
            AbilityEffectEvents.Raised -= OnEvent;
            foreach (var effect in active.Values) effect.Dispose(); active.Clear();
            foreach (var effect in retiring) effect.Dispose(); retiring.Clear(); remote.Clear(); remoteViews.Clear();
            sfx?.Dispose(); sfx = null;
            audio?.Dispose(); audio = null;
            vfx?.Dispose(); vfx = null;
            particles?.Dispose(); particles = null;
            config = null;
        }
        private void OnDestroy() => Shutdown();
    }
}
