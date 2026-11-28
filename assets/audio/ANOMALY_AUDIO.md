# Anomaly hum

Source: [Humming Magical Orb — SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/670641/), CC0 1.0 (https://creativecommons.org/publicdomain/zero/1.0/).

Prepared file: `assets/audio/anomaly_hum.wav`. From the supplied stereo MP3, decode to mono at 24 kHz, take seconds 48–74, overlap the last two seconds with the first two seconds using smoothstep and rotate the loop to start immediately after the overlapped head. Remove DC offset and normalize to approximately -3 dBFS peak. Output: 24 s, signed PCM16 mono. This is a ready-to-loop WAV; no further runtime processing is required.

Place the prepared file in the above path before building the mod. It is embedded in the DLL automatically. Without the file the mod logs a warning and disables this effect, including its world/music ducking; other anomaly cues are unaffected. No runtime network downloads.

Defaults in the Anomalies config section:
- HumEnabled=true
- HumRadius=18 m (full intensity at 2 m)
- HumVolume=0.75
- HumWorldGain=0.025 (2.5% world SFX retained)
- HumMusicGain=0.01 (1% music retained)

Both private anomaly types emit the hum whether or not Clairvoyance is active. The detector and interface remain on the GUI channel. This is a local perceptual 2D loop, independent of collision geometry. During absorption, the loop fades out in 0.4 s while the world remains attenuated until the departure hit; ordinary volume then recovers in 2.5 s. The existing TranceAudioController owns all world/music attenuation, respecting other trance/awakening/Clairvoyance modes and restoring the native baseline on teardown. No additional low-pass effect is applied to the game's mixer.

Manual checks: approach and retreat from both anomaly types; turn Clairvoyance on/off; open/close trance; absorb and let a spatial anomaly expire; disable HumEnabled and mute GUI volume; die or leave world; verify native audio returns and that no separate effect overwrites the mixer gains. Check startup for "Loaded sorcery audio: anomaly_hum".
