# Dream music and interior lighting

Safe-room selection now extends this controller: see [Dream safe rooms](DREAMS_SAFE_ROOMS.md) for native Haldor resources, doorway dwell, queue cancellation and clip lifecycle.

## Installed-assembly audit

Inspected the installed Valheim 1.0.21 `assembly_valheim.dll`, Unity audio and
UnityWebRequest assemblies, and Jötunn 2.30.2.0 (the installed dependency, not an online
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

`Location.Awake` creates the prefab named `InteriorEnvironmentZoneForce` above
the world-zone center at location Y + 5000, scales it to (64, 500, 64), and writes
`Location.m_interiorEnvironment` to its `EnvZone.m_environment`.
`InteriorEnvironmentZoneForce` is a prefab name, not a separate API class.
`EnvZone` tracks the local player trigger; `EnvMan.GetEnvironmentOverride` consults
`EnvZone.GetEnvironment`, then queues the named environment locally. This explains
why creating a dummy Location would impose inappropriate world-zone boundaries.
For a forced EnvZone, `OnTriggerStay` also calls `SetForceEnvironment` (unless a
debug environment is active); exit clears the force. That method immediately runs
the native environment update and refreshes reflections. Dreams avoids these
world-environment side effects and copies only camera-local render values.

The installed scene `Assets/Scenes/main.unity` (located through the SoftRef
manifest) contains both native profiles. `EnvMan.SetEnv` sets the directional
light, flat ambient, fog and `_SunColor`, `_AmbientColor`, `_SunFogColor`,
`_SunDir`, `_SkyboxSunDir`. It also changes environment objects, particles and
ambient audio, so Dreams does not invoke it just to obtain lighting.

| Native parameter | Crypt | SunkenCrypt |
| --- | --- | --- |
| m_alwaysDark | true | true |
| Ambient RGB, day and night | (0.313726, 0.313726, 0.313726) | (0.101610, 0.234974, 0.242786) |
| Fog RGB, night | (0.176245, 0.182175, 0.215686) | (0.101610, 0.234974, 0.242786) |
| Sun-fog RGB, night | (0.176349, 0.180255, 0.215427) | (0.101610, 0.234974, 0.242786) |
| Fog density, all times | 0.1 | 0.2 |
| Directional intensity, day and night | 0 | 0 |
| Sun RGB, night (multiplied by zero intensity) | (0.420091, 0.440503, 0.544118) | same |
| Sun angle | 60 degrees | 60 degrees |
| Wet / wind min / wind max | false / 0 / 0 | false / 0 / 0 |
| Ambient list / volume (audited, not overridden) | Crypt / 0.5 | SunkenCrypt / 1 |
| Music day / night (suppressed in Dreams) | forestcrypt / forestcrypt | - / - |

Native darkness comes from zero directional intensity and constant interior
ambient, with fog; it does not require changing global time. The scene's fog
mode is Exponential (2), and `SetEnv` uses flat ambient. Crypt's daytime fog
RGB is (0.176349, 0.180255, 0.215427), a slight difference from night; Dreams fixes
the sample to night so even that difference does not follow the outside clock.

## Interior implementation

`DreamInteriorProfile` derives Crypt/SunkenCrypt from the first saved room's
catalog theme. Existing layout validation already requires one consistent room
set. No serialized field or generator changes. `DreamRoom` attaches the existing
`DreamAtmosphereController` after dungeon geometry passes traversal validation;
arena preparation keeps its existing atmosphere attachment and Misty Meadow values.

The controller reads the live native EnvSetup without cloning or mutating it.
It applies the fixed night sample only around the accepted local main-camera
render, with the existing nested-camera suspend/resume and restoration logic.
It restores the current frame's state, including fog, ambient, reflection gain,
camera backdrop, directional light and both sun-direction shader globals.
Weather geometry is hidden only for that camera. Main-camera world weather and
time selection continue normally; no server weather RPC is involved.

The interior removes outdoor sky reflections (reflection intensity 0) and uses a
solid fog-colored backdrop. These are local isolation choices rather than invented
native EnvSetup fields. Point lights, torches, emissive objects and ability VFX
remain untouched. SunShafts.OnRenderImage is passed through as an ordinary Blit
only for this frame's accepted interior main camera. Image effects may run after
Camera.onPostRender, so the bypass checks a frame-stamped camera/run context;
it does not disable the component or repeatedly destroy its material cache.
Other postprocessing remains unchanged.

Teardown clears the post-effect context. World reset, return and teleport
cancellation already restore any in-progress camera snapshot. Room disable and
destruction restore state and unsubscribe, including failed/stale preparation.
The gate also checks the enabled local manager, living local player, run/revision,
room readiness and position. Other clients and dedicated servers never receive
these render overrides. If another mod removes a required native EnvSetup, the
controller logs once per scene/room and leaves that unsupported profile unapplied.

## Music implementation

`DreamMusicController` is created only by the existing graphics/client branch
of plugin initialization. It belongs to the plugin/local run, not `DreamRoom`.
The local character context keeps it active across floor preparation and all
four dungeon/arena transition combinations. Death/reward/return stop selection;
world teardown, component disable and plugin shutdown release resources.

The controller starts a one-shot intro, then repeats only the main loop through
the native source. Entry and safe-room switches retain the 2.5-second native fade;
the natural intro-to-loop handoff preserves gain without another fade. The normal selector
and competing start/stop requests are guarded only while Dreams owns that
client's source, including the exit fade. Native proximity volume zones and
event music ducking cannot silence the dream track. The event mixer parameter
is restored on release. Outside Dreams all patches pass through.

There is no additional AudioSource. Native master music volume, including zero,
continues to apply. `TranceAudioController` already ducks that native master gain;
Dreams neither writes the master gain nor adds a second attenuation controller.
SFX and ability audio remain on their existing routes.

The recording is supplied as `Audio/the_northern_path_intro.ogg` (30.2 seconds)
and `Audio/the_northern_path_seamless_loop.ogg` (106.666667 seconds), beside the
installed DLL, at playback gain 0.75. Entering through the bed starts the intro,
then only the loop repeats. Leaving resets this sequence; reentering the same saved
dream starts the intro again. No dream ID is used for music sequencing, and floor
changes do not restart it. Safe rooms retain their existing selection and
fades; an interrupted intro resumes at its saved position, even after a long visit.
After the intro completes, returning from a safe room selects only the main loop.
UnityWebRequest loads only local `file:` URIs with `streamAudio`;
no internet or managed full-track PCM array is required. Requests and streamed
clips are disposed/destroyed after playback ends and during teardown. A missing,
invalid or failed main clip logs one warning and retains exclusive ownership
with a silent main selection; loaded native safe-room tracks can still play.
Failure is cached until the next entry or world reset. A successful track
can be loaded again for a subsequent run. Track selection is represented by a
`NamedMusic`, independent of floor lifetime, so additional profiles can later
select clips without moving audio ownership into rooms.

The build, publish output, local Test deployment and Thunderstore ZIP include
the same DLL-relative Audio directory and adjacent attribution. The ZIP's
explicit `BepInEx/plugins/...` routing preserves that layout in Gale/Thunderstore.

## Verification and limits

`--dream-music`: pure lifecycle and compiled-IL checks cover intro completion,
safe-room interruptions, a fresh intro on the next entry, and resource cleanup, plus
loading/failure ownership, all floor transitions, exit fade ownership, reset and
resume, no duplicate sources/PCM arrays, settings isolation and world teardown.
They do not execute Unity audio or constitute an in-game listening test.

`--dream-atmosphere`: 112 checks passed, covering music plus interior profile
selection, all four historical layout fixtures, current generator themes,
unchanged serialization, paired rendering setters/restoration, shader and weather
lifecycle, nested/abandoned cameras, arena integration, save/restart/transition
compatibility. Rendering checks combine pure lifecycle logic and compiled-IL
invariants; actual Unity rendering has not been run.

The full OGG decoded successfully with FFmpeg. Release build, Test-profile DLL
and audio hashes, adjacent attribution, and ZIP entry contents were verified.

Release compilation uses real installed dependencies. Existing MSB3277 conflicts
for System.Net.Http and System.IO.Compression are also present in earlier local
build logs; no new C# warning was introduced.

Other audio mods that patch the same private MusicMan methods, replace its source,
write the same mixer parameter, or skip the patched methods can conflict.
The master gain remains subject to other mods and the trance controller.
Harmony integration and actual streamed decoding require the in-game checks below.
Mods replacing EnvSetup, camera callbacks, SunShafts or global render settings can
also conflict; shader/pipeline changes need a new installed-assembly audit.

## Manual playtests (not yet run)

1. Enter and resume a saved dream; verify the main track outside safe rooms and no Meadows music.
2. Traverse Dungeon → Dungeon, Dungeon → Arena, Arena → Dungeon, Arena → Arena;
   verify playback position continues, including long floor preparation.
3. Listen through the 30.2-second intro and multiple main-loop repetitions with
   continuous ambient music both off and on; verify the intro does not repeat.
4. Set music volume to zero, then restore it; open/close trance and verify ducking.
5. Wake, die and trigger failed preparation; verify a smooth exit and normal music.
6. Disconnect, switch world, restart the server, disable/unload the plugin and
   resume; verify no old clip or ownership remains.
7. Remove/corrupt the OGG before entry; expect one warning, silent Dreams and
   ordinary music after exit. Restore the file and reconnect.
8. Install the produced ZIP with Gale; verify offline access to Audio and attribution.
9. On a dedicated server, keep one player dreaming and another outside; verify
   only the dreaming client changes music and lighting.
10. Enter Forest Crypt in daylight and at night; compare darkness and fog. Repeat
    for Sunken Crypt. Check both nearby surfaces and distant doorways.
11. Carry torches and luminous items; cast UtilitySorcery abilities. Verify all
    local lights and VFX still illuminate rooms and objects.
12. Transition between both dungeon themes and Misty Meadow, then wake into a
    different outside weather/time. Verify the arena atmosphere remains intact
    and no dream darkness, fog, sky backdrop or sun-ray suppression leaks outside.
