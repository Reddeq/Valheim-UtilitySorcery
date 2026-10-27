# Milestone 10 — Multiplayer validation

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

Status: code review, targeted fixes, real Release build and automated checks completed.
Live single-player, two-client and dedicated-server acceptance remains **NOT RUN**.
This report does not certify latency behavior or claim that multiplayer sessions were executed.

## Scope and files

Created:
- `src/Core/PlayerAuthority.cs`
- `docs/MILESTONE_10_MULTIPLAYER.md`

Changed:
- `src/Abilities/AbilityController.cs`
- `src/Abilities/Shift/ShiftTargetResolver.cs`
- `src/Abilities/Shift/ShiftTeleport.cs`
- `src/Core/ModConfig.cs`
- `src/Equipment/SorceryEquipmentService.cs`
- `src/Equipment/SorceryEquipmentHooks.cs`
- `src/Equipment/SorceryFocusSlot.cs`
- `src/Equipment/SorcerersMarkVisualAssets.cs`
- `src/Equipment/SorcerersMarkVisualController.cs`
- `src/Input/SorceryInput.cs`
- `src/Plugin.cs`
- `src/Progression/SorceryPersistence.cs`
- `src/Skills/SkillService.cs`
- `tests/Program.cs`
- `README.md`
- `docs/VALIDATION.md`

No new gameplay, RPCs, dependencies, Harmony patch targets or persistent identifiers.
Balance, recipe, skill curve, surface/window/roof targeting, Air Shift behavior and asset workflow remain unchanged.

## Review findings and fixes

1. **Network ownership was insufficient for Focus publication.** A server-owned remote representation
   does not have the character's inventory. Previously its visual controller could derive an empty Focus
   and overwrite the replicated ID. Publication now requires both local character identity and valid
   ZNetView ownership. Other representations read the last replicated ID, including server-owned ones.
   This is a code-level ownership edge case, not a claimed reproduction in a live session.
2. **Equipment mutation and remote reads were insufficiently restricted.** Unequip/recalculation had
   no owner guard; querying a remote Player created an inventory-listening slot. All gameplay slot
   access, equip/remove and Eitr recomputation now require the owned local character. Remote queries
   return no gameplay Focus/bonus; visuals use ZDO instead. Inventory callbacks also stop mutating
   after ownership loss. No complete remote inventory is needed.
3. **Input interruption could reset state or race deferred destruction.** Input detached by destroying
   its controller and always added another on attach. It now disables and reuses the sole component on
   that Player, preserving selection/cooldowns during temporary disable or ownership interruption.
   DisallowMultipleComponent protects input, ability, slot and visual components. New Player objects
   get their own state; destroyed Players release it. Plugin shutdown removes all these player components.
4. **Resolver/teleport relied on upstream guards.** Both now reject invalid/nonlocal/unowned calls before
   camera, collider or body access. World respawn/shutdown gates protect input and execution. Existing
   dead/attached/cutscene/portal checks remain. Refunds cannot mutate a Player after ownership loss.
5. **Progression cache could remain stale on the same Player object.** Cached Air Shift data is now
   compared against the actual character JSON. A changed payload is re-read; malformed/future data
   is preserved and fails closed, logging once for an unchanged payload. No format/key changes.
6. **Load finalization looked up a slot again.** The existing Player.Load hook now pairs BeginLoad and
   EndLoad through Harmony __state, using the exact original slot even after a lifecycle transition.
   Visual publication waits during load; restored inventory is reconciled before final Eitr recomputation.
7. **Dedicated startup and plugin teardown needed explicit boundaries.** Headless/dedicated processes
   do not create the input component or cosmetic templates. Teardown detaches inventory callbacks,
   disables/destroys controllers and visuals before disposing assets, then clears static service references.
   The one-time teardown component search is never used in Update.

## Authority and replication map

