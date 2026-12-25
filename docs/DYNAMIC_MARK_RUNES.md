# Dynamic Mark runes and shoulder attachment

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

The Mark now attaches to the player's actual body `Spine2`, outside/above the left shoulder.
Local selection of stable ID `shift` displays Raidho (`shift.png`); no/unknown selection or an
unavailable ability texture displays Berkana (`sorcerersmark_T1.png`). Selection changes immediately
through an event emitted only after a committed progression update changes the selected ability ID.
Modifier updates alone do not emit the event. There is no independent selection store or frame polling.
Creation/re-equipping resolves the current persisted selection. Character preview and remote players
use the base rune because they have no authoritative local selection available.

`MarkRuneManager.Register(abilityId, embeddedResource)` adds an ability mapping. Add its PNG as an
EmbeddedResource in the project with a matching logical name; no renderer or selection changes are
needed. Resource names remain in ModConstants. Textures (including failures) are cached by resource
name, loaded once with the existing RGBA32/ImageConversion mechanism and released on shutdown.
Both supplied PNGs are 256x256 eight-bit RGBA, with alpha spanning 0..255; their bytes were not changed.
The already supplied `assets/textures/shift.png` is now embedded in the DLL.
Missing shift falls back to Berkana. If Berkana itself is absent, unavailable base states hide both
planes; an available Shift rune still works. This cannot reproduce a missing base image, but leaves
Focus equipment, casting and persistence functional. No uncaught asset failure or repeated load/log loop.

Rune changes only replace `_MainTex` in the reusable MaterialPropertyBlock of the existing RuneQuad
and Glow renderers. The shared material, alpha shader, camera-facing orientation, idle glow/bob and
successful-cast colour/pulse timeline remain intact. Objects are not recreated on selection changes.
Existing equipment removal and player teardown still hide/detach before deferred destruction.
Callbacks detach on disable/destruction and reconnect when enabled.

## Verified game data

Inspected the installed SoftRef bundle containing `Assets/Characters/Player/Player.prefab`, and its
`Visual/body` SkinnedMeshRenderer bones. Actual hierarchy:
`Player/Visual/Armature/Hips/Spine/Spine1/Spine2`, with LeftShoulder branching from Spine2.
Attachment searches the actual VisEquipment.m_bodyModel.bones once and caches Spine2, rather than
using Humanoid assumptions, scene-wide searches, or hand/forearm transforms. Re-resolves if the
renderer/bone disappears. If no suitable torso exists, cosmetic rendering waits with a deduplicated warning.

The native Armature has scale 100 and Visual has scale 0.95. Spine2's axes are close to the player's
left/right, up/down and forward/back directions (slightly tilted by the spine's bind rotation).
Inherited bone scale is compensated for offsets, floating amplitude and rune dimensions. This avoids
turning a 0.15 m rune into a 14.25 m plane. Default position comes from these verified axes and geometry;
actual camera visibility/armor clearance still requires Valheim acceptance.

## Configuration

New client-local section `[Sorcerers Mark Visual]`:

| Parameter | Default | Meaning |
| --- | --- | --- |
| MarkOffsetX | -0.38 | Metres along torso local X; negative moves left |
| MarkOffsetY | 0.19 | Metres along torso local Y; positive moves up |
| MarkOffsetZ | -0.12 | Metres along torso local Z; negative moves behind the character |
| MarkScale | 1.0 | 0.1–5 size multiplier, including glow and reaction pulse |

Existing `[SorcerersMarkVisual]` Rotation, Size, Color, GlowOpacity, GlowScale, BobAmplitude,
BobPeriod and PulseStrength remain in use, retaining saved values. The old hand-relative Offset is
retired and ignored: retaining it would incorrectly place the moved rune in the chest. No save data
migration or gameplay identifiers changed. Descriptions explain the coordinate directions.
Settings apply to the next visual frame after a config editor changes entries or ConfigFile is reloaded;
manual file editing alone does not add an automatic file watcher. No re-equipping is required after reload.

## Multiplayer and scope

Existing Focus-ID ZDO publication/consumption and Shift-effects RPC remain unchanged.
Local owners display their own selected rune; observers display Berkana on remote Marks even when
those players have Shift selected. Existing successful remote Shift colour/pulse events still work.
No new network field/protocol was added, as requested. Dedicated/headless servers create no graphics.
Equipment, recipes, progression format/rules, Shift gameplay, modifiers and HUD remain unchanged.
The only progression-system addition is a non-persistent cosmetic selection notification.

## Changed files

Created: `src/Equipment/MarkRuneManager.cs`, `docs/DYNAMIC_MARK_RUNES.md`.
Existing supplied asset included: `assets/textures/shift.png` (not generated or modified).
Changed: `ReddeqsUtilitySorcery.csproj`, `src/Core/ModConstants.cs`, `src/Plugin.cs`,
`src/Progression/SorceryPersistence.cs`, `src/Equipment/SorcerersMarkVisualAssets.cs`,
`src/Equipment/SorcerersMarkVisualController.cs`, `src/Equipment/SorcerersMarkVisual.cs`,
`src/Equipment/SorcerersMarkVisualConfig.cs`, `tests/Program.cs`, `README.md`,
`docs/PERMANENT_MARK.md`, `docs/MARK_ABILITY_REACTION.md`, `docs/VALIDATION.md`.

## Validation and next milestone

Release build against the installed Valheim, Unity, BepInEx and Jotunn assemblies succeeded.
379 checks passed, including both embedded PNGs and the existing ability/reaction/progression tests.
0 compilation errors; the two existing MSB3277 conflicts (System.Net.Http and System.IO.Compression)
remain, with no new warnings. Real Player.prefab skeleton/scale and PNG alpha were inspected offline.
No live Valheim rendering, asset-failure injection or multiplayer session was performed.

Complete the ten dynamic-rune checks in [VALIDATION.md](VALIDATION.md#dynamic-mark-runes): equip,
empty/Shift/unknown selection, cast reaction, switching/modifiers, re-equipping, live config updates,
movement/weapons/shield, death/reconnect and dedicated-server observation. Include male/female
models, camera transitions and absence of duplicate objects. Next milestone: in-game acceptance and
default shoulder-position tuning, before any new gameplay feature.
