# Trance rune interaction SFX

- `trance_rune_click.wav`: Menu FX 01 by Nightflame (https://freesound.org/people/Nightflame/sounds/397604/), CC0 1.0 (https://creativecommons.org/publicdomain/zero/1.0/). Mono PCM16 at 44100 Hz, 305 ms.
- Preparation: peak level matched to 0.67 full scale and a 5 ms end fade; original timing and sample rate retained. Source SHA-256: `bce917941e9a0043f82e260ef2299c81b2ddf4de5a59700b77e592d136b79b51`.
- Played locally only for accepted rune interactions through the trance GUI audio route.

# Clairvoyance transition SFX

- `clairvoyance_activate.wav`: first variation of Magic - Blast or Whoosh by Vrymaa.
- `clairvoyance_deactivate.wav`: third variation of the same recording.
- Source: https://freesound.org/people/Vrymaa/sounds/802725/
- The two user-supplied edits are embedded and played locally on real session transitions; existing whisper audio is unchanged.

# Supplied Telekinesis SFX

The four original recordings remain unchanged in the user's separate SFX source
directory. Only the prepared game WAV files are embedded. SHA-256 hashes, native
source formats, selected source intervals and output measurements are recorded in
`telekinesis-sfx.json`.

| Original | Game file | Duration | Preparation |
| --- | --- | --- | --- |
| telekinezis_loop.mp3 | telekinesis_loop.wav | 36.78 s | 80 ms smooth loop crossfade |
| impulse.mp3 | impulse.wav | 3.96 s | Remove technical silence, preserve audible tail |
| recall.mp3 | recall.wav | 2.68 s | Preserve original crescendo |
| recall_catch.wav | recall_catch.wav | 0.44 s | One variation, original interval 6.50–6.94 s |

All game files are PCM16, stereo, 44100 Hz. One-shots have 3 ms / 5 ms boundary
fades. There is no normalization, compression, pitch processing or synthesis.
The old grab/throw recordings remain historical source assets, outside the DLL.

To reproduce with an existing FFmpeg executable and NumPy, run from the repository:

```text
python tools/PrepareTelekinesisAudio.py --source <original-sfx-directory> --ffmpeg <ffmpeg-executable>
```

These are preparation tools, not game dependencies. No MP3 decoding happens in
Valheim. Original files are never written; preparation verifies their hashes.

The catch recording includes the following original attribution:

- Artist: Andrew Sung
- Title: grabbing props or weapon sounds
- Album: grabbing sounds
- Comment: belongs to Andrew Sung.
- Date: 2024; genre: Sound Clip; track: 01

No license information accompanied the supplied files; none has been inferred.
The other three files provided no authorship/license metadata.

The loop seam's maximum channel step is 0.009186 full scale, below the recording's
99th-percentile adjacent sample step of 0.012970. This measurement is not a
listening test; in-game listening and final volume balancing are still required.
