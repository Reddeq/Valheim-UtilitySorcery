using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using UnityEngine;
using UnityEngine.Audio;

namespace ReddeqsUtilitySorcery.Audio
{
    // Client-only menu audio outlives individual overlays so normal exits can fade out.
    internal sealed class TranceAudioController : MonoBehaviour
    {
        // Verified in AudioMan.SetSFXVolume: world and GUI use separate exposed parameters.
        // Write only SfxVol; AudioMan.SetSFXVolume would also attenuate interface feedback.
        private const string WorldVolumeParameter = "SfxVol";
        private SorceryUI screen;
        private SorceryAudioRegistry registry;
        private AudioSource source;
        private ConfigEntry<bool> ambientEnabled, clairvoyanceAudioEnabled;
        private ConfigEntry<float> clairvoyanceMusic, clairvoyanceWhisper, clairvoyanceTransition;
        private GainFade whisperFade = new GainFade(0f), musicFade = new GainFade(1f);
        private bool wasClairvoyance;
        private ConfigEntry<float> volume, transitionSeconds, worldVolume, musicVolume;
        private ManualLogSource log;
        private AudioMixer mixer;
        private AudioMan routedAudio;
        private AudioMixerGroup guiGroup;
        private bool warnedRouting, reportPlayback;
        private float reportAt;
        private float baselineDb, appliedDb, worldBlend;
        private bool active, ownsVolume, warnedMixer;
        private MusicMan musicOwner;
        private float musicBaseline, musicApplied;
        private bool ownsMusic;

