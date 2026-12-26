using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    internal sealed class AbilitySFXController : IDisposable
    {
        internal const int ActionVoices = 6, CatchVoices = 3, RecallVoices = 4;
        private readonly SorceryAudioRegistry registry;
        private readonly SorceryEffectConfig config;
        private readonly ManualLogSource log;
        private readonly GameObject sounds;
        private readonly AudioSource feedback, holdSource, clairvoyanceTransition;
        private readonly AudioSource[] actions = new AudioSource[ActionVoices], catches = new AudioSource[CatchVoices];
        private readonly AudioSource[] forceVoices = new AudioSource[4];
        private readonly SfxVoiceBudget forceBudget = new SfxVoiceBudget(4);
        private readonly RecallVoice[] recalls = new RecallVoice[RecallVoices];
        private readonly RecallSfxSlots recallSlots = new RecallSfxSlots(RecallVoices);
        private readonly SfxVoiceBudget actionBudget = new SfxVoiceBudget(ActionVoices), catchBudget = new SfxVoiceBudget(CatchVoices);
        private readonly AbilitySfxState state = new AbilitySfxState();
        private readonly SfxGain holdGain = new SfxGain();
        private Player localPlayer, holdingPlayer;
        private Rigidbody heldBody;
        private ZNetView heldView;
        private float holdStarted, prepareDuration, nextError;
        private bool preparing, shoulderHold, stoppingHold, disposed, errorLogged;

        private sealed class RecallVoice
        {
            internal AudioSource Source;
            internal readonly SfxGain Gain = new SfxGain();
            internal Guid Id;
            internal Rigidbody Body;
            internal RecallFlight Flight;
            internal float InitialRemaining, Envelope;
            internal bool Bed, Retiring;
        }

        internal AbilitySFXController(SorceryAudioRegistry registry, SorceryEffectConfig config, GameObject owner, ManualLogSource log)
        {
            this.registry = registry; this.config = config; this.log = log;
            // No inherited plugin filters, environmental reverb or shared mixer effects.
            sounds = new GameObject("SorceryAbilityFeedbackAudio");
            sounds.transform.SetParent(owner.transform, false);
            feedback = CreateSource(); holdSource = CreateSource(); clairvoyanceTransition = CreateSource();
            holdSource.loop = true;
            for (var i = 0; i < actions.Length; i++) actions[i] = CreateSource();
            for (var i = 0; i < catches.Length; i++) catches[i] = CreateSource();
            for (var i = 0; i < recalls.Length; i++) recalls[i] = new RecallVoice { Source = CreateSource() };
            for (var i = 0; i < forceVoices.Length; i++)
            {
                var voice = new GameObject("CreatureForceVoice");
                voice.transform.SetParent(sounds.transform, false);
                var source = CreateSource(voice);
                source.spatialBlend = 1f; source.minDistance = 8f; source.maxDistance = 45f;
                source.rolloffMode = AudioRolloffMode.Linear;
                forceVoices[i] = source;
            }
            AbilityEffectEvents.Raised += OnEvent;
        }
        private AudioSource CreateSource(GameObject owner = null)
        {
            var source = (owner ? owner : sounds).AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = false; source.spatialBlend = 0f;
            source.outputAudioMixerGroup = null;
            source.bypassEffects = true; source.bypassListenerEffects = true;
            source.bypassReverbZones = true; source.reverbZoneMix = 0f;
            source.dopplerLevel = 0f; source.pitch = 1f;
            return source;
        }
        private void OnEvent(AbilityEffectEvent message)
        {
            if (disposed || !message.Player || message.Player != Player.m_localPlayer) return;
            try
            {
                if (localPlayer != message.Player) { Reset(); localPlayer = message.Player; }
                var command = state.Receive(message.Kind, message.AbilityId, message.OperationId);
                if (command == SfxCommand.None) return;
                // The trance already provided its own UI click for slot changes.
                // Keep interruption/state handling, but avoid the overlapping gameplay cue.
                if (message.Kind == AbilityEffectKind.Selected && !UI.SorceryUI.GameplayBlocked)
                    PlayFeedback(SorceryAudioIds.AbilitySwitch);
                switch (command)
                {
                    case SfxCommand.Hold:
                    case SfxCommand.Prepare: StartHolding(message, command == SfxCommand.Prepare); break;
                    case SfxCommand.Release: StopHolding(0.12f); break;
                    case SfxCommand.Interrupt: StopHolding(0.035f); break;
                    case SfxCommand.Launch:
                        StopHolding(0.035f);
                        PlayVoice(actions, actionBudget, AbilitySfxState.Sound(message.Kind), config.ImpulseVolume.Value);
                        break;
                    case SfxCommand.Feedback:
                        if (message.Kind == AbilityEffectKind.ImpulseCommitted)
                            PlayVoice(actions, actionBudget, SorceryAudioIds.Impulse, config.ImpulseVolume.Value);
                        else if (Time.unscaledTime >= nextError)
                        { nextError = Time.unscaledTime + 0.4f; PlayFeedback(SorceryAudioIds.AbilityError); }
                        break;
                    case SfxCommand.ClairvoyanceActivate:
                    case SfxCommand.ClairvoyanceDeactivate:
                        PlayClairvoyanceTransition(message.Player, command == SfxCommand.ClairvoyanceActivate);
                        break;
                    case SfxCommand.RecallStart: StartRecall(message); break;
                    case SfxCommand.RecallCaught:
                        EndRecall(message.OperationId);
                        PlayVoice(catches, catchBudget, SorceryAudioIds.RecallCatch, config.RecallCatchVolume.Value);
                        break;
                    case SfxCommand.RecallCancel: EndRecall(message.OperationId); break;
                }
            }
            catch (Exception error) { Report(error); Dispose(); }
        }
        // This is a server-confirmed spatial event, independent of the VFX
        // quality toggle and of local cast/hold events.
        internal void PlayCreatureForce(ShockwaveEvent message)
        {
            if (disposed || !Player.m_localPlayer || !ShockwaveState.Valid(message)
                || !ShockwaveProfile.CreatureForce(message.Action)) return;
            if (localPlayer != Player.m_localPlayer) { Reset(); localPlayer = Player.m_localPlayer; }
            if (!LocalAlive(localPlayer) || (localPlayer.transform.position - message.Position).sqrMagnitude > 45f * 45f) return;
            if (state.Receive(AbilityEffectKind.ImpulseCommitted, AbilityIds.Telekinesis, message.Operation) == SfxCommand.None) return;
            var clip = registry.Resolve(SorceryAudioIds.Impulse);
            var volume = config.Volume.Value * config.ImpulseVolume.Value;
            if (!clip || volume <= 0) return;
            var pitch = message.Action == ShockwaveAction.CreaturePull ? .82f : 1.08f;
            var source = forceVoices[forceBudget.Acquire(Time.unscaledTime, clip.length / pitch)];
            source.Stop(); source.transform.position = message.Position;
            source.clip = clip; source.pitch = pitch; source.volume = volume; source.Play();
        }
        // One dedicated local voice: a quick toggle replaces the old transition,
        // never the whisper loop, error/selection feedback or other abilities.
        private void PlayClairvoyanceTransition(Player player, bool activating)
        {
            ClearSource(clairvoyanceTransition);
            if (!LocalAlive(player) || config.Volume.Value <= 0) return;
            var controller = player.GetComponent<ReddeqsUtilitySorcery.Abilities.AbilityController>();
            if (!controller || !controller.isActiveAndEnabled) return;
            var clip = registry.Resolve(activating ? SorceryAudioIds.ClairvoyanceActivate : SorceryAudioIds.ClairvoyanceDeactivate);
            if (!clairvoyanceTransition || !clip) return;
            clairvoyanceTransition.clip = clip;
            clairvoyanceTransition.volume = config.Volume.Value;
            clairvoyanceTransition.Play();
        }
        private void PlayFeedback(string id)
        {
            var clip = registry.Resolve(id);
            if (!feedback || !clip || config.Volume.Value <= 0) return;
            // Feedback may replace feedback, but never an action or a catch tail.
            feedback.Stop(); feedback.clip = clip; feedback.volume = config.Volume.Value; feedback.Play();
        }
        private void PlayVoice(AudioSource[] pool, SfxVoiceBudget budget, string id, float relativeVolume)
        {
            var clip = registry.Resolve(id);
            if (!clip || config.Volume.Value <= 0 || relativeVolume <= 0) return;
            var source = pool[budget.Acquire(Time.unscaledTime, clip.length)];
            source.Stop(); source.clip = clip; source.volume = config.Volume.Value*relativeVolume;
            source.Play();
        }
        // The shoulder preview is deliberately local and has no ZNetView.
        // Reuse the single normal hold voice, its gain envelope and volume settings.
        internal void StartShoulderHold(Player player, Rigidbody body)
        {
            if(disposed || !player || player!=Player.m_localPlayer || !body || !LocalAlive(player))return;
            if(localPlayer!=player){Reset();localPlayer=player;}
            StartHolding(new AbilityEffectEvent(AbilityEffectKind.Grabbed,player,AbilityIds.Telekinesis,body,Guid.Empty,0),false,true);
        }
        internal void StopShoulderHold(Rigidbody body)
        {
            if(!disposed && shoulderHold && ReferenceEquals(heldBody,body))StopHolding(0.035f);
        }
        private void StartHolding(AbilityEffectEvent message, bool prepare, bool preview = false)
        {
            if (!message.Body || !holdSource) return;
            if (holdingPlayer == message.Player && heldBody == message.Body && preparing == prepare && shoulderHold == preview && !stoppingHold) return;
            var clip = registry.Resolve(AbilitySfxState.Sound(message.Kind));
            if (!clip) return;
            // One loop for the local player; a new hold replaces the old operation.
            ClearSource(holdSource); holdGain.Clear();
            holdingPlayer = message.Player; heldBody = message.Body;
            heldView = heldBody.GetComponent<ZNetView>();
            preparing = prepare; shoulderHold = preview; stoppingHold = false; holdStarted = Time.unscaledTime;
            prepareDuration = Mathf.Max(0.08f,message.DurationHint);
            holdGain.To(1,prepare ? 0.08f : 0.12f);
            holdSource.clip = clip; holdSource.volume = 0; holdSource.Play();
        }
        private void StopHolding(float seconds)
        {
            if (!holdingPlayer || stoppingHold) return;
            stoppingHold = true; holdGain.To(0,seconds);
        }
        private void StartRecall(AbilityEffectEvent message)
        {
            var clip = registry.Resolve(SorceryAudioIds.RecallFlight);
            if (!clip || !message.Body) return;
            var flight = message.Body.GetComponent<RecallFlight>();
            if (!flight) return;
            // Extra operations remain silent instead of stealing a return already heard.
            var slot = recallSlots.Acquire(message.OperationId);
            if (slot < 0) return;
            var voice = recalls[slot];
            voice.Id = message.OperationId; voice.Body = message.Body;
            voice.Flight = flight; voice.Retiring = false;
            voice.Envelope = 0;
            voice.InitialRemaining = Mathf.Max(0.06f,message.DurationHint);
            voice.Bed = RecallAudioTiming.NeedsBed(clip.length, voice.InitialRemaining);
            voice.Gain.Clear(); voice.Gain.To(1,0.06f);
            voice.Source.clip = clip; voice.Source.loop = voice.Bed; voice.Source.pitch = 1f; voice.Source.volume = 0;
            voice.Source.timeSamples = Mathf.RoundToInt((voice.Bed ? RecallAudioTiming.QuietStart
                : RecallAudioTiming.Offset(clip.length,voice.InitialRemaining))*clip.frequency);
            voice.Source.Play();
        }
        private void EndRecall(Guid id)
        {
            var slot = recallSlots.Find(id);
            if (slot >= 0 && !recalls[slot].Retiring) Retire(recalls[slot]);
        }
        private static void Retire(RecallVoice voice)
        { voice.Retiring = true; voice.Gain.To(0,0.04f); }
        internal void Tick()
        {
            if (disposed) return;
            try { TickCore(); }
            catch (Exception error) { Report(error); Dispose(); }
        }
        private void TickCore()
        {
            var dt = Time.unscaledDeltaTime;
            var master = config.Volume.Value;
            if (localPlayer != Player.m_localPlayer || !localPlayer)
            { Reset(); localPlayer = Player.m_localPlayer; return; }
            var alive = LocalAlive(localPlayer);
            if (feedback) feedback.volume = alive ? master : 0;
            if (clairvoyanceTransition)
            {
                if (!alive || (clairvoyanceTransition.clip && !clairvoyanceTransition.isPlaying)) ClearSource(clairvoyanceTransition);
                else clairvoyanceTransition.volume = master;
            }
            UpdateVoices(actions, alive ? master*config.ImpulseVolume.Value : 0);
            UpdateVoices(catches, alive ? master*config.RecallCatchVolume.Value : 0);
            UpdateVoices(forceVoices, alive ? master*config.ImpulseVolume.Value : 0);
            if (holdSource && holdSource.clip)
            {
                if (!alive || !heldBody || !heldBody.gameObject.activeInHierarchy
                    || (!shoulderHold && (!heldView || !heldView.IsValid() || !heldView.IsOwner())))
                { if (!stoppingHold) { stoppingHold = true; holdGain.To(0,0.035f); } }
                var progress = preparing ? Mathf.Clamp01((Time.unscaledTime-holdStarted)/prepareDuration) : 1;
                holdSource.volume = master*config.HoldVolume.Value*holdGain.Tick(dt)*(preparing ? Mathf.Lerp(0.65f,1.15f,progress) : 1);
                holdSource.pitch = preparing ? Mathf.Lerp(1,1.04f,progress) : 1;
                if (stoppingHold && holdGain.Value <= 0)
                { ClearSource(holdSource); holdingPlayer = null; heldBody = null; heldView = null; shoulderHold = false; }
            }
            foreach (var voice in recalls)
            {
                if (voice.Id == Guid.Empty) continue;
                if (!voice.Retiring && (!alive || !voice.Body || !voice.Flight || !voice.Flight.enabled)) Retire(voice);
                var envelope = voice.Envelope;
                if (!voice.Retiring)
                {
                    envelope = 1;
                    var remaining = voice.Flight.AudioSecondsRemaining;
                    var clip = voice.Source.clip;
                    if (voice.Bed)
                    {
                        if (!RecallAudioTiming.NeedsBed(clip.length, remaining))
                        {
                            voice.Bed = false; voice.Source.loop = false;
                            voice.Source.timeSamples = Mathf.RoundToInt(RecallAudioTiming.Offset(clip.length,remaining)*clip.frequency);
                        }
                        else
                        {
                            var position = voice.Source.timeSamples/(float)clip.frequency;
                            if (position >= RecallAudioTiming.QuietEnd)
                            { position = RecallAudioTiming.QuietStart; voice.Source.timeSamples = Mathf.RoundToInt(position*clip.frequency); }
                            // Fade around the quiet-region seek; never replay the loud finale in a loop.
                            envelope = RecallAudioTiming.BedGain(position);
                        }
                    }
                    envelope *= Mathf.Lerp(0.65f,1,1-Mathf.Clamp01(remaining/voice.InitialRemaining));
                    voice.Envelope = envelope;
                }
                voice.Source.volume = master*config.RecallVolume.Value*voice.Gain.Tick(dt)*envelope;
                if (voice.Retiring && voice.Gain.Value <= 0) ClearRecall(voice);
            }
        }
        private static bool LocalAlive(Player player) => PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
            && !player.IsDead() && !player.IsTeleporting();
        private static void UpdateVoices(AudioSource[] voices, float volume)
        {
            foreach (var source in voices)
            {
                if (!source) continue;
                source.volume = volume;
                if (source.clip && !source.isPlaying) source.clip = null;
            }
        }
        private static void ClearSource(AudioSource source)
        { if (source) { source.Stop(); source.clip = null; } }
        private void ClearRecall(RecallVoice voice)
        {
            ClearSource(voice.Source); voice.Gain.Clear();
            recallSlots.Release(voice.Id);
            voice.Id = Guid.Empty; voice.Body = null; voice.Flight = null;
        }
        private void Reset()
        {
            ClearSource(holdSource); holdGain.Clear(); holdingPlayer = null; heldBody = null; heldView = null; shoulderHold = false;
            ClearSource(feedback);
            ClearSource(clairvoyanceTransition);
            foreach (var source in actions) ClearSource(source);
            foreach (var source in catches) ClearSource(source);
            foreach (var source in forceVoices) ClearSource(source);
            foreach (var voice in recalls) ClearRecall(voice);
            state.Clear(); nextError = 0;
        }
        private void Report(Exception error)
        {
            if (errorLogged) return;
            errorLogged = true; log.LogWarning("Sorcery SFX failed; gameplay is unaffected: " + error);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; AbilityEffectEvents.Raised -= OnEvent; Reset();
            if (sounds) UnityEngine.Object.Destroy(sounds);
        }
    }
}
