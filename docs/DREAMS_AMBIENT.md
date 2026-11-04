# Dreams ambient SFX

## Installed-game audit

Audited Valheim 1.0.21 `assembly_valheim.dll` with Mono.Cecil and the installed
SoftRef assets: `Assets/Systems/_AudioManager.prefab` and `Assets/Scenes/main.unity`.
No online API signatures or replacement game stubs were used.

AudioMan has independent ambient-loop, wind and ocean AudioSources, all routed
through its native ambient mixer. EnvMan.SetEnv calls QueueAmbientLoop with
EnvSetup.m_ambientLoop / m_ambientVol, or StopAmbientLoop. UpdateAmbientLoop
fades the old source to zero, replaces its clip, then fades up the new one.
QueueAmbientLoop checks both queued and current clip/volume, so repeated requests
do not restart the same loop. The installed prefab's default fade parameter is
10 seconds; Dreams temporarily uses 2 seconds inside UpdateAmbientLoop, restoring
the field in a Harmony finalizer. Native fades move volume at 1 / fadeTime per
second; actual transition length therefore depends on the profiles' gains.

Birds are a separate mechanism: UpdateRandomAmbient owns the interval/chance,
calls SelectRandomAmbientClip and instantiates m_randomAmbientPrefab under
AudioMan. It assigns the chosen clip to ZSFX, plays it, and schedules timed
destruction. The selector uses the current EnvSetup.m_ambientList when present;
otherwise it falls back to the coordinate biome. It combines the general list
with day OR night clips. The native Forest pool has 12 general, 7 day and 1 night
entries. This fallback explains outdoor birds in isolated procedural dungeons.

There are further independent sources: UpdateWindAmbience, UpdateOceanAmbiance,
lava loops/events, and AudioSources on EnvMan's environment/particle objects.
Changing only the ambient loop cannot isolate these systems. Thunder.Update also
calls DoThunder to spawn an independent EffectList; Dreams guards DoThunder only
when that component belongs to EnvMan's environment/particle hierarchy. Thunder
components outside weather ownership (for example combat effects) pass through.

## Selected profiles

| Floor | Native environment / loop gain | Random event list |
| --- | --- | --- |
| Forest Crypt | Crypt / 0.5 | Crypt: 13 general, no day/night entries |
| Sunken Crypt | SunkenCrypt / 1.0 | SunkenCrypt: 11 general, no day/night entries |
| misty-meadow preset | Misty / 0.3 | none (quiet initial arena profile) |
| Unknown arena preset | silent | none |

Misty uses the native quiet fair-weather loop. Arena selection comes from the
saved preset ID through a runtime mapping; it does not follow the outside biome.
There is deliberately no arena random-event list in this first version. No new
audio file or saved-layout field was added. Native data remains authoritative;
missing environments/lists log a warning once at profile selection and fall back
to silence for the missing part, never to an exterior biome.

## Implementation and lifecycle

DreamAmbientController is created in the existing graphics/client initialization
branch. DreamRunManager exposes the existing accepted local-run layout through
AmbientLayout using its current lifecycle gate. There is no second run detector.
Ownership spans floor preparation/teleport; profile identity comes from saved
room themes or the arena preset. Sync detects replacement/rollback of layouts.

QueueAmbientLoop requests are redirected to the selected native environment.
StopAmbientLoop requests cannot interrupt a valid dream loop. The native source,
mixer, scheduling interval/chance, event placement, timed destruction and SFX
gain are retained. Only SelectRandomAmbientClip is replaced while dreaming;
it selects from the chosen native general list, with its force-fadeout value.
No outside day/night pools or GetBiomeAmbients fallback are allowed.

Existing random/lava ambient events are recorded solely from ZSFX.Play calls
inside AudioMan's two native ambient-event methods, with an exception-safe call
scope and an AudioMan-parent check. Entry, profile change and exit stop these
recorded tails. No scene-wide search or clip-name heuristic touches unrelated
ZSFX. Destroyed event references are pruned during native ambient updates.

Wind and ocean updates fade only their exact AudioMan sources to zero while
dreaming. Native lava spawning is skipped and existing AudioMan lava loops are
stopped on profile acquisition. EnvMan-owned weather/environment source mute
states are saved and restored; scans use the existing bounded weather stamp and
refresh after native environment updates. Only those explicit hierarchies are
affected. Shield hum, creatures, weapons, footsteps, interactions, torches,
UtilitySorcery abilities and UI sources are not selected by these mechanisms.

Profile changes queue native replacement without stopping the shared loop.
The same clip/gain remains continuous. On exit, death, failure, world loss,
component disable or destruction, Release removes dream event tails, restores
weather mute states, stops/detaches the dream loop, and queues the current live
ordinary EnvSetup. Native wind/ocean/lava updates immediately regain control.
Release is idempotent; reenable reacquires the active profile. Exit/abort stops
the dream loop immediately to prevent residual crypt audio; the ordinary loop
then fades in normally. All logs occur on profile acquisition/change only.

No MusicMan, DreamMusicController, DreamMusicPlayback, music asset, lighting,
generation, character-context or persistence implementation was changed.
No global SfxVol or saved settings are written. TranceAudioController continues
to attenuate the native world mixer normally, without competing gain ownership.

## Verification

21 focused checks cover historic layout profile selection, unchanged layout
encoding, preset and unknown-profile mapping, native source reuse, missing-list
fallback isolation, native event capture scope, release paths, world-source
guards, settings/music isolation and delegation of loop transitions to AudioMan.
Checks use pure profile logic and compiled-IL invariants, not Unity audio execution.
The 112 existing music/lighting/render-lifecycle/layout checks are run separately.
Release uses the actual installed game/Jötunn dependencies. The two existing
MSB3277 reference warnings remain; no new C# warning is expected.

The Test-profile DLL and packaged ZIP are verified after the build. No game has
been launched and no listening or two-client integration test has been performed.

## Manual checks and compatibility limits

1. Enter Forest Crypt during day and night: verify Crypt events/loop and no birds.
2. Repeat in Sunken Crypt; verify its distinct sounds and stable day/night profile.
3. Test Forest → Forest, Forest → Sunken, Dungeon → Arena, Arena → Dungeon and
   Arena → Arena. Same-theme loops must continue; other loops must fade without
   outdoor events. Verify the music playback position continues unchanged.
4. Test outside rain, storms, coast and Ashlands before entry; verify no outside
   weather/wind/ocean/lava ambience leaks into Dreams.
5. Verify footsteps, weapons, torches, creatures, interactions, spells and UI SFX.
6. Change SFX volume including zero; open/close trance and check native attenuation.
7. Wake, die, reconnect, switch world, restart server, fail floor preparation and
   roll back a transition. Verify normal ambience returns with no crypt tails.
8. Disable/reenable the controller, including mid-transition; verify safe reacquisition.
9. Dedicated server: one player dreams, another remains outside with normal sounds.
10. With a diagnostic build/profile override, remove the selected environment/list:
    expect one warning on selection and silence for the missing portion.

Audio mods replacing AudioMan methods/sources, altering the same queues, or
injecting environmental audio outside the audited AudioMan/EnvMan ownership
hierarchies may conflict. Such third-party sources are intentionally not stopped.
Mods changing mute states on weather sources during ownership can conflict with
restoration. Runtime Harmony ordering, actual mixing and perceived loudness need
the manual listening checks above.
