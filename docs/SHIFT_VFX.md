# Shift VFX

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

## Текущий стиль Сдвига игрока

По умолчанию на месте ухода остаётся краткий призрачный силуэт, в месте появления видна сиреневая оболочка, а вместо старого звука слышен шелест. Локальный переключатель `[Vfx] UseLegacyShiftEffects = true` возвращает одновременно исходные частицы и исходный звук. Обычный, воздушный, атакующий и оба защитных Сдвига игрока используют один выбранный стиль. Перенос рунного оленя не меняется. `ShiftVfxEnabled` и `ShiftSoundEnabled` по-прежнему выключаются независимо. Сетевые события и механика Сдвига не меняются.

## Behavior of the original particle effect

A successful Shift produces two short purple particle bursts: departure at the
saved origin and arrival at the actual post-teleport player position.
The small spherical burst is centred 0.9 m above the feet so it surrounds the
body instead of disappearing inside the floor. It stays fixed in world space.

Default settings per burst:
- 24 particles, one emission burst at time zero; no continuous emission.
- Lifetime 1.35–1.6 seconds, start speed 0.6–1.4 m/s.
- Arrival speed is multiplied by 0.85 for a slightly softer effect.
- Particle size 0.04–0.09 m; sphere radius 0.35 m, vertical shape scale 1.5.
- Random bright violet, lilac, dark violet and a small near-black tail.
- Alpha fades smoothly to zero; size shrinks to 35%; random initial rotation.
- No gravity, lights, collision components, trails or screen effects.

Objects are configured while inactive before playback can begin. Simulation
space is World, looping and playOnAwake are disabled. Each instance is destroyed
after duration + maximum particle lifetime + 0.15 s. The shared material and
texture are created once at the existing Jotunn vanilla-prefabs-ready event.
Plugin disposal disables/destroys the temporary container, releases shared
resources and removes the resource-ready subscription. There is no Update
polling, particle networking, object pool, Unity Editor or AssetBundle.

## Material

The effect copies the actual native transparent unlit material returned by
Canvas.GetDefaultCanvasMaterial(), as the existing rune visual does.
Its shader is validated at runtime (and its name is written at Debug level);
there is no Shader.Find lookup for an assumed particle shader.
The material uses particle vertex colour, normal alpha blending and world depth
testing (unity_GUIZTestMode = LessEqual); overlay clipping keywords are disabled.
A shared 32x32 feathered diamond alpha texture is generated in code once.
Particles use camera-facing billboards, no shadows and no lighting probes.
Near-black particles remain visible because the shader is alpha-blended rather
than additive. Actual appearance/occlusion requires in-game acceptance.

## Successful-cast timing

The existing target resolver, teleport, resource pipeline, cooldowns and Air
Shift modifier are unchanged. The saved origin is captured before teleport.
Both VFX and departure audio are published immediately after successful
ShiftTeleport.Execute in the same frame. This deliberately differs from
creating departure particles before teleport: execution can still reject or
roll back after target validation. Failed casts therefore never emit cosmetics.

## Network and audio integration

The previous audio receiver is locally refactored into ShiftEffectsEmitter,
with ShiftEffectsSystem coordinating independent audio and particle playback.
One RUS_ShiftEffects_v1 player ZNetView RPC now carries origin and destination
for both audio and VFX. Only the local owner sends it. Native Everybody delivers
locally too, so no second local playback is performed. Particle state, textures
and audio samples are never transmitted.

The sender must match the character ZDO owner. Both positions must be finite
and reasonably close to the replicated character; the pair must fit within
the configured maximum Shift range plus 0.1 m of cosmetic floating-point
tolerance. These checks only reject cosmetic packets, never gameplay.
As before, stale representations or different client range configurations
can suppress effects. The dedicated server relays native RPCs without
creating materials, particles or audio resources.

The existing Player.Start hook is reused, without additional Harmony patches.
Attachment is idempotent, partial registration is rolled back, destruction
unregisters callbacks, and recreated players attach again. Menu previews are
excluded because they have no valid network view.