| System | Owner / execution | Character storage | Other clients / server |
| --- | --- | --- | --- |
| Utility Sorcery | Caster's client, SkillService owner guard | Native Skills save, Jotunn custom ID | No duplicate XP processing |
| Selection / cooldown | One AbilityController on owned local Player | Runtime only, see limitation below | No synchronization needed |
| Shift target / Air choice | Caster, one resolver invocation during actual cast validation | Air modifier in version-1 m_customData JSON | Never replay physics on a remote representation |
| Shift position | Caster changes Rigidbody and transform | Vanilla character/world lifecycle | ZSyncTransform -> ZDO position/velocity -> remote ZSyncTransform |
| Current Eitr | Caster's native Player resource | Native Player save/load | Vanilla UpdateStats publishes Eitr |
| Focus / max Eitr | Actual equipped item in local character inventory | Native ItemData.m_equipped and prefab identity | No remote inventory or stat accumulator |
| Focus cosmetic | Character owner publishes stable ID | Current Player ZDO, derived from item after load | Every representation reads ID and creates at most one local visual |
| Content definitions | Plugin registration on each process | No per-player mutable values in registry | Matching mod/dependency versions and balance configs for testing |

Local authority is `player == Player.m_localPlayer` AND a valid owned ZNetView. Null/destroyed Player
and missing/invalid view are rejected before owner access. Network ownership alone does not authorize
character gameplay. Input attaches only to this character, is disabled when ownership changes, and
continues using the existing Jotunn/Player GUI gate. A ready world, ZInput, Hud and GameCamera are
required before key polling. No remote controller is created by Humanoid.Start; that hook adds only visuals.

## Real API verification

Inspected the installed assembly_valheim, UnityEngine.CoreModule and Jotunn 2.30.2 IL with the existing
BepInEx Mono.Cecil; no guessed API, downloaded dependency or production stub was used.

- Game.SpawnPlayer sets the local Player before PlayerProfile.LoadPlayerData. Thus the local-owner
  Focus load guard permits normal login/respawn restoration.
- Player.Load loads inventory and later saved maximum/current Eitr, then EquipInventoryItems.
  EquipInventoryItems clears m_equipped only when EquipItem returns false. Focus's load branch
  accepts the saved flag and defers recomputation until EndLoad. Saved maximum is never added to itself.
- Player.GetTotalFoodValue starts Eitr from zero and sums food; the existing postfix adds the current
  Focus definition once. SetMaxEitr sets capacity and clamps current Eitr; it does not refill on increases.
- Player.UseEitr multiplies by Game.m_eitrRate. An owner calls RPC_UseEitr **directly**, once;
  only a non-owner would send an RPC. This mod guards that path and adds no RPC handlers.
- ZSyncTransform.SyncNow calls OwnerSync. OwnerSync restores ZDO position on first ownership acquisition,
  so Shift's pre-move SyncNow remains necessary. After moving, it writes the new position and velocity
  to ZDO. ClientSync/SyncPosition consume the result; remote interpolation and snapping stay vanilla.
  Short jumps may be visually interpolated by vanilla; no custom cosmetic teleport protocol was added.
- Player.TakeInput handles chat, console, text fields, inventory, menus, minimap, free camera, death,
  cutscenes and portal state. Game.WaitingForRespawn/IsShuttingDown add explicit transition protection.
- Native death/drop enumeration excludes a custom Misc slot; existing narrow equipment hooks remain
  necessary. Inventory changes and normal death-world rules still determine actual Focus availability.
- The locally available game DLL is the client build (its ZNet.IsDedicated returns false). Dedicated
  safety is statically reviewed with headless guards, but the dedicated binary/runtime was not available
  for a separate real server build/run. Do not interpret the client build as a dedicated runtime test.

## Cast transaction: Eitr, XP, cooldown

