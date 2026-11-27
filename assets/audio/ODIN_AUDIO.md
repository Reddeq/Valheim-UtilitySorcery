# Odin awakening audio (optional assets)

Selected CC0 candidates; **not yet downloaded or bundled**. Freesound requires sign-in for original WAV downloads. Audition and edit the originals before publishing. Retain the source credits below when adding assets. No runtime network downloads.

| Asset | Source | Cue |
|---|---|---|
| odin_choir.wav | [szegvari – Myst Men Choir](https://freesound.org/people/szegvari/sounds/619558/) | Seamless loop; distance-driven volume |
| odin_riser.wav | [stuniverso – magic riser](https://freesound.org/people/stuniverso/sounds/761564/) | Starts at 1.15 s; peak before grant at 3.6 s |
| odin_impact.wav | [Qvantor – Cinematic Boom Long Tail](https://freesound.org/people/Qvantor/sounds/879262/) | Grant at 3.6 s |
| odin_departure.wav | [AudioPapkin – Cinematic Woosh SFX-009](https://freesound.org/people/AudioPapkin/sounds/648614/) | Starts at 4.65 s; split during rise; hard cut at 0.345 s into prepared WAV; tail plays after departure |

All four source pages list [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Convert to PCM signed 16-bit WAV, preferably 44.1 or 48 kHz, mono or stereo. Trim/fade grant impact to <=3.4 s. The supplied 2.3 s departure WAV preserves the original attack; measured main impact onset is approximately 0.345 s into this file. Keep its tail: successful ceremony cleanup no longer stops the departure source. If replacing or trimming the start of this file, retune DepartureImpactOffset in OdinRitual.cs to the new impact onset. Prepare choir as a seamless loop, normalize conservatively, and avoid clipping when layers overlap. Files placed in this directory with the names above are embedded by the project automatically. Missing or invalid choir/impact fall back to the existing generated clips; missing riser/departure are silent. No binary audio is included in this commit.