The original RUS_ShiftSound ID and one-position signature remain available
as a receive-only legacy audio path. Current casts send only the combined
event. Upgrade all participants to this DLL: the old build does not understand
the new combined event. There is no claim of full mixed-build compatibility.

Audio and VFX have independent local toggles and error handling. Muted/missing
audio does not disable VFX; VFX creation errors do not prevent sound or Shift.
No sound is added at arrival.

## Configuration

All values are in [VFX]:

| Setting | Default | Allowed range |
| --- | --- | --- |
| ShiftVfxEnabled | true | true/false |
| ShiftVfxParticleCount | 24 | 4–80 per burst |
| ShiftVfxScale | 1 | 0.25–3 |
| ShiftVfxLifetimeMultiplier | 1 | 0.25–3 |
| ShiftVfxStartSpeedMultiplier | 1 | 0.25–3 |

Scale affects particle size and burst radius, not the height of its centre.
Enabled is a local display preference, independent from other clients.

## Files

Created:
- src/Effects/ShiftEffectsSystem.cs
- src/Effects/ShiftEffectsEmitter.cs
- src/Effects/ShiftVfxSystem.cs
- tests/EffectsChecks.cs
- docs/SHIFT_VFX.md

Moved/changed:
- src/Audio/ShiftSoundEmitter.cs -> src/Audio/ShiftSoundValidation.cs:
  retain the public pure validation API; transport moves to Effects.
- src/Audio/ShiftAudioSystem.cs: retains cached clip and playback/cleanup,
  delegates network lifecycle to the effects coordinator.
- src/Abilities/Shift/ShiftAbility.cs: emits the successful two-position event.
- src/Core/ModConfig.cs and src/Core/ModConstants.cs: VFX config and stable RPC ID.
- src/Plugin.cs: initializes/disposes the combined effects coordinator.
- ReddeqsUtilitySorcery.csproj: references the installed Unity ParticleSystemModule.
- tests/Program.cs: runs new effects checks.
- README.md and docs/SHIFT_AUDIO.md: document the current combined event.

## Validation

Release build succeeded against actual Valheim/BepInEx/Jotunn/Unity assemblies.
355 checks passed, including existing WAV checks and new two-position tests:
valid ground/air coordinates, stale pre-teleport character position, foreign
sender, non-finite arrival, excessive pair range and implausible ZDO distance.
No game stubs or third-party dependencies were introduced.

Two existing MSB3277 conflicts remain (System.Net.Http and System.IO.Compression).
No new compiler warnings or errors. Static review confirms one success-only
emission site, one locally delivered RPC, separate failure containment,
bounded particle count/lifetime, and cleanup of temporary and shared resources.
Actual rendering and multiplayer delivery have not been live-tested.

## Required Valheim tests

1. Install the same DLL on clients and the modded server; restart Valheim.
   Perform a ground Shift: two purple bursts, one sound at departure, no trail.
2. Check Air Shift, roofs, uneven terrain and interiors. Verify the burst is
   near the body, billboards are readable, walls occlude particles and there
   are no pink/missing-shader rectangles. Check day/night and Bloom off.
3. Try low Eitr, missing Focus, blocked target and cooldown: no VFX or sound.
   Confirm gameplay, XP and resources behave exactly as before.
4. Repeat rapidly: each cast creates exactly two bursts, old objects disappear,
   there are no persistent particles and no warning spam.
5. Toggle VFX and audio independently. Check count/scale/lifetime/speed,
   including maximum lifetime: particles must finish before object cleanup.
6. Host + remote client: cast in both directions; both observers see two
   bursts at correct positions without duplicates. Repeat on a dedicated
   server and confirm the server creates no rendering/audio resources.
7. Respawn, reconnect, leave/reload the world and re-enter visibility range:
   callbacks restore, effects do not duplicate. Unload the plugin: no lingering
   objects, native resources or RPC callbacks.

Next step: live visual tuning and multiplayer acceptance. No additional Shift
mechanics or effects are included.