The existing synchronous pipeline remains: local owner -> Focus -> cooldown/affordability -> target
validation -> recheck owner/Focus/Eitr -> one native reservation -> execute -> success effects.
Insufficient Eitr, missing Focus and failed targeting return before reservation. Rejected execution
refunds the actual world-rate-adjusted amount and the prior regeneration timer while the caster remains
owned and alive as a Unity object. A destroyed/lost-owner object is not mutated during teardown.
Only success starts that controller's cooldown and calls SkillService.AddExperience once. The shared
Shift definition holds no prepared target: the execution closure is per AbilityContext and consumed once.
There is no replicated callback or server-side resource/XP handler to double-process a successful Shift.

Maximum Eitr remains `fresh native food Eitr + current Focus stat`, not `savedMax + bonus` or an event
accumulator. Reconnect/load recomputes once after native current-Eitr restoration. Removing Focus clamps
current Eitr and leaves selected ability unchanged. Re-equipping creates capacity only; vanilla regeneration
continues. A's equipped Focus can neither give B capacity nor satisfy B's cast requirement.

## Cosmetic state and lifecycle

Stable ZDO key remains `reddeq.utilitysorcery.focus_visual`; value is `ReddeqUS_SorcerersMark` or empty.
Only the character's local network owner writes changed values. No quality, durability, item JSON,
inventory or GameObject is transmitted. ZDO is cosmetic output and never grants gameplay access.

Each representation refreshes immediately at initialization and every 0.2 seconds, so late join and
stream-in do not depend on a past equip event. The existing ID/attachment/instance comparison prevents
repeated instantiation. Replacements disable and detach the old object before deferred Destroy.
OnDisable/OnDestroy remove cosmetics; missing attachment/prefab fails independently of gameplay and
repeated identical warnings are suppressed. Dedicated/headless rendering exits before instantiation.
The temporary wrist gem still needs in-game placement/visibility checks.

## Mutable statics and subscription audit

- SorceryEquipmentHooks.Service, harmony, definitions, visualAssets and logger are the only mutable
  static service fields. They are plugin-level dependencies, not current equipment, selected ability,
  cooldown, progression or instantiated player visual. Uninstall clears them. No static player-state
  conversion was necessary.
- Static readonly Eitr/food/input delegates are cached API accessors; they contain no per-player state.
  Definitions and constants are appropriate shared data. Runtime targets, slots and visuals are instances;
  progression cache is weakly keyed per Player and now also validates the serialized payload.
- Inventory.m_onChanged: subscribed once on slot creation; unsubscribed on destruction and synchronously
  on plugin teardown. Reconnect does not register another callback on a surviving slot.
- SorcerersMark registration: prefab event unsubscribed on success, failure and Dispose.
- Visual template registration: prefab event retained for content lifecycle, idempotent while template
  exists; unsubscribed on Dispose.
- Harmony: existing patch set installed once by plugin startup, removed by UnpatchSelf. No Update patches.
- Jotunn buttons and debug command are process-lifetime registrations, not per-player event subscriptions.
  Reconnect/respawn does not register them again. Input Initialize is idempotent. The installed InputManager
  and CommandManager expose no remove API; live plugin unload/reload is not advertised as supported.
  Restart after changing options marked restart-required. Local polling stops on disable/teardown.
- No custom RPC registrations exist; native Valheim RPCs were not patched or reimplemented.

## Static validation matrix

All rows below are code-level conclusions; their live acceptance checkboxes remain pending.

| Case | Expected code-level outcome |
| --- | --- |
| A wears Mark, B does not | A gets +20 capacity/cast permission; B gets neither |
| A Shifts | One owner execution/spend/XP grant; B consumes native movement state only |
| A and B Shift together | Separate contexts, resource fields, cooldown dictionaries and native skills |
| Failed target / insufficient Eitr / no Focus | No movement, net spend, XP or cooldown |
| A reconnects | Fresh local component, native equipped flags restored, deterministic +20, no duplicate visual |
| B joins late / re-enters range | Current ZDO ID produces A's cosmetic without replaying equip |
| A removes Focus | Capacity/clamp recomputed, cast blocked, selection retained, ID cleared |
| Death/respawn | Native drop/retention rules, actual inventory authority, no old item reference or accumulated bonus |
| Ownership lost / remote server-owned Player | No gameplay writes and no blank cosmetic overwrite |
| No local Player / missing ZDO | No local input/targeting/resource operations; visual clears safely |
| Dedicated | Content registered, no local input initialization/camera resolution/rendering geometry |