        internal void Initialize(SorceryUI screen, ConfigFile config, ManualLogSource log)
        {
            this.screen = screen; this.log = log;
            ambientEnabled = config.Bind(SorceryConfigSections.TranceAudio, "Enabled", true, "Enable shared client-local trance, awakening and Clairvoyance whispers and audio attenuation.");
            volume = config.Bind(SorceryConfigSections.TranceAudio, "Volume", 0.12f,
                new ConfigDescription("Quiet whisper volume relative to the native GUI sound channel.", new AcceptableValueRange<float>(0f, 1f)));
            transitionSeconds = config.Bind(SorceryConfigSections.TranceAudio, "TransitionSeconds", 1.5f,
                new ConfigDescription("Fade-in, fade-out and world/music-volume transition duration.", new AcceptableValueRange<float>(1f, 2f)));
            worldVolume = config.Bind(SorceryConfigSections.TranceAudio, "WorldVolume", 0.55f,
                new ConfigDescription("Fraction of world SFX volume retained in trance; GUI sounds are unchanged.", new AcceptableValueRange<float>(0.05f, 1f)));
            musicVolume = config.Bind(SorceryConfigSections.TranceAudio, "MusicVolume", 0.2f,
                new ConfigDescription("Fraction of game music volume retained in trance; 1 disables attenuation.", new AcceptableValueRange<float>(0f, 1f)));
            var sightSection = SorceryConfigSections.ClairvoyanceEffects;
            clairvoyanceAudioEnabled = config.Bind(sightSection, "AudioEnabled", true, "Enable local Clairvoyance whispers and music attenuation.");
            clairvoyanceMusic = config.Bind(sightSection, "MusicVolume", .5f,
                new ConfigDescription("Fraction of music volume retained during Clairvoyance.", new AcceptableValueRange<float>(0f, 1f)));
            clairvoyanceWhisper = config.Bind(sightSection, "WhisperVolume", .25f,
                new ConfigDescription("Clairvoyance whisper volume relative to the trance whisper setting.", new AcceptableValueRange<float>(0f, 1f)));
            clairvoyanceTransition = config.Bind(sightSection, "TransitionSeconds", 1.5f,
                new ConfigDescription("Clairvoyance visual and audio transition duration in seconds.", new AcceptableValueRange<float>(.1f, 5f)));
            registry = new SorceryAudioRegistry(log);
            registry.Register(SorceryAudioIds.TranceAmbient, SorceryAssets.Audio.TranceAmbient,
                pcm => TranceAudioLoop.Normalize(TranceAudioLoop.Prepare(pcm.Samples, pcm.Channels, pcm.SampleRate, TranceAudioLoop.CrossfadeSeconds)));
            var clip = registry.Resolve(SorceryAudioIds.TranceAmbient);
            if (!clip) { enabled = false; return; }
            var root = new GameObject("SorceryTranceMenuAudio");
            root.transform.SetParent(transform, false);
            source = root.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = true; source.clip = clip;
            source.spatialBlend = 0; source.dopplerLevel = 0; source.volume = 0;
            source.ignoreListenerPause = true; source.priority = 32;
            source.bypassEffects = true; source.bypassListenerEffects = true;
            source.bypassReverbZones = true; source.reverbZoneMix = 0;
            screen.TranceStarted += Enter;
            screen.TranceEnded += Exit;
        }
        private void Enter(Player player)
        {
            if (!isActiveAndEnabled) return;
            active = true; reportPlayback = true; reportAt = Time.unscaledTime + transitionSeconds.Value + 0.1f;
        }
        private void Exit() => active = false;
        private void LateUpdate()
        {
            if (!source) { RestoreWorld(); RestoreMusic(); return; }
            if (!screen) active = false;
            var trance = active && screen && screen.IsOpen && ambientEnabled.Value;
            var awakening = OdinAwakeningEncounter.IsEncounterActive && ambientEnabled.Value;
            var player = Player.m_localPlayer;
            var sight = ambientEnabled.Value && clairvoyanceAudioEnabled.Value
                && PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
                && !player.IsDead() && !player.IsTeleporting() && (ClairvoyanceSession.IsActive(player) || OdinRitual.Preview(player));
            var whisperTarget = WhisperTarget(trance, awakening, sight, clairvoyanceWhisper.Value);
            var shouldPlay = whisperTarget > 0f;
            // All three states share a single source, not overlapping loops.
            var duration = !trance && !awakening && (sight || wasClairvoyance)
                ? clairvoyanceTransition.Value : transitionSeconds.Value;
            if (!PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player))
            {
                ResetGains();
                source.Stop(); source.volume = 0f; RestoreWorld(); RestoreMusic();
                return;
            }
            var audio = AudioMan.instance;
            var nativeGain = RouteMenuAudio(audio);
            if (shouldPlay && !source.isPlaying) { source.volume = 0; source.Play(); }
            var dt = Time.unscaledDeltaTime;
            var whisperGain = whisperFade.Tick(whisperTarget, duration, dt);
            source.volume = volume.Value * whisperGain * nativeGain;
            // The awakening is a world encounter: leave footsteps, combat,
            // caws and teleport effects alone. One loop and one music owner
            // serve both modes, so overlapping transitions cannot stack gains.
            worldBlend = Mathf.MoveTowards(worldBlend, trance || OdinRitual.Atmosphere ? 1f : 0f, Time.unscaledDeltaTime / transitionSeconds.Value);
            DuckWorld(audio ? audio.m_masterMixer : null, Mathf.SmoothStep(0f, 1f, worldBlend));
            var musicGain = musicFade.Tick(MusicTarget(trance, awakening, musicVolume.Value, sight, clairvoyanceMusic.Value), duration, dt);
            DuckMusic(musicGain);
            if (whisperGain <= 0f && !shouldPlay && source.isPlaying) source.Stop();
            if (sight && !trance && !awakening) wasClairvoyance = true;
            else if (trance || awakening || whisperGain <= 0f && musicGain >= 1f) wasClairvoyance = false;
            if (reportPlayback && Time.unscaledTime >= reportAt)
            {
                reportPlayback = false;
                if (shouldPlay) log.LogInfo("Trance ambience: playing=" + source.isPlaying + "; sample=" + source.timeSamples
                    + "; volume=" + source.volume + "; route=" + (guiGroup ? guiGroup.name : "direct GUI-volume fallback")
                    + "; listenerVolume=" + AudioListener.volume + "; listenerPaused=" + AudioListener.pause);
            }
        }
        private float RouteMenuAudio(AudioMan audio)
        {
            if (!audio) return 0;
            if (routedAudio != audio)
            {
                routedAudio = audio; guiGroup = audio.m_guiMixer;
                if (!guiGroup && audio.m_masterMixer)
                {
                    // If the public m_guiMixer reference is unassigned, resolve the actual
                    // mixer groups once per AudioMan, never through scene-wide searches.
                    foreach (var group in audio.m_masterMixer.FindMatchingGroups(string.Empty))
                        if (group && group.name.IndexOf("gui", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        { guiGroup = group; break; }
                }
            }
            if (source.outputAudioMixerGroup != guiGroup) source.outputAudioMixerGroup = guiGroup;
            if (guiGroup) return 1;
            if (!warnedRouting)
            {
                warnedRouting = true;
                log.LogWarning("Trance GUI mixer group unavailable; using a non-spatial dry source with native GuiVol attenuation.");
            }
            // A missing routing reference must not silently disable the entire ambience.
            // GuiVol is verified in AudioMan.SetSFXVolume; the user's mute still applies.
            if (!audio.m_masterMixer || !audio.m_masterMixer.GetFloat("GuiVol", out var db)) return 0;
            return db <= -80 ? 0 : Mathf.Clamp01(Mathf.Pow(10, db / 20));
        }
        private void DuckWorld(AudioMixer current, float strength)
        {
            if (mixer != current) RestoreWorld();
            if (strength <= 0) { RestoreWorld(); return; }
            if (!current) return;
            if (!ownsVolume)
            {
                if (!current.GetFloat(WorldVolumeParameter, out baselineDb))
                {
                    if (!warnedMixer) { warnedMixer = true; log.LogWarning("Trance world attenuation unavailable: SfxVol was not exposed by the native mixer."); }
                    return;
                }
                mixer = current; appliedDb = baselineDb; ownsVolume = true;
            }
            if (!mixer.GetFloat(WorldVolumeParameter, out var observed)) return;
            // Respect another mod or the game changing volume during the transition.
            // Never repeatedly multiply an already attenuated value or save PlayerPrefs.
            if (Mathf.Abs(observed - appliedDb) > 0.01f) baselineDb = observed;
            var desired = Mathf.Max(-80, baselineDb + 20 * Mathf.Log10(Mathf.Lerp(1, worldVolume.Value, strength)));
            if (Mathf.Abs(desired - observed) > 0.001f && !mixer.SetFloat(WorldVolumeParameter, desired))
            { RestoreWorld(); return; }
            appliedDb = desired;
        }
        private void RestoreWorld()
        {
            if (ownsVolume && mixer && mixer.GetFloat(WorldVolumeParameter, out var current)
                && Mathf.Abs(current - appliedDb) <= 0.01f) mixer.SetFloat(WorldVolumeParameter, baselineDb);
            ownsVolume = false; mixer = null;
        }
        internal static float MusicTarget(bool trance, bool awakening, float tranceGain,
            bool clairvoyance = false, float clairvoyanceGain = .5f) =>
            awakening ? 0f : trance ? tranceGain : clairvoyance ? clairvoyanceGain : 1f;

        internal static float WhisperTarget(bool trance, bool awakening, bool clairvoyance, float quietGain) =>
            trance || awakening ? 1f : clairvoyance ? quietGain : 0f;

        // Transition from the actual current gain, including rapid toggles.
        // Duration is independent of the size of the gain change.
        internal struct GainFade
        {
            private float value, from, target, progress;
            internal GainFade(float initial)
            { value = from = target = initial; progress = 1f; }

            internal float Tick(float desired, float seconds, float delta)
            {
                if (desired != target)
                { from = value; target = desired; progress = 0f; }
                progress = System.Math.Min(1f, progress + System.Math.Max(0f, delta) / System.Math.Max(.001f, seconds));
                if (progress >= 1f) return value = target;
                var eased = progress * progress * (3f - 2f * progress);
                return value = from + (target - from) * eased;
            }
        }

        private void ResetGains()
        {
            whisperFade = new GainFade(0f);
            musicFade = new GainFade(1f);
            worldBlend = 0f;
            wasClairvoyance = false;
        }

        private void DuckMusic(float gain)
        {
            var current = MusicMan.instance;
            if (musicOwner != current) RestoreMusic();
            if (gain >= 1f) { RestoreMusic(); return; }
            if (!current) return;
            if (!ownsMusic)
            {
                musicOwner = current;
                musicBaseline = musicApplied = MusicMan.m_masterMusicVolume;
                ownsMusic = true;
            }
            // MusicMan.UpdateMusic multiplies its native track fades by this public
            // runtime gain. Do not overwrite its per-frame ducking mixer parameter
            // or save an attenuated value to the user's settings.
            var observed = MusicMan.m_masterMusicVolume;
            if (Mathf.Abs(observed - musicApplied) > 0.000001f) musicBaseline = observed;
            musicApplied = musicBaseline * gain;
            MusicMan.m_masterMusicVolume = musicApplied;
        }
        private void RestoreMusic()
        {
            // A newly created MusicMan has already loaded its own current settings.
            if (ownsMusic && musicOwner && MusicMan.instance == musicOwner
                && Mathf.Abs(MusicMan.m_masterMusicVolume - musicApplied) <= 0.000001f)
                MusicMan.m_masterMusicVolume = musicBaseline;
            ownsMusic = false; musicOwner = null;
        }
        private void OnDisable()
        {
            active = false; ResetGains();
            if (source) { source.Stop(); source.volume = 0; }
            RestoreMusic();
            RestoreWorld();
        }
        private void OnDestroy()
        {
            if (screen != null) { screen.TranceStarted -= Enter; screen.TranceEnded -= Exit; }
            OnDisable();
            if (source) Destroy(source.gameObject);
            registry?.Dispose();
        }
    }
}
