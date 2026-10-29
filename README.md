> Current skill model: every independent ability has its own native Valheim skill unless explicitly specified otherwise. Shift and Telekinesis levels and XP are independent; the previous common skill is no longer registered. No test-save XP migration is performed. Permanent Mark and trance mechanics are unchanged. See [implementation and acceptance checklist](docs/ABILITY_SKILLS.md).

# Reddeq's Utility Sorcery

**0.6.2** improves [Quick Throw combat](docs/TELEKINESIS_QUICK_THROW.md): collider-point target visibility, a 0.12 s visibility grace without turning through obstacles, filtered target motion and shorter prediction fallbacks. Default steering is 50 degrees/s over 0.7 s, with a 35-degree applied-turn budget, weaker mass penalty and a bounded close-range boost. Optional Near-Miss Assist can confirm a gap of up to 0.30 m against the original small target through the existing server damage/receipt path; insufficient server geometry is rejected. Local combat diagnostics and brief debug markers support manual acceptance. Hold time, 10 m item search, 20 Eitr, 50 reference launch power/speed and five-portion learning cost are unchanged. All peers must update. Existing cfg values are preserved; explicitly set 50/0.7 for the new steering defaults. Live combat/physics/multiplayer acceptance remains required.

**0.6.0** adds [Telekinesis Quick Throw](docs/TELEKINESIS_QUICK_THROW.md). Learn for five Weightless Dust and enable in trance. With Telekinesis selected, tap to capture/release or hold for 0.7 seconds to launch the nearest suitable visible object within 10 m toward the crosshair. A successful launch costs 20 Eitr and grants the usual throw XP; no holding cost or XP. Light objects approach 50 m/s, with existing mass response and damage caps. Ships/carts are excluded from Quick Throw. All peers must update; live game acceptance remains required.

**0.5.10** completes the next [Recall stabilization pass](docs/RECALL_STABILIZATION.md): native drop attempts always release tracking; uncertain inventory outcomes never recreate a world item; late ZDO reception can register returning-weapon VFX without the original RPC. Missing character ZDOs can use authenticated native peer identity or an earlier, expiring verification. Balance remains unchanged, including **50 m/s** return speed. Live game acceptance is still required.

**0.5.9** [stabilizes Recall](docs/RECALL_STABILIZATION.md): one shared ownership guard validates a short-lived marker bound to the exact weapon and player; VFX observers are created only for returning items; Recall no longer depends on Impulse initialization. Inventory recovery uses native AddItem with a commit receipt protecting against callback failures. Speed remains **50 m/s**. All peers should update; live dedicated-server acceptance is still required.

**0.5.8** adds approved [Recall world retention](docs/TELEKINESIS_RECALL.md): only confirmed weapon projectiles and their native ItemDrops are kept instantiated. A distant/stalled projectile completes through native item respawn; a one-shot receipt prevents duplicate respawn callbacks. Ownership protection expires after disconnect. Return speed remains 50 m/s. Live multiplayer/item-count acceptance is still required; all peers need 0.5.8.

**0.5.5** adds [Telekinesis Recall](docs/TELEKINESIS_RECALL.md): learn for five Weightless Dust and enable independently of Impulse. Reserves 10 maximum Eitr after Passive Defensive Shift; confirmed reusable thrown weapons return as real world items after 0.5 seconds at 25 m/s, with no per-throw cost or return damage. Exact ItemData is transferred without stack merging. All peers need 0.5.5; live game/mod/multiplayer acceptance is still required.

**0.5.4** adds [Telekinesis Impulse](docs/TELEKINESIS_IMPULSE.md): learn for five Weightless Dust, enable in trance, and assign Telekinesis to any slot. Physical weapon projectiles cost 10 Eitr each for 1.75x launch velocity and 1.5x direct damage; no extra Telekinesis XP. Selected Shift and a hidden Mark do not disable it. All peers need 0.5.4. Live weapon/mod/multiplayer acceptance remains required.

