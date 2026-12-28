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

## Rune choice: Odin's crow warning

- `odin_rune_crow.wav`: [Crow Caw](https://freesound.org/people/qubodup/sounds/813115/) by qubodup, edited from Mish7913's CC0 recording Hooded Crow: Panic Cawing. CC0 1.0; the source page credits the original recording.
- Source: publicly playable high-quality MP3 preview (SHA-256 `59FEDB2B9FB986190FA2993D1B34E66C01373B8679E51A6218076999B7822602`), not the login-only FLAC original. Converted to mono PCM16/44.1 kHz, high-passed at 150 Hz, mild +2 dB presence at 2.4 kHz, 3 ms attack and 30 ms tail fade, normalized to 0.93 peak.
- Plays only for rune study, locally and at direct non-spatial gain respecting the user's volume. Does not attenuate the world or music. Awakening's native Hugin cue is unchanged.

## Rune stone fracture

- `odin_rune_stone_break.wav`: [Stone crash](https://freesound.org/people/discofield/sounds/711657/) by discofield, CC0 1.0.
- Public HQ MP3 preview SHA-256 `91CCA28A4C4A9EAE31CDAD60B8E73414B2B3FE261A9779AA719060A2C57A1503`; trimmed to 1.08 s, mono PCM16/44.1 kHz, 65 Hz high-pass, light compression, 2 ms attack and 50 ms tail fade, peak 0.87. Plays once when the chosen stone is studied, at its position.
