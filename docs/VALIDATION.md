> Текущая приёмка разделения навыков: [ABILITY_SKILLS.md](ABILITY_SKILLS.md). Release компилируется, 1671 автоматическая проверка проходит, два прежних MSB3277; Valheim не запускался. Проверить два навыка RU/EN, 100/0 и 0/100, раздельный XP, logout/login, смерть и remote/dedicated. Постоянная Метка заменяет исторические инструкции ниже по Focus/предмету; текущие требования в PERMANENT_MARK.md.

# Milestones 1–10 code validation

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

Release build and 328 framework/balance/cooldown/model/input/target-policy/Focus checks pass against the installed game
dependencies. Existing two MSB3277 warnings remain; no new warnings/errors. No Unity runtime or live
multiplayer validation was performed. API decisions and static case review are documented in
[MILESTONES_4_6.md](MILESTONES_4_6.md).

The full ownership review, static multiplayer matrix and step-by-step two-client/dedicated acceptance
plan are in [Milestone 10](MILESTONE_10_MULTIPLAYER.md). Live test status remains NOT RUN.

## Static case review

| Case | Code-level outcome |
| --- | --- |
| Skill 0 / 50 / 100 | Range 10 / 15 / 20; cost 20 / 15 / 10, tested |
| Insufficient Eitr | Return before targeting/spending; no movement/XP/cooldown |
| Exact Eitr | >= affordability permits the exact cost |
| Normal ground | Downward first hit -> support/slope -> full capsule check |
| Solid wall | Ray clips far bound; only candidates before it |
| Real window | Thin ray only, no capsule path sweep |
| Roof below aim | Downward search, surface priority even with Air Shift |
| Low ceiling / narrow destination | Full final capsule overlaps -> candidate rejected |
| Actual endpoint outside range | Pivot-to-pivot sphere check rejects candidate |
| Surface-only, no valid surface | Cast fails |
| Air enabled, no surface | Separate air pass with range/clearance validation |
| Failed execution | Actual Eitr and regen timer refunded, no XP/cooldown |
| Reload / remote / dedicated | Local-player guards and native persistence/replication; runtime test required |

## Manual Valheim checklist

Use a test character and world, installed BepInEx/Jötunn and the built mod DLL.
Craft and equip Sorcerer's Mark (1 Resin, no station). It is required for casting; let Eitr regenerate normally.
Enable Debug.EnableCommands for saved modifier testing; EnableLogging plus BepInEx Debug logging
shows failures. Default bindings G/H.

- [ ] Startup: one production ability, Shift selected; no exceptions. EN/RU skill/Shift/Air Shift tokens.
- [ ] Flat terrain: repeated casts land above ground without embedding, staying within range.
- [ ] Uphill/downhill: correct height and capsule clearance; reject slopes over the configured limit.
- [ ] Cliff: maximum 4 m downward search by default; do not snap far below the aim line.
- [ ] Roof: aim just above reachable roofs; land on the roof with Air Shift both off and on.
- [ ] Multi-floor building: select reachable upper floor/roof; no descent through intermediate floors.
- [ ] Window: ray through a real opening smaller than the player; arrive in a roomy space behind it.
- [ ] Doorway: open door permits a destination; closed door blocks its collider.
- [ ] Solid wall: never arrive behind it; a shorter valid landing before the wall is permitted.
- [ ] Low ceiling: invalid capsule destination rejected; if no nearer valid landing exists, fail.
- [ ] Narrow destination: clear sight line but insufficient capsule room -> reject that candidate.
- [ ] Range boundary: a ray sample within range whose final lowered/raised pivot is outside must fail;
      any fallback landing must also satisfy the actual pivot distance.
- [ ] Open sky: Air off fails when no surface qualifies. Air on uses a clear air point and then falls.
      When aiming upward with Air Shift, same-level/lower ground is unsuitable; elevated roofs still win.