## Build and remaining limitations

- Real Release clean succeeded, followed by normal `build.ps1 -RunChecks`; final normal build repeated
  after teardown changes. **0 errors, 91 checks passed.** Four added checks exercise independent players'
  cooldowns and a fresh character lifetime. These are managed tests, not simulated Unity/network sessions.
- Two existing MSB3277 reference conflicts remain: System.Net.Http and System.IO.Compression. No new
  compiler warnings, no suppression. Real installed Valheim/BepInEx/Jotunn/Unity references were used.
- CopyToUnity ran successfully. SHA-256 of the final built mod and Unity copy matched. No build target,
  project asset settings, prefab workflow or tracked machine-specific paths were changed.
- DLL/PDB, inspection output and build logs stay ignored. The working tree already contained an edited
  README and untracked project files before this task; no commit, reset or unrelated cleanup was done.
- Existing specification gap is preserved explicitly: selectedAbility is not in version-1 JSON; a new
  Player selects the first registered ability. With the current single production ability that is Shift.
  Cooldowns are also runtime-only. Temporary input interruption now preserves both; reconnect creates
  fresh runtime state. This milestone does not introduce persisted cooldowns or new progression features.
- Owner-authoritative behavior is not server-side anti-cheat or config enforcement. Keep matching balance
  settings during validation; no universal networking framework was introduced.
- Rubber-banding, real delivery latency, graphics, save-file round trips, death modifiers and dedicated
  startup must be tested in Valheim. Recommended next work is this acceptance plan, before any new feature.
  Sorcery Altar and later milestones were not started.

## Manual multiplayer acceptance plan

Record client/server versions, world modifiers, config values, scenario outcome and relevant logs.
Use disposable test characters/worlds and the same built mod plus dependencies on all three processes.
Do not mistake vanilla regeneration between observations for an equip refill.

### 1. Instrumentation and single-player baseline

- [ ] Set Debug.AbilityCount=0. Enable Debug.EnableLogging and BepInEx Debug log output. Optionally enable
  Debug.EnableCommands, then restart. Keep normal 10->20 m, 20->10 Eitr and +20 Mark defaults.
- [ ] Start single-player, craft/equip Mark alongside Megingjord and a shield. Confirm one wrist gem,
  unchanged vanilla equipment, 0/0 -> 0/20 immediately on equip, then ordinary regeneration.
- [ ] Use `rus_debug level` and native skill display before/after casts. At skill 0 and full 20 Eitr, cast
  once: one movement and immediate cost 20 at default world rate. Repeat at a known skill level if desired.
- [ ] Successful-cast Debug lines identify Player ZDO, network owner, ability, cumulative successes,
  XP-grant calls, actual spent Eitr and controller count. Expect controllers=1 and each positive-gain
  successful Shift to increment both counters once. Counters reset on new Player creation, not input pause.
  Native skill modifiers affect actual skill progress; XP-grant count measures calls, not numeric levels.
- [ ] Fail with insufficient Eitr, without Focus, and with no valid destination (ensure no nearer landing
  can succeed). Each leaves position/resource/XP unchanged and starts no cooldown.
- [ ] Recheck window/roof/slope/blocked-body cases and `rus_debug air on/off/status`; upward Air Shift
  still falls normally and still prefers a suitable elevated roof. Saved Air state survives reconnect.

### 2. Listen host A + remote client B

