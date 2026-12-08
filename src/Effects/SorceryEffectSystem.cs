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
        internal static SorceryEffectSystem Current { get; private set; }
        private SorceryParticles particles;
        private SurfaceGlowSystem surfaceGlow;
        private TelekinesisShockwaveVfx shockwave;
        private RecallHandVfx recallHand;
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
        private readonly HashSet<string> quickShown=new HashSet<string>();
        private float nextRemotePoll;
        internal void Initialize(SorceryEffectConfig config, SorceryEffectRegistry registry, ManualLogSource log)
        {
            this.config = config; this.registry = registry; this.log = log;
            surfaceGlow = new SurfaceGlowSystem(config, log);
            shockwave = gameObject.AddComponent<TelekinesisShockwaveVfx>();
            shockwave.Initialize(config, log);
            particles = new SorceryParticles(log);
            recallHand = new RecallHandVfx(particles, config, transform, registry.Resolve(AbilityIds.Telekinesis).Primary);
            QuickThrowDebugMarker.Particles=particles;
            vfx = new AbilityVFXController(particles, config, registry, transform);
            AbilityEffectEvents.Raised += OnEvent;
            audio = new SorceryAudioRegistry(log);
            audio.Register(SorceryAudioIds.AbilityError, SorceryAssets.Audio.AbilityError);
            audio.Register(SorceryAudioIds.AbilitySwitch, SorceryAssets.Audio.AbilitySwitch);
            audio.Register(SorceryAudioIds.Impulse, SorceryAssets.Audio.Impulse);
            audio.Register(SorceryAudioIds.RecallFlight, SorceryAssets.Audio.Recall);
            audio.Register(SorceryAudioIds.RecallCatch, SorceryAssets.Audio.RecallCatch);
            audio.Register(SorceryAudioIds.TelekinesisRelease);
            audio.Register(SorceryAudioIds.TelekinesisLoop, SorceryAssets.Audio.TelekinesisLoop);
            audio.RegisterAlias(SorceryAudioIds.TelekinesisThrow, SorceryAudioIds.Impulse);
            audio.RegisterAlias(SorceryAudioIds.QuickThrowLaunch, SorceryAudioIds.Impulse);
            audio.RegisterAlias(SorceryAudioIds.QuickThrowPrepare, SorceryAudioIds.TelekinesisLoop);
            // Existing ShiftAudioSystem already owns shift.wav and its spatial multiplayer event.
            audio.Register(SorceryAudioIds.ShiftCast);
            sfx = new AbilitySFXController(audio, config, gameObject, log);
            Current = this;
        }
        internal void PlayCreatureForce(ShockwaveEvent message)
        {
            try { sfx?.PlayCreatureForce(message); }
            catch (Exception error) { log?.LogWarning("Creature force SFX: " + error.Message); }
        }
        internal void StartShoulderHold(Player player,Rigidbody body)
        {
            try { sfx?.StartShoulderHold(player,body); }
            catch(Exception error) { log?.LogWarning("Quick Throw hold SFX: "+error.Message); }
        }
        internal void StopShoulderHold(Rigidbody body)
        {
            try { sfx?.StopShoulderHold(body); }
            catch(Exception error) { log?.LogWarning("Quick Throw hold SFX stop: "+error.Message); }
        }
        internal TelekinesisVFXController CreateShoulderEffect(Player player,Rigidbody body)
        {
            if(particles==null || config==null || QuickThrowService.Current?.Config.EnableVfx.Value!=true)return null;
            var palette=registry.Resolve(AbilityIds.Telekinesis);
            return palette==null?null:new TelekinesisVFXController(player,body,particles,config,palette,transform);
        }
        private void OnEvent(AbilityEffectEvent message)
        {
            // Do not miss a complete short Quick Throw between the regular 0.1 s polls.
            if (message.Kind == AbilityEffectKind.TelekinesisStateChanged) { ObserveRemote(); return; }
            if (!message.Player) return;
            if(message.Kind==AbilityEffectKind.QuickPreparing&&message.Body&&QuickThrowService.Current?.Config.EnableVfx.Value==true)
            {
                var palette=registry.Resolve(message.AbilityId);
                if(palette!=null)
                {
                    if(active.TryGetValue(message.Player,out var old)){old.Dispose();active.Remove(message.Player);}
                    active[message.Player]=new TelekinesisVFXController(message.Player,message.Body,particles,config,palette,transform,true);
                }
            }
            if(message.Kind==AbilityEffectKind.QuickThrown&&message.Body&&QuickThrowService.Current?.Config.EnableVfx.Value==true)
            {
                if(active.TryGetValue(message.Player,out var preparing)){preparing.Dispose();active.Remove(message.Player);}
                var palette=registry.Resolve(message.AbilityId);
                if(palette!=null)
                {
                    var quick=new TelekinesisVFXController(message.Player,message.Body,particles,config,palette,transform);
                    quick.QuickEnd();
                    if(retiring.Count>=16){retiring[0].Dispose();retiring.RemoveAt(0);}retiring.Add(quick);
                }
            }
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
                recallHand?.Tick();
                if (Time.unscaledTime >= nextRemotePoll)
                { nextRemotePoll = Time.unscaledTime + 0.1f; ObserveRemote(); }
                surfaceGlow?.Tick();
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
                if (lease != null && (lease.Phase == TelekinesisPhase.Held || lease.Phase == TelekinesisPhase.Launching||lease.Phase==TelekinesisPhase.Preparing)
                    && pair.Value && !pair.Value.IsDead() && !pair.Value.IsTeleporting()
                    && remoteViews.TryGetValue(pair.Key, out var view) && view && view.IsValid()
                    && view.GetZDO().GetOwner() == lease.Peer) continue;
                AbilityEffectEvents.Emit(lease != null && !lease.Quick && (lease.Phase == TelekinesisPhase.Launched || lease.Phase == TelekinesisPhase.Settling) ? AbilityEffectKind.Thrown : AbilityEffectKind.Released,
                    pair.Value, AbilityIds.Telekinesis);
                removed.Add(pair.Key);
            }
            foreach (var id in removed) { remote.Remove(id); remoteViews.Remove(id); }
            if (!network || !network.Ready || !ZNetScene.instance) return;
            quickShown.RemoveWhere(id=>network.Get(id)==null||network.Get(id).Phase==TelekinesisPhase.Released);
            foreach (var lease in network.Leases.Values)
            {
                if(lease.Quick)
                {
                    if(lease.Peer!=ZNet.GetUID()&&lease.Phase==TelekinesisPhase.Preparing&&!remote.ContainsKey(lease.Id))
                    {
                        var casterObject=ZNetScene.instance.FindInstance(lease.Character);var sourceObject=ZNetScene.instance.FindInstance(lease.Object);
                        var caster=casterObject?casterObject.GetComponent<Player>():null;var source=sourceObject?sourceObject.GetComponent<Rigidbody>():null;
                        var sourceView=source?source.GetComponent<ZNetView>():null;
                        if(caster&&!caster.IsDead()&&!caster.IsTeleporting()&&sourceView&&sourceView.IsValid()
                            &&sourceView.GetZDO().GetOwner()==lease.Peer&&sourceView.GetZDO().DataRevision>=lease.MinimumRevision)
                        {remote.Add(lease.Id,caster);remoteViews.Add(lease.Id,sourceView);
                            AbilityEffectEvents.Emit(AbilityEffectKind.QuickPreparing,caster,AbilityIds.Telekinesis,source);}
                    }
                    if(lease.Peer==ZNet.GetUID()||quickShown.Contains(lease.Id)
                        ||lease.Phase!=TelekinesisPhase.Launched&&lease.Phase!=TelekinesisPhase.Settling)continue;
                    var quickPlayerObject=ZNetScene.instance.FindInstance(lease.Character);
                    var quickPlayer=quickPlayerObject?quickPlayerObject.GetComponent<Player>():null;
                    var quickObject=ZNetScene.instance.FindInstance(lease.Object);
                    var quickBody=quickObject?quickObject.GetComponent<Rigidbody>():null;
                    var quickView=quickBody?quickBody.GetComponent<ZNetView>():null;
                    if(quickPlayer&&!quickPlayer.IsDead()&&!quickPlayer.IsTeleporting()&&quickView&&quickView.IsValid()
                        &&quickView.GetZDO().GetOwner()==lease.Peer&&quickView.GetZDO().DataRevision>=lease.MinimumRevision)
                    {quickShown.Add(lease.Id);AbilityEffectEvents.Emit(AbilityEffectKind.QuickThrown,quickPlayer,AbilityIds.Telekinesis,quickBody);}
                    continue;
                }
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
                AbilityEffectEvents.Emit(AbilityEffectKind.Grabbed, player, AbilityIds.Telekinesis, body);
            }
        }
        internal void Shutdown()
        {
            if (Current == this) Current = null;
            AbilityEffectEvents.Raised -= OnEvent;
            if (shockwave) { shockwave.Shutdown(); Destroy(shockwave); shockwave = null; }
            foreach (var effect in active.Values) effect.Dispose(); active.Clear();
            foreach (var effect in retiring) effect.Dispose(); retiring.Clear(); remote.Clear(); remoteViews.Clear();
            quickShown.Clear();
            surfaceGlow?.Dispose(); surfaceGlow = null;
            sfx?.Dispose(); sfx = null;
            audio?.Dispose(); audio = null;
            vfx?.Dispose(); vfx = null;
            QuickThrowDebugMarker.Particles=null;
            recallHand?.Dispose(); recallHand = null;
            particles?.Dispose(); particles = null;
            config = null;
        }
        private void OnDestroy() => Shutdown();
        private void OnDisable() => Shutdown();
    }
}
