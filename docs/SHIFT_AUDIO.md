# Shift audio

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

Для Сдвига игрока по умолчанию используется новый шелест. `[Vfx] UseLegacyShiftEffects = true` возвращает звук и частицы, описанные ниже. Громкость, высота, дистанция и отключение звука общие для обоих стилей. При вертикальном подъёме дополнительный звук в точке появления также следует локальному выбору.

Оба звука самого переноса игрока усилены в 1,5 раза при загрузке; значения настроек не меняются. Усиление не применяется к лупу зарядки и Сдвигу рунного оленя.

## Зарядка атакующего Сдвига

Локальный стереолуп звучит с начала сессии прицеливания удержанием, даже без цели. При отпускании или прерывании сессии он останавливается. Обычный тап, сетевые эффекты переноса и переключатель стиля не затрагиваются. Луп учитывает `ShiftSoundEnabled`, `ShiftSoundVolume` (половина текущего значения) и `ShiftSoundPitch`; настройки дальности действуют только на пространственные звуки переноса.

Звук: [Dark Magic Loop](https://freesound.org/people/qubodup/sounds/442825/) — qubodup, CC0. Исходная запись встроена в DLL без обработки как `offensive_shift_aim.wav`: PCM16, стерео, 44 100 Гц, 58 640 кадров. На стыке шаг составляет 24 и 4 единицы PCM, ниже 99-го процентиля обычных шагов в обоих каналах (170 и 126 соответственно). Это проверка файла, не прослушивание в Valheim.

## Original sound implementation

The supplied `assets/audio/shift.wav` is embedded as
`ReddeqsUtilitySorcery.Assets.shift.wav`. The existing lowercase asset directory
is retained instead of introducing a second `Assets` directory.

`WavPcm16` reads RIFF chunks (including unknown chunks and odd-byte padding),
validates uncompressed PCM16 layout, and converts little-endian signed samples
to normalized floats. The original file is mono, 44100 Hz, 40512 frames
(approximately 0.919 seconds). `ShiftAudioSystem` creates and fills a single
shared AudioClip during plugin initialization. Load failures are logged and
leave Shift usable. Headless/dedicated processes do not create audio resources.

The existing prepared Shift execution retains its pre-teleport position.
Only a successful `ShiftTeleport.Execute` publishes the sound event. This is
a deliberate ordering difference from the requested sound-before-teleport
sequence: execution can still reject or roll back after target validation.
Publishing immediately after success in the same frame avoids sounds for
failed casts without altering teleport, resource, cooldown or modifier logic.

Each received event creates one temporary world AudioSource under a stationary
container, never under the player. It uses spatialBlend=1, no loop,
playOnAwake=false, linear attenuation and dopplerLevel=0. Cleanup is scheduled
for clip.length / pitch plus 0.1 seconds. No Update polling is added.
Plugin shutdown unregisters receivers, destroys the container and releases
the shared clip. Player destruction unregisters its receiver.

## Networking

Audio now shares the successful Shift event with departure/arrival VFX.
One RUS_ShiftEffects_v1 RPC carries origin and destination through the player's
ZNetView; ShiftEffectsSystem coordinates independent playback. The original
RUS_ShiftSound ID/signature is retained as a receive-only legacy audio path.
Current casts send only the combined event.

Only the local owner sends the event. Native Everybody dispatch includes the
sender locally, avoiding a second direct local playback. Receivers validate
the sender against the character ZDO owner and check finite, plausible positions
and pair range. No audio or particle resources are sent. Dedicated servers
only relay the native RPC and never play audio.
Install the same current DLL on all participants; older builds do not receive
the new combined event. See [Shift VFX](SHIFT_VFX.md) for protocol and lifecycle
details. Audio failures and local mute do not suppress VFX or gameplay.

## Configuration

All settings are in `[Audio]` in the existing plugin configuration:

| Setting | Default | Allowed range |
| --- | --- | --- |
| ShiftSoundEnabled | true | true/false |
| ShiftSoundVolume | 0.7 | 0–1 |
| ShiftSoundPitch | 1 | 0.25–3 |
| ShiftSoundMinDistance | 2 m | 0.1–100 m |
| ShiftSoundMaxDistance | 25 m | 0.1–100 m |

Effective max distance is at least min distance. Enabled is a local listening
preference: muting on one client does not mute the caster for other clients.

## Files

Created: `src/Audio/WavPcm16.cs`, `src/Audio/ShiftAudioSystem.cs`,
`src/Audio/ShiftSoundEmitter.cs`, `tests/AudioChecks.cs`, this report.
The supplied `assets/audio/shift.wav` is reused unchanged.

Changed: `src/Abilities/Shift/ShiftAbility.cs`, `src/Core/ModConfig.cs`,
`src/Core/ModConstants.cs`, `src/Plugin.cs`,
`ReddeqsUtilitySorcery.csproj`, `tests/Program.cs`, `README.md`.

## Validation

Release build succeeded against the actual game/BepInEx/Jotunn assemblies.
355 checks passed (including the later combined-effects checks). Audio checks read the actual embedded WAV, check its original
frame count and sample bounds, exercise signed PCM extremes, RIFF padding,
invalid/truncated formats, and sender/coordinate plausibility checks.
The two existing MSB3277 dependency conflicts (System.Net.Http and
System.IO.Compression) remain; no new compiler warnings or errors were introduced.

AudioClip creation/playback and actual RPC delivery require Valheim and have
not been claimed as live-tested.

## Required manual acceptance

1. Install the built DLL on participating clients and the modded server.
   No separate WAV installation is needed. Start Valheim and confirm the log
   reports the Shift clip loaded.
2. Single-player: cast a valid ground Shift and Air Shift. Listen for one sound
   from the starting point, not the destination. Repeat quickly and confirm
   old sounds finish and temporary objects disappear.
3. Fail with low Eitr, missing Focus, cooldown and invalid target: no sound.
   Confirm teleport, Eitr, XP, cooldown and Air Shift behavior remain unchanged.
4. Check volume, pitch, local mute and distance settings. Listen near 2 m,
   midway through attenuation and beyond 25 m from the starting point.
   Check that low pitch does not cut off the clip early.
5. Listen-server host plus remote client: both directions of casting,
   exactly one sound per successful cast, correct origin and attenuation.
   Muting one client must not mute other clients.
6. Repeat with two clients on a dedicated server; confirm no server AudioSource
   or audio resource loading. Reconnect, respawn and re-enter visibility range;
   the receiver should restore without duplicates.
7. Leave/reload the world and unload the plugin: no lingering sound objects,
   callbacks or shared clips. In a development build with a missing/invalid WAV,
   confirm a useful warning and fully working silent Shift.

Next step: live sound and multiplayer acceptance; no additional mechanics
are part of this change.