- [ ] A wears Mark, B does not. Only A gets +20/can cast; B's failed cast spends/grants nothing.
  B sees A's single gem. Remove/re-equip A's Mark and verify B observes disappearance/restoration.
- [ ] B equips its own Mark with normal Utility still equipped. A sees it. Check independent current/max
  Eitr. Remove B's Mark: A is unaffected. Repeat all equip/remove tests with roles reversed.
- [ ] A casts once while B watches, then B casts while A watches. Compare each caster's log counters:
  one success, one XP grant, one cost. Observer has no cast log for the other Player. Confirm final positions.
- [ ] Both cast nearly simultaneously and repeatedly. Destinations, Eitr, XP and controllers remain separate.
  Temporarily set ShiftCooldown=3 on both: A's cooldown cannot block B; return it to 0 afterwards.
- [ ] Cast at short and full range while observers watch. Check for return to the old position, lasting
  disagreement or abnormal rubber-banding. Record normal interpolation/latency separately.
- [ ] With depleted Eitr, rapidly remove/re-equip Mark. It never refills; maximum stays food+20, not +40/+60.
  Removing at 15/20 with no food clamps to 0/0. Selection stays Shift and casting resumes after re-equip/regen.
- [ ] Chat, console, text entry, inventory, menus, portal, loading, death and attached/seat states block
  inappropriate casts and produce no exceptions. G/H still work with movement keys in normal gameplay.

### 3. Persistence, remote visuals and lifecycle

- [ ] B logs out wearing Mark and with partially depleted Eitr, then logs in. Check saved actual equipped
  item, exactly +20, one controller/gem, saved Air state and no mod-created current-Eitr refill.
- [ ] Repeat logout/login several times. Restart host world; both reconnect and repeat checks. Change worlds
  with the same character, then switch characters: Focus/progression must not leak between characters.
- [ ] A wears Mark before B joins. B sees A's gem after loading without A toggling equipment.
  Move apart beyond network range and return; repeat from both viewpoints. No duplicated gems.
- [ ] Drop/transfer/remove the equipped Mark; capacity/permission/visual follow actual inventory state.
  Equip a second Mark instance and ensure only one is marked equipped and only one bonus applies.
- [ ] Die and respawn under normal rules, recover grave and re-equip. Repeat no-item-loss/retained-equipment
  and equipment-loss world modifiers. Check actual item state, no stale Focus, no accumulated Eitr,
  and no duplicates. Record any vanilla death skill loss separately from cast XP.
- [ ] Disconnect/reconnect during nearby activity; observer retains correct remote cosmetic state until
  native representation removal. If ownership-transfer tooling is available, verify a nonlocal server-owned
  representation cannot clear the last replicated Focus ID or mutate its inventory/resources.
- [ ] Inspect male/female models, armor and animations. If a visual/attachment is unavailable in a test setup,
  verify one diagnostic per unchanged failure and that equipped Focus still grants capacity/cast access.

### 4. Dedicated server + clients A and B

- [ ] Start a real headless dedicated server with matching mod/dependencies and no local Player. Check clean
  startup/content registration and absence of input, camera, HUD or rendering exceptions.
- [ ] Connect both clients. Repeat the asymmetric Focus test, reciprocal and simultaneous Shift, failures,
  XP/cost counters, cooldown independence, late join and range-streaming checks from sections 2 and 3.
- [ ] Restart the dedicated server, reconnect both saved characters and verify one Focus bonus/controller/
  visual each. Repeat one death/respawn and one reconnect sequence on each client.
- [ ] Leave the server running while clients cast, disconnect and rejoin. Inspect all logs for repeated
  errors and confirm the server never independently resolves targets or grants/spends caster resources.
- [ ] Repeat movement observations with ordinary nonzero network latency. Archive scenario logs/results,
  then disable debug options and restore test balance settings. Saved Air unlocks require `air off` to clear.

Live sign-off is required before calling Milestone 10 multiplayer-validated for release.