- [ ] Air ascent from flat ground: stand still and aim slightly/steeply upward, then G. Arrive above
      the original position and fall normally. Repeat while moving and from a roof. Aim above a
      reachable elevated roof to verify surface priority. Air off must still require a surface.
- [ ] Low Eitr: below cost -> no movement, spending, XP or cooldown. Exact cost succeeds.
- [ ] Skill 0: 10 m / 20 Eitr; skill 50: 15 m / 15 Eitr; skill 100: 20 m / 10 Eitr.
      Search sampling can land slightly short of the maximum.
- [ ] Non-default world Eitr rate: affordability and actual consumption agree.
- [ ] Air off/on: rus_debug air off/on/status changes the saved character modifier.
- [ ] Override: AllowAirShiftDebug=true permits air without changing saved status; disable it to restore
      the saved rule.
- [ ] Reload: save/logout/login, character recreation and server restart preserve the modifier;
      another character stays independent. Skill stays in native persistence.
- [ ] Malformed/future progression version: log once, retain original JSON, lock saved Air Shift.
- [ ] Cooldown: set nonzero, repeat G; only success starts cooldown. Invalid casts do not start it.
- [ ] XP: successful teleport grants configured native gain; every rejected cast leaves XP unchanged.
- [ ] Air gravity/fall state: no stale fall damage from the pre-Shift height; normal falling from
      the destination remains. Test departing a moving ship/platform while not attached.
- [ ] Input regression: hold W, W+Shift, W+A, Space and right mouse while pressing G/H.
      Abilities and switching must respond; movement must continue after Shift.
      Test Ctrl+G with W+Shift held: Ctrl remains required, extra keys remain permitted.
      Holding G must not repeatedly cast. Remap/unbind the key and confirm current config is honoured.
- [ ] Input/UI/lifecycle: chat, console, inventory, menus, death, respawn, portal, seated/attached,
      loading, logout and character switch produce no remote/stale casts or exception spam.
- [ ] Optional debug abilities: H cycles Shift then the opted-in no-ops; no-op abilities remain free
      and grant no XP. Registry zero/one/multiple cases are covered by automated tests.
- [ ] Single-player and listen host: repeat terrain/window/roof/air/resource/reload cases.
- [ ] Remote client: repeat cases; another player observes the final movement, no duplicate XP/spend,
      snap-back or attachment to the previous platform.
- [ ] Dedicated server: no local-player/camera/HUD exceptions; clients connect, cast and reconnect.
      Confirm owner-only casting and native replication under latency.
- [ ] Disable debug options after testing; saved Air unlock remains until explicitly switched off.

Physics outcomes, gameplay feel and multiplayer replication require these tests before release.
No next milestone is implemented.

## Milestones 7–9 — Focus / Mark (requires in-game validation)

- [ ] With exactly 1 Resin and no Workbench or other station, discover and craft exactly 1 Mark.
      With 0 Resin, crafting is unavailable. Verify no quality upgrade recipe.
- [ ] Right-click Mark to equip/remove; repeat with its hotbar key.
      Native equipped indicator and localized Focus/+Eitr tooltip must agree.
- [ ] Equip Megingjord and Mark simultaneously; belt, weapons, shield and armor remain unchanged.
- [ ] With no Eitr food at 0/0, equip -> 0/20; only vanilla regeneration subsequently fills Eitr.
- [ ] With Eitr food at 30/80, equip -> 30/100; no extra current Eitr is granted.
- [ ] Remove at 15/20 without food -> 0/0. Remove at 50/100 with food -> 50/80.
- [ ] Repeat equip/Shift/remove/equip rapidly; current Eitr must not refill or bonus accumulate.
- [ ] Change SorcerersMarkEitrBonus; after ordinary stat recomputation verify exactly the new bonus.
- [ ] Without Focus, G gives localized rejection: no target search, teleport, Eitr spending, XP or cooldown.
- [ ] With Focus and enough Eitr, Shift works. Remove Focus, verify Shift remains selected;
      re-equip and cast without switching abilities. At skill 0/100 test exact-cost casts with full capacity.
