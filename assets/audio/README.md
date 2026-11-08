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

# Dream music

**The Northern Path — Alexander Nakarada — CC BY 4.0**.
[Official source](https://creatorchords.com/music/the-northern-path/),
[license](https://creativecommons.org/licenses/by/4.0/).
The official full MP3 was converted to audio-only Ogg Vorbis, quality 5,
stereo 44100 Hz. Quiet edges trimmed to source interval 0.55–198.5 s, with 20 ms / 50 ms boundary fades. Duration: 197.95 s. No normalization or synthesis; runtime playback gain: 0.75.
See `DREAM_MUSIC_LICENSE.md` for source and output hashes. Only the OGG ships;
Unity streams the local file without a managed full-track PCM allocation.

## Campfire room music

`dream_campfire_harp.wav` is the user-supplied `_style_of_harp.wav`, copied unchanged.
PCM16 WAV, stereo, 44100 Hz, duration 82.124989 seconds.
Source and game file SHA-256: `0D3BDAE4991BE5D6D0C1E534706C4BF3B6F645D38F990CD5CB8C9CBD1E1037AD`.
No trimming, normalization or conversion was applied. Unity streams the DLL-relative
`Audio/dream_campfire_harp.wav`; MusicMan uses the existing 2.5-second fades, looping,
resume and gain 0.5 for this safe-room selection. Merchant and Craftsman keep Haldor.