![Sorcerer's Mark — mod icon](icon.png)

The mod's `icon.png` remains the distribution icon. The character's permanent Mark uses the existing rune textures; no inventory Mark or inventory icon is registered.

**0.5.2** adds Telekinetic Bindings to the selected Stone Ring target: ordinary walking/running slows by 90%, with cyan foot particles/glow. Shift and native dodge keep their existing behavior. See [implementation, networking and required live checks](docs/TELEKINETIC_BINDINGS.md). All participants need 0.5.2.

**0.5.1** replaces the bear's floating rune with continuous cyan paw particles, brightens the stones, uses player Telekinesis audio and combines the ring with the native Bjorn ground slam. See [changes and live checks](docs/RUNIC_BEAR_PRESENTATION.md).

**0.5.0** adds Runic Bear cave replacements, the telekinetic Stone Ring attack, Runic Claw and resource-based Telekinesis learning. See [implementation and required live checks](docs/RUNIC_BEAR_TELEKINESIS.md). Server and all clients must install the same version.

Valheim mod. **0.4.0** adds Runic Deer and the first resource progression chain. See [implementation, recipes, commands and required in-game checks](docs/RUNIC_DEER_EARLY_PROGRESSION.md). Earlier architecture remains in [Progression Foundation](docs/PROGRESSION_FOUNDATION.md).

**0.4.1** fixes `sorcery deer spawn/remove` failing with EndOfStreamException in single-player and on the listen host. See [fix and validation](docs/RUNIC_DEER_SPAWN_FIX.md).

Telekinesis stages A–E are implemented in test build **0.3.1**, including server reservations, ownership transfer, PvP/ward checks and coordinated item consumption. See [Telekinesis D/E report and in-game test checklist](docs/TELEKINESIS_DE.md). Physics and multiplayer scenarios still require live Valheim validation; all clients and the server need the same plugin version.

Test build **0.3.2** fixes water surfaces blocking Telekinesis capture rays. See [water targeting fix and checks](docs/TELEKINESIS_WATER_FIX.md).

- Independent native skills: Shift and Telekinesis; see [registration, XP routes and validation](docs/ABILITY_SKILLS.md). Shift ID `reddeq.utilitysorcery.skill.shift`; Telekinesis ID `reddeq.utilitysorcery.skill.telekinesis`.
- Shared registry/controller and two configurable actions: G uses, H switches.
- First production ability `shift`: assign an already learned ability to an available slot before casting.
- Crosshair targeting, thin visibility rays, surface search, capsule clearance and Air Shift.
- English/Russian localization; debug tools disabled by default.

After the first successful use of Sorcery Dust, the character permanently owns the Mark and receives its configured maximum-Eitr bonus. It is not an inventory/equipment item.
Sit on the ground or furniture and press your configured UseAbility key to open an unlocked Sorcery Trance.
Use Sorcery Dust once to permanently unlock trance and receive the first slot if you have none.
Craft one portion at a level-1 workbench from one Greydwarf Shaman trophy. Its world model is a cloth flour sack; the icon shows white powder on parchment.
Old/debug slots and learned abilities are preserved; repeated consumption is blocked without spending dust.
Server-synchronized `[Progression] DebugMode=true` bypasses the trance unlock while still requiring sitting.
Only administrators and the local host can grant/revoke abilities, modifiers and slots in Debug Mode.
No item, learned ability or current Eitr is required for debug trance access. Standing uses the selected ability as before.
The menu closes on Esc, its close button, standing up, death or teleportation.
Runic Deer naturally spawn rarely in Black Forest. Only a genuine hidden player melee hit can harm them;
other damage is blocked independently from their defensive Shift. They retain normal Deer stats and drops,
plus exactly one transferable Enchanted Antler. Live AI/ownership/physics validation remains required.
Craft one portion of Trembling Dust from one Runic Antler and one Sorcery Dust at a level-1 workbench. Study Shift in trance for one portion,
then study Air Shift for three portions. Switching a learned modifier on/off costs nothing.
Trembling Neck Tail is crafted at a level-1 cauldron: 4 Grilled Neck Tails + 1 Trembling Dust produce 4 items. Food stats remain 35 health, 12 stamina, 15 Eitr and 1200 seconds by default.
Dream Potion keeps its old ID and saved items; its recipe is disabled by default and ordinary dream entry is blocked.
Main builds also disable new Dream rooms and development entry, including administrator commands and old enabled configs.
Existing room prefabs and character recovery remain supported. Dream development is preserved on `codex/dreams`.
Opening the menu grants no progression. Debug Mode retains explicit administrator grant/revoke and slot tools.
Turning Debug Mode off preserves saved progress. `sorcery deer spawn [1-10]` and `sorcery deer remove` require
Debug Mode plus administrator/host rights; removal affects only nearby debug-spawned deer and creates no drops.
The central trance section shows awakening, Mark level and maximum-Eitr bonus. Its per-character
**Show Sorcerer's Mark** checkbox hides the rune and passive orbs immediately. It never disables
casting, Eitr bonuses, passive protection or ability VFX/SFX. Debug Mode opens the trance under
existing rules but does not awaken a character automatically.
See [permanent Mark architecture and required live checks](docs/PERMANENT_MARK.md).

## Build

Requires .NET SDK 8+, installed Valheim, BepInEx 5 and Jötunn 2.30.2+.
Validated against the actual local Valheim assemblies, BepInEx 5.4.23.5, Jötunn 2.30.2,
Unity physics/JSON modules and Harmony already bundled with BepInEx. No downloaded dependencies.

1. Set `VALHEIM_INSTALL` to the Valheim root and `BEPINEX_PATH` to the installed BepInEx directory; restart your terminal/IDE. Optionally copy `Build.local.props.example` to ignored `Build.local.props` to adjust `JotunnRelativePath`.
2. Run `./build.ps1 -RunChecks`.
3. Output: `bin/Release/netstandard2.1/ReddeqsUtilitySorcery.dll`.
4. For automatic installation, set `TestProfilePluginPath` in ignored `Build.local.props` to the mod folder under the test profile's `BepInEx/plugins`. Each successful mod build copies its DLL and `Translations` there. Otherwise install the DLL and `Translations` manually.

`DeployToTestProfile` runs after compilation and Unity synchronization succeed, including builds started outside `build.ps1`. Its destination must belong to an installed BepInEx profile. Only the mod DLL and translation JSON files are copied; dependencies, configuration and saves are preserved. File-copy failures fail the build. The build does not launch Valheim; restart a running game to load a new DLL.
After successful compilation, `CopyToUnity` creates and synchronizes
`unity/Reddeq-UtilitySorceryAssets/Assets/Assemblies` using `SkipUnchangedFiles=true`.
The Unity project path is relative to the `.csproj`, independent of a solution or working directory;
override it with `-p:UnityAssetProjectPath=...` if needed. An absent Unity project skips copying with
an explicit message. A present project requires both environment variables and the required DLLs.

The list follows the official
[JotunnModStub CopyToUnity](https://github.com/Valheim-Modding/JotunnModStub/blob/master/JotunnModStub/JotunnModStub.csproj).
Required DLLs: `Assembly-CSharp`, `assembly_valheim`, `assembly_utils`, `assembly_guiutils`,
`BepInEx`, `0Harmony`, the resolved `Jotunn` reference and the mod from `$(TargetPath)`.
Jotunn retains `Private=false`; the installed path uses `BEPINEX_PATH` and `JotunnRelativePath`
(default `plugins/ValheimModding-Jotunn/Jotunn.dll`). No duplicate reference or stale output DLL is used.
Optional files are copied only when present: `assembly_postprocessing`, `assembly_sunshafts`,
`assembly_lux`, `assembly_simplemeshcombine`, `assembly_googleanalytics`, `PlayFab`, `PlayFabParty`,
`Splatform`, `Splatform.Steam`, `gui_framework`, `com.rlabrecque.steamworks.net`,
`SoftReferenceableAssets`, `Mono.Cecil`, `MonoMod.Utils`, `MonoMod.RuntimeDetour`, and mod PDB/MDB symbols.
Unity supplies its own UnityEngine/System DLLs. No manual DLL copying into Unity is needed.
DLLs/symbols and Unity generated directories are ignored; `.meta` files remain versioned.
Legacy ignored local library paths remain supported for C# builds without the Unity project;
environment variables take precedence when supplied.
SDK in ignored `.tools/dotnet` is used when present.
Do not commit game DLLs, machine paths, SDK or build output.

Release build: 0 errors; the same two existing MSB3277 reference conflicts for
`System.Net.Http` and `System.IO.Compression`. Warnings are not suppressed.
Automated framework/balance/cooldown/model/input/target-policy/awakening/progression checks pass. Unity gameplay and multiplayer
still require the [manual checklist](docs/VALIDATION.md).

## Controls and config

BepInEx creates `BepInEx/config/reddeq.utilitysorcery.cfg`.

| Section / entry | Default | Purpose |
| --- | --- | --- |
| Progression / DebugMode | false | Server-synchronized trance bypass and administrator progression tools; sitting required |
| Progression / ResourceRequirementsEnabled | true | Enable paid learning; false locks it rather than making it free |
| Progression / ShiftTremblingDustCost | 1 | Trembling Dust to learn Shift |
| Progression / AirShiftTremblingDustCost | 3 | Trembling Dust to learn Air Shift after Shift |
| RunicDeer / Enabled | true | Natural Black Forest spawning |
| RunicDeer / SpawnChance | 5 | Percent per native spawn attempt; provisional balance |
| RunicDeer / SpawnInterval | 600 | Seconds between spawn attempts |
| RunicDeer / MaxSpawned | 2 | Native nearby population cap |
| RunicDeer / GroupSize | 1 | Maximum natural group size |
| RunicDeer / ShiftDistance | 10 | Maximum actual teleport displacement, metres |
| RunicDeer / MeleeCooldown | 5 | Player melee Shift interval; immunity is continuous |
| Food / TremblingNeckTailEitr | 15 | Native food Eitr stat |
| DreamSystem / PotionRecipeEnabled | false | Recipe registration; restart required |
| Equipment / SorcerersMarkEitrBonus | 20 | Permanent maximum Eitr after awakening; independent of Mark visibility; never refills current Eitr |
| Input / UseAbility | G | Cast selected ability |
| Input / SwitchAbility | H | Cycle assigned, learned abilities in slot order |
| Shift / BaseDistance | 10 | Range at skill 0, metres |
| Shift / MaxDistance | 20 | Range at skill 100 |
| Shift / BaseEitrCost | 20 | Cost at skill 0 |
| Shift / MinEitrCost | 10 | Cost at skill 100 |
| Shift / Cooldown | 0 | Seconds after success |
| Shift / SkillGain | 1 | Temporary native skill gain after success |
| Shift / ProbeDepth | 4 | Maximum downward probe, metres |
| Shift / MaxSlope | 45 | Maximum support slope, degrees |
| Debug / EnableLogging | false | Cast failures and owner/spend/XP counters at Debug log level |
| Debug / EnableCommands | false | Register `rus_debug`, restart required |
| Debug / AbilityCount | 0 | Additional no-op test abilities (0–2), restart required |

Range and cost interpolate linearly using only the native Shift skill: level 0/50/100 gives 10/15/20 m and 20/15/10 Eitr.
Vanilla world Eitr rate applies to resource consumption, consistently in affordability and spending.
Enable BepInEx Debug logging as well as Debug.EnableLogging to inspect rejection reasons.
Input uses Jötunn's normal UI blocking; no per-ability hotkeys.
Gameplay shortcuts accept additional held keys: W/Shift/Space and mouse buttons do not prevent G/H.
Configured modifiers remain required, and only a fresh main-key press triggers the action.
The permissive key check reads current config values; Jötunn still registers the actions.
Its non-public TakeInput gate is reused via a cached delegate because its public ZInput shortcut
wrapper rejects unrelated held keys before checking GUI state. No input Harmony patch is added.

## Casting and targeting

The controller validates local ownership, learned ability in the active unlocked slot, trance input blocking, life/teleport/attachment state, permanent awakening, cooldown and Eitr.
The ability resolves a target without moving the player, then the controller rechecks requirements,
reserves Eitr and executes. Only successful execution starts cooldown and grants XP via SkillService.
Rejected execution restores both the actual Eitr amount and the previous regeneration timer.

The camera centre ray is sampled far to near, clipped at the first obstruction.
Third-person camera offset does not consume Shift range; visibility from the eye to the ray is
checked to prevent camera peeking through geometry. Downward probes consider only the first
collision, with static support/component and slope checks. Complete the surface pass before air
fallback. The final player pivot must be inside the real player-origin range sphere.
Only the destination is tested with the character's full capsule; no capsule sweep blocks windows.
With Air Shift enabled and an upward aim, only surfaces above the starting feet count as suitable:
the current floor or lower ground cannot pull an ascent back down. Elevated roofs retain priority.
Horizontal/downward aim and surface-only mode retain their normal ground search.

Search is discrete (normally half a capsule radius per step, capped at 128 intervals), so a very
small platform between samples can be missed. Failed candidates can fall back to a nearer destination.
A capsule-radius minimum displacement prevents casting repeatedly onto the same spot.

## Teleport and persistence

The installed `Player.TeleportTo` is a delayed portal operation that requires a floor and may roll back.
Shift instead moves the owning player's Rigidbody and transform synchronously, resets contact/fall
state, and uses vanilla `ZSyncTransform.SyncNow` to update the ZDO. No custom RPC or Harmony patch.
Cached Harmony accessors reset non-public state where no public API exists; game updates need
verification of those member names. Air Shift falls normally after arriving.

Character initiation, trance unlock, slots, learned abilities, modifier ownership/settings permanent awakening and Mark visibility are version 3 JSON in `Player.m_customData`, under
`reddeq.utilitysorcery.save.progression`. Valheim saves it with the character. Skill level remains native.
Malformed/unsupported data is preserved and unlocks fail closed, with one read error per unchanged payload; reloading changed character JSON invalidates the cache.
Version 1 Air Shift data migrates without automatically learning Shift or granting awakening.
Version 2 upgrades retain all existing progress and default to locked trance. Both enabled and disabled
saved parameters become learned modifiers. Slot IDs are preserved; new debug additions are capped at three.
0.4.0 adds optional `FirstAwakeningCompleted` (old saves default false), alongside the existing trance flag.
First awakening preserves existing slots and never learns Shift automatically.
Version 0.2.1 uses the standard .NET JSON serializer and repairs the scalar-only initiation saves
written by 0.2.0; obsolete item-claim fields are no longer used. See the progression report for details.
Selection and assignments survive character recreation; ordinary ability cooldowns remain runtime-only; passive protection retains its existing saved world deadline.

With Debug.EnableCommands enabled:

```text
rus_debug level shift
rus_debug progress shift
rus_debug progression
rus_debug xp shift 1
rus_debug level telekinesis
rus_debug progress telekinesis
rus_debug xp telekinesis 1
rus_debug air on
rus_debug air off
rus_debug air status
```

The air commands toggle an already learned modifier and require DebugMode plus administrator rights.
The old `rus_debug learn telekinesis` command uses the same server authorization as the UI.
`progress <abilityId>` prints that skill's native level, accumulator and converted total XP; `progression` prints character JSON.
Output is marked DEBUG in the BepInEx log. Debug metadata/help are developer diagnostics.

See [Milestones 4–6 report](docs/MILESTONES_4_6.md) for review findings, algorithm and limitations.
Milestone 10 ownership/lifecycle review and fixes are complete in code. Live two-client and dedicated-server acceptance is still required; see the [multiplayer report and test plan](docs/MILESTONE_10_MULTIPLAYER.md). The progression prototype adds the new vertical loop described in its report.


Character visual details: [Permanent Mark report](docs/PERMANENT_MARK.md).

T1 runes: embedded `assets/textures/sorcerers_mark_t1.png` and `assets/textures/shift.png`, no AssetBundle required. Configure placement, size, colour, glow and bob in `[SorcerersMarkVisual]`. See [dynamic runes, configuration and tests](docs/DYNAMIC_MARK_RUNES.md).

Shift sound: embedded `assets/audio/shift.wav`, spatial playback at the starting point and native player RPC replication. Configure `[Audio]`; see [audio implementation, settings and manual tests](docs/SHIFT_AUDIO.md).

Shift VFX: two programmatic purple particle bursts, sharing one owner-validated event with the departure sound. Configure `[VFX]`; see [settings, lifecycle and manual tests](docs/SHIFT_VFX.md).

Passive defensive Shift indicator: a small violet orb circles the existing Mark, showing readiness, cooldown and insufficient maximum Eitr. Configure client-local [PassiveIndicators]; see [architecture, settings and manual checks](docs/PASSIVE_INDICATORS.md).

Mark ability reaction: successful Shift pulses the visible rune for one second; ability metadata can specify its own activation colour. Configure `[MarkAbilityReaction]`; see [reaction API, settings and tests](docs/MARK_ABILITY_REACTION.md).

Content IDs use the `ReddeqUS_` prefix and are centralized in `src/Core/SorceryPrefabIds.cs`.
See [naming conventions](docs/NAMING_CONVENTIONS.md), the [rename table, validation and manual checklist](docs/PREFAB_ID_UNIFICATION.md), and the [audit of other identifier categories](docs/IDENTIFIER_AUDIT.md).
Old test items/world objects using previous prefab IDs may no longer load correctly. No aliases, migrations or automatic save deletion are provided.

Console item checks (with the vanilla `spawn` command enabled):

```text
spawn ReddeqUS_RunicAntler 1
spawn ReddeqUS_TremblingDust 1
spawn ReddeqUS_RunicClaw 1
spawn ReddeqUS_WeightlessDust 1
spawn ReddeqUS_TremblingNeckTail 1
spawn ReddeqUS_SorceryDust 1
spawn ReddeqUS_DreamPotion 1
spawn ReddeqUS_SorcerersMark 1
```
Internal IDs now follow [the final naming conventions](docs/NAMING_CONVENTIONS.md). See [all internal renames, validation and multiplayer acceptance](docs/INTERNAL_IDENTIFIER_UNIFICATION.md). Old test characters/worlds/configs are not migrated; update every client and server together. Local Runic Deer visuals use [RunicDeerVisual].

A portable subset of current configuration defaults is available in [config_example.cfg](docs/config_example.cfg); automated checks parse it with the real reload preflight.

The teleport ability is named Shift consistently throughout the project; see the [rename and validation report](docs/SHIFT_RENAME.md).
