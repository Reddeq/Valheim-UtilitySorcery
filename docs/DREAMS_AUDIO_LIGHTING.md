# Dream music and interior lighting

## Installed-assembly audit

Inspected the installed Valheim 1.0.21 `assembly_valheim.dll`, Unity audio and
UnityWebRequest assemblies, and Jötunn (the installed dependency, not an online
API signature). Jötunn supplies prefab lifecycle integration; no music manager
is exposed by this installed Jötunn assembly.

`MusicMan.Update` runs `UpdateCurrentMusic`, combat updates, native proximity
volume calculation and `UpdateMusic`. The selector's order is cinematics,
intro/respawn, events, locations, sailing, triggers, environment music.
`LocationMusic` alone therefore cannot guarantee uninterrupted dream music.
`StartMusic(NamedMusic)` queues a track and does not restart an already-current
track with the same name. `UpdateMusic` owns the single source, sequential fades,
looping and native mixer route. Its source gain includes `m_masterMusicVolume`.
Even a looping track is stopped near the end when `Settings.ContinousMusic` is
false, so Dreams guards `StopMusic` while active instead of changing that setting.
`AudioMan` exposes separate SFX/GUI channels; music is routed by `MusicMan`.

## Music implementation

`DreamMusicController` is created only by the existing graphics/client branch
of plugin initialization. It belongs to the plugin/local run, not `DreamRoom`.
The local character context keeps it active across floor preparation and all
four dungeon/arena transition combinations. Death/reward/return stop selection;
world teardown, component disable and plugin shutdown release resources.

The controller queues one non-ambient looping `NamedMusic` directly through
the verified private native method, with a 2.5-second fade. The normal selector
and competing start/stop requests are guarded only while Dreams owns that
client's source, including the exit fade. Native proximity volume zones and
event music ducking cannot silence the dream track. The event mixer parameter
is restored on release. Outside Dreams all patches pass through.

There is no additional AudioSource. Native master music volume, including zero,
continues to apply. `TranceAudioController` already ducks that native master gain;
Dreams neither writes the master gain nor adds a second attenuation controller.
SFX and ability audio remain on their existing routes.

The full official recording is supplied as `Audio/the_northern_path.ogg` beside
the installed DLL. UnityWebRequest loads only a `file:` URI with `streamAudio`;
no internet or managed full-track PCM array is required. Requests and streamed
clips are disposed/destroyed after playback ends and during teardown. A missing,
invalid or failed clip logs one warning and retains silent exclusive ownership
for the active dream. Failure is cached until world reset. A successful track
can be loaded again for a subsequent run. Track selection is represented by a
`NamedMusic`, independent of floor lifetime, so additional profiles can later
select clips without moving audio ownership into rooms.

The build, publish output, local Test deployment and Thunderstore ZIP include
the same DLL-relative Audio directory and adjacent attribution. The ZIP's
explicit `BepInEx/plugins/...` routing preserves that layout in Gale/Thunderstore.

## Verification and limits

`--dream-music`: 20 pure lifecycle and compiled-IL checks passed. These cover
loading/failure ownership, all floor transitions, exit fade ownership, reset and
resume, no duplicate sources/PCM arrays, settings isolation and world teardown.
They do not execute Unity audio or constitute an in-game listening test.

Release compilation uses real installed dependencies. Existing MSB3277 conflicts
for System.Net.Http and System.IO.Compression are also present in earlier local
build logs; no new C# warning was introduced.

Other audio mods that patch the same private MusicMan methods, replace its source,
write the same mixer parameter, or skip the patched methods can conflict.
The master gain remains subject to other mods and the trance controller.
Harmony integration and actual streamed decoding require the in-game checks below.

## Manual playtests (not yet run)

1. Enter and resume a saved dream; verify one continuous track and no Meadows music.
2. Traverse Dungeon → Dungeon, Dungeon → Arena, Arena → Dungeon, Arena → Arena;
   verify playback position continues, including long floor preparation.
3. Listen past 3:22 with continuous ambient music both off and on; verify looping.
4. Set music volume to zero, then restore it; open/close trance and verify ducking.
5. Wake, die and trigger failed preparation; verify a smooth exit and normal music.
6. Disconnect, switch world, restart the server, disable/unload the plugin and
   resume; verify no old clip or ownership remains.
7. Remove/corrupt the OGG before entry; expect one warning, silent Dreams and
   ordinary music after exit. Restore the file and reconnect.
8. Install the produced ZIP with Gale; verify offline access to Audio and attribution.
9. On a dedicated server, keep one player dreaming and another outside; verify
   only the dreaming client changes music and lighting.
