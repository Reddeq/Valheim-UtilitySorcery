using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Anomalies;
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
        private AudioSource source, anomalyHum;
        private ConfigEntry<bool> humEnabled;
        private ConfigEntry<float> humVolume, humRadius, humWorldGain, humMusicGain;
        private float anomalyBlend, humBlend;
        private float nonAnomalyWorldGain=1f, nonAnomalyMusicGain=1f;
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
            var anomalySection = SorceryConfigSections.Anomalies;
            humEnabled = config.Bind(anomalySection, "HumEnabled", true,
                "Enable local anomaly resonance and distance-based world/music attenuation.");
            humVolume = config.Bind(anomalySection, "HumVolume", .75f,
                new ConfigDescription("Maximum anomaly hum volume, routed through the GUI mixer.", new AcceptableValueRange<float>(0f,1f)));
            humRadius = config.Bind(anomalySection, "HumRadius", 18f,
                new ConfigDescription("Distance at which the continuous anomaly hum begins.", new AcceptableValueRange<float>(4f,50f)));
            humWorldGain = config.Bind(anomalySection, "HumWorldGain", .025f,
                new ConfigDescription("World SFX fraction retained next to an anomaly.", new AcceptableValueRange<float>(.001f,1f)));
            humMusicGain = config.Bind(anomalySection, "HumMusicGain", .01f,
                new ConfigDescription("Music fraction retained next to an anomaly.", new AcceptableValueRange<float>(0f,1f)));
            registry = new SorceryAudioRegistry(log);
            registry.Register(SorceryAudioIds.TranceAmbient, SorceryAssets.Audio.TranceAmbient,
                pcm => TranceAudioLoop.Normalize(TranceAudioLoop.Prepare(pcm.Samples, pcm.Channels, pcm.SampleRate, TranceAudioLoop.CrossfadeSeconds)));
            const string humId = "anomaly_hum";
            // The prepared WAV is already crossfaded and peak-normalized.
            // Do not crossfade it again or synthesize a replacement.
            var humResource = "ReddeqsUtilitySorcery.Assets.anomaly_hum.wav";
            if (typeof(TranceAudioController).Assembly.GetManifestResourceInfo(humResource)!=null)
                registry.Register(humId,humResource);
            else log.LogWarning("[AnomalyAudio] Optional anomaly_hum.wav missing; hum and its attenuation disabled.");
            var clip = registry.Resolve(SorceryAudioIds.TranceAmbient);
            var humClip = registry.Resolve(humId);
            if (!clip && !humClip) { enabled = false; return; }
            var root = new GameObject("SorceryTranceMenuAudio");
            root.transform.SetParent(transform, false);
            source = root.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = true; source.clip = clip;
            source.spatialBlend = 0; source.dopplerLevel = 0; source.volume = 0;
            source.ignoreListenerPause = true; source.priority = 32;
            source.bypassEffects = true; source.bypassListenerEffects = true;
            source.bypassReverbZones = true; source.reverbZoneMix = 0;
            if (humClip)
            {
                var humRoot = new GameObject("SorceryAnomalyHum");
                humRoot.transform.SetParent(transform,false);
                anomalyHum = humRoot.AddComponent<AudioSource>();
                anomalyHum.clip=humClip;anomalyHum.loop=true;anomalyHum.playOnAwake=false;
                anomalyHum.spatialBlend=0f;anomalyHum.dopplerLevel=0f;anomalyHum.volume=0f;
                anomalyHum.priority=24;anomalyHum.bypassEffects=true;anomalyHum.bypassListenerEffects=true;
                anomalyHum.bypassReverbZones=true;anomalyHum.reverbZoneMix=0f;
            }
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
            var whisperTarget = source.clip ? WhisperTarget(trance, awakening, sight, clairvoyanceWhisper.Value) : 0f;
            var shouldPlay = whisperTarget > 0f;
            // All three states share a single source, not overlapping loops.
            var duration = !trance && !awakening && (sight || wasClairvoyance)
                ? clairvoyanceTransition.Value : transitionSeconds.Value;
            if (!PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player) || player.IsDead())
            {
                ResetGains();
                source.Stop(); source.volume = 0f; StopHum(); RestoreWorld(); RestoreMusic();
                return;
            }
            var audio = AudioMan.instance;
            var nativeGain = RouteMenuAudio(audio);
            if (shouldPlay && !source.isPlaying) { source.volume = 0; source.Play(); }
            var dt = Time.unscaledDeltaTime;
            var whisperGain = whisperFade.Tick(whisperTarget, duration, dt);
            float proximity=AnomalyManager.AudioProximity(player,humRadius.Value,out bool absorbing);
            bool canHum=anomalyHum && anomalyHum.clip && humEnabled.Value && humVolume.Value>0f
                && nativeGain>0f && !player.IsTeleporting() && !player.InCutscene()
                && !trance && !OdinAwakeningEncounter.IsEncounterActive;
            // Even if the GUI group is assigned, respect the user's GUI mute;
            // never silence the world in exchange for an inaudible hum.
            if(canHum && audio && audio.m_masterMixer && audio.m_masterMixer.GetFloat("GuiVol",out var guiDb)
                && guiDb<=-80f)canHum=false;
            anomalyBlend=AnomalyAudioMix.FocusBlend(anomalyBlend,canHum?proximity:0f,absorbing,dt,2.5f);
            humBlend=AnomalyAudioMix.FocusBlend(humBlend,canHum?proximity:0f,absorbing,dt,canHum?1.25f:.4f);
            if(anomalyHum)
            {
                if(humBlend>0f && !anomalyHum.isPlaying){anomalyHum.volume=0f;anomalyHum.Play();}
                anomalyHum.volume=humVolume.Value*humBlend*nativeGain;
                if(humBlend<=0f && anomalyHum.isPlaying)anomalyHum.Stop();
            }
            source.volume = volume.Value * whisperGain * nativeGain * (1f-anomalyBlend);
            // One owner for both mixer gains. Never stack independent gain
            // writers: choose the stronger attenuation while modes overlap.
            worldBlend = Mathf.MoveTowards(worldBlend, trance || OdinRitual.Atmosphere ? 1f : 0f, Time.unscaledDeltaTime / transitionSeconds.Value);
            nonAnomalyWorldGain=Mathf.Lerp(1f,worldVolume.Value,Mathf.SmoothStep(0f,1f,worldBlend));
            DuckWorld(audio ? audio.m_masterMixer : null, AnomalyAudioMix.Combined(nonAnomalyWorldGain,humWorldGain.Value,anomalyBlend));
            var musicGain = musicFade.Tick(MusicTarget(trance, awakening, musicVolume.Value, sight, clairvoyanceMusic.Value), duration, dt);
            nonAnomalyMusicGain=musicGain;
            DuckMusic(AnomalyAudioMix.Combined(nonAnomalyMusicGain,humMusicGain.Value,anomalyBlend));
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
            if (anomalyHum && anomalyHum.outputAudioMixerGroup != guiGroup) anomalyHum.outputAudioMixerGroup=guiGroup;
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
        private void DuckWorld(AudioMixer current, float gain)
        {
            if (mixer != current) RestoreWorld();
            if (gain >= 1f) { RestoreWorld(); return; }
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
            var desired = Mathf.Max(-80, baselineDb + 20 * Mathf.Log10(Mathf.Max(.001f,gain)));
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
            anomalyBlend=humBlend=0f;
            nonAnomalyWorldGain=nonAnomalyMusicGain=1f;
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
        // Called synchronously before sending the interaction claim and again
        // before the absorption riser. No release tail or dependence on the
        // next LateUpdate; preserve unrelated trance/Clairvoyance gains.
        internal void ReleaseAnomalyFocus()
        {
            if(anomalyBlend<=0f && humBlend<=0f)return;
            anomalyBlend=humBlend=0f;StopHum();
            var audio=AudioMan.instance;
            DuckWorld(audio?audio.m_masterMixer:null,nonAnomalyWorldGain);
            DuckMusic(nonAnomalyMusicGain);
        }
        private void StopHum()
        {
            if(anomalyHum){anomalyHum.Stop();anomalyHum.volume=0f;}
        }
        private void OnDisable()
        {
            active = false; ResetGains();
            if (source) { source.Stop(); source.volume = 0; }
            StopHum();
            RestoreMusic();
            RestoreWorld();
        }
        private void OnDestroy()
        {
            if (screen != null) { screen.TranceStarted -= Enter; screen.TranceEnded -= Exit; }
            OnDisable();
            if (source) Destroy(source.gameObject);
            if (anomalyHum) Destroy(anomalyHum.gameObject);
            registry?.Dispose();
        }
    }
}
