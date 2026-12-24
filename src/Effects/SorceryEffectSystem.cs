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
        private ParticleSystem wardSpray;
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
        private const int MaxRemoteShoulders=16;
        private const float ShoulderRange=60f;
        private sealed class RemoteShoulder
        {
            internal string Operation;
            internal int Prefab;
            internal long Peer;
            internal QuickThrowShoulderPreview Preview;
        }
        private readonly Dictionary<Player,RemoteShoulder> shoulders=new Dictionary<Player,RemoteShoulder>();
        private readonly List<Player> staleShoulders=new List<Player>();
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
            audio.Register(SorceryAudioIds.ClairvoyanceActivate, SorceryAssets.Audio.ClairvoyanceActivate);
            audio.Register(SorceryAudioIds.ClairvoyanceDeactivate, SorceryAssets.Audio.ClairvoyanceDeactivate);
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
        internal SorceryEffectConfig EffectConfig => config;
        internal AbilityEffectDefinition RecallPalette => registry?.Resolve(AbilityIds.Telekinesis);
        internal float RemoteShoulderVolume=>config==null?0f:config.Volume.Value*config.HoldVolume.Value;
        internal AudioSource CreateRemoteShoulderAudio(GameObject root)
        {
            try
            {
                var clip=audio?.Resolve(SorceryAudioIds.TelekinesisLoop);
                if(!root||!clip)return null;
                var voice=root.AddComponent<AudioSource>();
                voice.playOnAwake=false;voice.loop=true;voice.spatialBlend=1f;
                voice.dopplerLevel=0f;voice.pitch=1f;voice.volume=0f;
                voice.rolloffMode=AudioRolloffMode.Linear;voice.minDistance=2f;voice.maxDistance=35f;
                voice.outputAudioMixerGroup=null;voice.bypassEffects=true;voice.bypassListenerEffects=true;
                voice.bypassReverbZones=true;voice.reverbZoneMix=0f;
                voice.clip=clip;voice.Play();return voice;
            }
            catch(Exception error){log?.LogWarning("Remote Quick Throw hold SFX: "+error.Message);return null;}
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
                { nextRemotePoll = Time.unscaledTime + 0.1f; ObserveRemote(); ObserveShoulders(); }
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
        private bool ReadShoulder(Player player,TelekinesisNetworkManager network,long now,out string operation,out int prefab,out long peer,out Vector3? aim)
        {
            operation=null;prefab=0;peer=0;aim=null;
            var local=Player.m_localPlayer;
            if(!player||!local||player==local||player.IsDead()||player.IsTeleporting()
                ||(player.transform.position-local.transform.position).sqrMagnitude>ShoulderRange*ShoulderRange)return false;
            var view=player.GetComponent<ZNetView>();
            if(!view||!view.IsValid())return false;
            var zdo=view.GetZDO();peer=zdo.GetOwner();
            if(!zdo.GetBool(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false))return false;
            if(!QuickThrowShoulderState.TryDecode(zdo.GetString(SorceryZdoKeys.Telekinesis.ShoulderPreview,""),peer,now,out operation,out prefab,out aim))return false;
            if(aim.HasValue&&(aim.Value-player.transform.position).sqrMagnitude>2048f*2048f)return false;
            // A real acquire/flight for this operation supersedes its cosmetic preview.
            return network.Get(operation)==null;
        }
        private void CloseShoulder(Player player)
        {
            if(!shoulders.TryGetValue(player,out var old))return;
            shoulders.Remove(player);
            try { if(old.Preview)old.Preview.Close(); }
            catch(Exception error){log?.LogWarning("Remote Quick Throw cleanup: "+error.Message);}
        }
        private void ClearShoulders()
        {
            staleShoulders.Clear();staleShoulders.AddRange(shoulders.Keys);
            foreach(var player in staleShoulders)CloseShoulder(player);
            staleShoulders.Clear();
        }
        private void ObserveShoulders()
        {
            var network=TelekinesisNetworkManager.Current;
            if(!network||!network.Ready||!ZNet.instance||!ZNetScene.instance||!Player.m_localPlayer||!PlayerAuthority.IsWorldReady
                ||QuickThrowService.Current?.Operational!=true)
            {ClearShoulders();return;}
            try
            {
                var now=ZNet.instance.GetTime().Ticks;
                staleShoulders.Clear();
                foreach(var pair in shoulders)
                {
                    if(!ReadShoulder(pair.Key,network,now,out var operation,out var prefab,out var peer,out var aim)
                        ||pair.Value.Operation!=operation||pair.Value.Prefab!=prefab||pair.Value.Peer!=peer)
                        staleShoulders.Add(pair.Key);
                    else if(pair.Value.Preview)pair.Value.Preview.SetRemoteAim(aim);
                }
                foreach(var player in staleShoulders)CloseShoulder(player);
                staleShoulders.Clear();
                foreach(var player in Player.GetAllPlayers())
                {
                    if(shoulders.Count>=MaxRemoteShoulders)break;
                    if(!player||shoulders.ContainsKey(player)||!ReadShoulder(player,network,now,out var operation,out var prefab,out var peer,out var aim))continue;
                    var source=ZNetScene.instance.GetPrefab(prefab);
                    if(!source||!InventoryQuickThrowExtraction.SupportedPrefab(source))continue;
                    // Keep a record even if cosmetic creation fails: no repeated attempts
                    // each poll for a broken mesh in the same operation.
                    shoulders.Add(player,new RemoteShoulder{Operation=operation,Prefab=prefab,Peer=peer,
                        Preview=QuickThrowShoulderPreview.Create(player,source,aim)});
                }
            }
            catch(Exception error)
            {ClearShoulders();log?.LogDebug("Remote Quick Throw observation: "+error.Message);}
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
        internal void WardSpray(Vector3 center, int band)
        {
            if (particles == null || config == null || config.Particles.Value <= 0f) return;
            if (!wardSpray) wardSpray = particles.Create(transform, "Water Ward spray");
            if (wardSpray) EmitWardSpray(wardSpray, center, band);
        }

        internal void ClearWardSpray()
        {
            if (wardSpray) wardSpray.Clear();
        }

        internal static void EmitWardSpray(ParticleSystem emitter, Vector3 center, int band)
        {
            float radius = band == 0 ? .24f : band == 1 ? .33f : .38f;
            for (int i = 0; i < 10; ++i)
            {
                bool mist = i >= 6;
                float angle = i * 2.40f + band * .85f;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float jitter = Mathf.Sin(3.7f * i + band);
                var origin = center + outward * (radius + .035f * jitter) + Vector3.up * (.055f * jitter);
                var velocity = outward * (mist ? .58f : 1.25f + .30f * jitter)
                    + Vector3.up * (mist ? .32f : .15f + .25f * jitter);
                SorceryParticles.Emit(emitter, origin, velocity,
                    new Color(.76f, .91f, 1f, mist ? .18f : .55f),
                    mist ? .28f : .16f, mist ? .32f + .05f * jitter : .049f + .01f * jitter);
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
            ClearShoulders();
            surfaceGlow?.Dispose(); surfaceGlow = null;
            sfx?.Dispose(); sfx = null;
            audio?.Dispose(); audio = null;
            vfx?.Dispose(); vfx = null;
            QuickThrowDebugMarker.Particles=null;
            recallHand?.Dispose(); recallHand = null;
            if (wardSpray) particles?.Release(wardSpray);
            wardSpray = null;
            particles?.Dispose(); particles = null;
            config = null;
        }
        private void OnDestroy() => Shutdown();
        private void OnDisable() => Shutdown();
    }
}