- [ ] With two Mark instances, equipping the second replaces the first; at most one indicator/bonus.
      Normal items cannot satisfy Focus. Transfer/drop/delete equipped Mark and verify immediate removal/clamp.
- [ ] Save/logout/login and change world/character; Focus restores only for its actual character,
      preserves current Eitr, and applies bonus once. Repeat inventory reload/respawn.
- [ ] Die under normal death rules: Mark moves into grave, slot/bonus disappear. Recover and re-equip.
      Repeat retained-equipment/no-item-loss/lose-equipment world settings.
- [ ] Test single-player and host; repeat crafting/equip/resources/reload/death as a remote client.
      With a dedicated server, confirm no local-player/UI exceptions, independent players, reconnect,
      native Eitr replication and matching item/recipe registration on clients and server.
- [ ] Verify English and Russian names, description, stat tooltip and Focus-required message.

## Character Focus visual

- [ ] Equip/remove/re-equip and replace Mark: exactly one floating rune or none; no duplicate copies.
- [ ] Shield/torch/weapons plus Focus and Megingjord: all equipment stays active.
      Test blocking, attacks, dodge, swimming and emotes.
- [ ] Check upper-torso attachment fit on male/female models, gloves/armor and camera distances;
      placeholder offset/clipping and visibility/LOD require in-game tuning.
- [ ] Save/login, world change, death/respawn and drop/delete/transfer: visual follows real equipment.
- [ ] Host/remote client: observe another player's equip/remove; two characters stay independent.
      Test late join, reconnection and streamed-out/in Player representations.
- [ ] Dedicated server: no geometry or local UI assumptions; clients receive the owner Focus ID through ZDO.
- [ ] Unavailable visual/attachment: Focus bonus and ability casting keep working; no repeated warning spam.

## T1 floating rune

- [ ] Restart with the new DLL; equip existing Mark and confirm the embedded-rune/shader startup log.
- [ ] Berkana PNG has no opaque background; readable pale-blue main rune with Bloom off, day/night/interiors.
- [ ] World walls occlude the effect; transparent glow/main plane and other VFX sort correctly.
- [ ] Rune floats outside/above the left shoulder; 1.5 cm bob, 2.5 s cycle and faint pulse, no spinning.
- [ ] Test male/female, armor/gloves, running/attacking/swimming/blocking, shield/torch and camera angles.
      Tune [Sorcerers Mark Visual] MarkOffsetX/Y/Z and MarkScale; Rotation/Size remain in [SorcerersMarkVisual].
- [ ] Rapid equip/remove/replacement, death/respawn, reload and camera-unavailable transitions produce no duplicates/leaks.
- [ ] Host, remote client, late join and streamed-out/in representations show matching equipment state;
      animation remains local and the dedicated server creates no graphics.


## Dynamic Mark runes

- [ ] Equip the Mark with no ability assigned: Berkana above/outside the left shoulder.
- [ ] Assign/select Shift: Raidho immediately, before casting. Clear assignment: Berkana.
- [ ] Switch to an unknown/unmapped debug ability: Berkana. Toggle Shift modifiers: rune unchanged.
- [ ] Successful Shift retains the existing colour transition, glow, pulse and teleport VFX; rejected casts do not flash.
- [ ] Switch selection during a reaction: existing object and timeline persist, no duplicates or material changes.
- [ ] Remove/re-equip, reload the character, die/respawn and reconnect: correct local rune is restored.
- [ ] Change each MarkOffsetX/Y/Z and MarkScale using a config editor/reload: update without re-equipping.
- [ ] Check male/female models, running, jumping, attacks, shield, swimming, camera angles and character preview.
- [ ] Dedicated server with multiple clients: equipped remote Marks attach to the shoulder, retain Berkana
      (selection is not replicated), and keep existing Shift reactions. Check late join and streaming out/in.
- [ ] Optional fault-injection builds: missing shift.png falls back to Berkana; missing base PNG still permits
      Raidho for local Shift, while unavailable base states hide the symbol without breaking gameplay.
