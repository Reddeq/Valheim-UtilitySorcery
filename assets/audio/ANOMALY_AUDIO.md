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

Both private anomaly types emit the hum whether or not Clairvoyance is active. The detector and interface remain on the GUI channel. This is a local perceptual 2D loop, independent of collision geometry. On interaction, the hum stops and anomaly-specific world/music attenuation is removed immediately, before the claim request and riser. Both stay disabled throughout absorption (including the departure tail). The ordinary distance-based release still fades over 2.5 s; unrelated trance/Clairvoyance attenuation remains intact. The existing TranceAudioController owns all world/music attenuation, respecting other trance/awakening/Clairvoyance modes and restoring the native baseline on teardown. No additional low-pass effect is applied to the game's mixer.

Manual checks: approach and retreat from both anomaly types; turn Clairvoyance on/off; open/close trance; absorb and let a spatial anomaly expire; disable HumEnabled and mute GUI volume; die or leave world; verify native audio returns and that no separate effect overwrites the mixer gains. Check startup for "Loaded sorcery audio: anomaly_hum".
