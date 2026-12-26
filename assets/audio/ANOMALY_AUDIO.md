# Anomaly hum

Source: [Magic Portal Hum — Qvantor](https://freesound.org/people/Qvantor/sounds/880775/), CC0 1.0 (https://creativecommons.org/publicdomain/zero/1.0/). Replaces Humming Magical Orb.

Prepared file: `assets/audio/anomaly_hum.wav`. From the supplied 48 kHz stereo PCM24 WAV, take seconds 0.75–4.95, remove DC offset and overlap the last 0.85 s with the first 0.85 s using smoothstep, rotating to start immediately after the overlapped head. Normalize to approximately -3 dBFS peak. Output: 3.35 s, 48 kHz signed PCM16 stereo. The source fade-in and long tail are omitted. This is a ready-to-loop WAV; no further runtime processing is required.

Place the prepared file in the above path before building the mod. It is embedded in the DLL automatically. Without the file the mod logs a warning and disables this effect, including its world/music ducking; other anomaly cues are unaffected. No runtime network downloads.

Defaults in the Anomalies config section:
- HumEnabled=true
- HumRadius=18 m (full intensity at 2 m)
- HumVolume=0.75
- HumWorldGain=0.025 (2.5% world SFX retained)
- HumMusicGain=0.01 (1% music retained)

Both private anomaly types emit the hum whether or not Clairvoyance is active. The detector and interface remain on the GUI channel. The hum and all three absorption cues instead use dry 2D AudioSources with no native mixer group, bypass source/listener effects and reverb, and manually apply only the exposed GuiVol user gain. AudioListener master volume and pause still apply. This explicitly avoids any shared mixer hierarchy or snapshot ducking. Compatibility: NotSoLoud 1.0.1 can assign SFX to unrouted sources during Play/PlayScheduled; the four private anomaly sources therefore verify and restore their independent route and explicit configured gain after playback starts (and while playing). This does not disable or modify NotSoLoud for other sounds. The diagnostic [AnomalyAudio] lines report the route/gain observed immediately after Play, the final route/gain, SfxVol, GuiVol and listener state. The final route should read direct even at full proximity. If GuiVol is unavailable, the configured anomaly volume and AudioListener gain are used. The hum is independent of collision geometry. On interaction, keep the current hum and world/music attenuation while the server claim is pending. On confirmed absorption, fade the hum against the rising riser using the cue duration (capped at the first impact); the hum is silent by the end of the riser. Keep the actual pre-interaction attenuation unchanged through the first impact and departure windup. At the second departure impact, begin a smooth 2.5 s recovery of both world and music to their normal levels, independently of the remaining reverb/dust tail. The ordinary distance-based release also fades over 2.5 s; unrelated trance/Clairvoyance attenuation remains intact. The existing TranceAudioController owns all world/music attenuation, respecting other trance/awakening/Clairvoyance modes and restoring the native baseline on teardown. No additional low-pass effect is applied to the game's mixer.

Manual checks: approach and retreat from both anomaly types; turn Clairvoyance on/off; open/close trance; absorb and let a spatial anomaly expire; disable HumEnabled and mute GUI volume; die or leave world; verify native audio returns and that no separate effect overwrites the mixer gains. Check startup for "Loaded sorcery audio: anomaly_hum".

### Hidden anomaly glass fracture
- HenKonen, "Glass Breaking", Freesound, CC0 1.0: https://freesound.org/people/HenKonen/sounds/757209/
- Public HQ preview: https://cdn.freesound.org/previews/757/757209_10938187-hq.mp3
- Source SHA256: C86DC1613305BDFCCF573B2643142449C9844CAFD984312A1FFCF76847003CD1
- Trimmed from first transient; mono 44.1 kHz PCM16, gentle 145 Hz highpass, short fade, peak normalized to 0.86. Used as a one-shot at each new fracture stage.
