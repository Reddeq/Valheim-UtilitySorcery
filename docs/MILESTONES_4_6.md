# Milestones 4–6 implementation report

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

## Review performed before editing

Read AGENTS.md and the complete specification in docs/SPEC.md (no root SPEC.md exists).
Inspected every Milestones 1–3 source file, project references, build script, existing tests and
validation notes. The initial working tree already contained an edited README and untracked
project sources/docs; existing work was preserved without committing or staging.

- Skill: correct Jötunn SkillConfig registration with the permanent ID and native persistence.
- SkillService: native clamped level, owner/local-only RaiseSkill, no duplicate numeric state.
- Registry: ordinal stable IDs, duplicate rejection/logging, explicit order, 0/1/N support.
- Controller: explicit validate/execute results and local ownership/lifecycle guards; lacked the
  resource/cooldown/XP machinery required now.
- Input: uses Jötunn-mutated names, UI gating and current-player attachment; no remote inputs.
- Config/localization: focused and consistent; extended with Shift values and EN/RU tokens.
- No blocking architectural defect required a rewrite. IUtilityAbility, registry, skill APIs and
  existing stable identifiers remain unchanged.

## Local refactors

Added optional IAbilityCastSettings with immutable per-cast costs, cooldown and skill gain.
Existing abilities still default to zero effects. AbilityContext holds a single-use prepared
execution delegate so target results never leak between players or casts. The controller owns
generic Eitr reservation/refund, cooldowns and successful-cast XP. Attached players are rejected.
Input adds optional debug failure logging; Plugin registers Shift first and shares progression
with the debug command. No Shift-specific controller branch.

## Exact targeting algorithm

1. Obtain Utils.GetMainCamera and its centre viewport ray; require the actual GameCamera.
2. Read Character.GetCollider. Require enabled upright Y-axis capsule and derive world radius,
   height/segment, centre offset and contact margin from that real collider.
3. Project the player's eye depth onto the camera ray. Check thin eye-to-anchor and camera-to-anchor
   visibility. This preserves crosshair direction and compensates for third-person camera distance.
4. Intersect the ray with a search envelope of radius range + probe depth around the original
   player pivot. Clip the far parameter at the first non-self collision minus the contact margin.
5. Sample far to near at max(radius / 2, interval / 128), at most 129 candidates.
6. At each sample cast down at most ShiftProbeDepth (default 4 m). Only the first non-self collision
   is considered, including invalid/dynamic obstructions; never continue through it to a lower floor.
7. Require terrain/static_solid/piece layer, no Character/ItemDrop/Projectile ancestry, no attached
   Rigidbody, and a normal within ShiftMaxSlope (default 45 degrees; tiny normal rounding tolerance).
   These names were verified in installed Valheim layer-mask construction. Moving supports are rejected.
8. Compute the pivot so the lower sphere clears the support plane:
   destination = hit.point - worldCentreOffset;
   destination.y += halfSegment + (radius + contactMargin) / normal.y.
9. Validate finite configured range, actual squared pivot-to-pivot distance <= range squared,
   minimum displacement of one radius, loaded destination area and complete capsule clearance.
10. Return the first valid surface. Only after all surface candidates fail, and Air Shift is enabled,
    run a separate far-to-near air pass, placing the capsule centre on the ray and applying the
    identical range/clearance checks. Otherwise return an explicit failure.

Physics work only happens on cast. The discrete search favours the farthest sampled valid point;
it is not a continuous optimum and can miss exceptionally small ledges.

### Roofs, windows and obstructions

A roof below the crosshair is found by the downward probe, even if the camera ray never intersects it.
The complete surface pass always wins over an air destination.
A window needs only the thin visibility line to fit through its real collider opening.
The player capsule is never swept along that line. Solid ray obstructions cap all candidates;
the resolver may land before the wall. Downward probes cannot skip upper floors.
Clearance uses OverlapCapsule with actual world geometry, the player's collision matrix and per-collider
ignored collisions. Own colliders and triggers are ignored. The support collider is NOT globally
ignored, so another face of the same mesh can still block the player.
A rejected low-ceiling/narrow/out-of-range candidate may yield a valid nearer landing; the whole
cast fails when no valid candidate remains.

## Resource, progression and execution semantics

- Skill 0/50/100 => 10/15/20 m, 20/15/10 Eitr at the normal world rate.
- Player.HaveEitr was inspected: it compares strictly greater than. We compare GetEitr >= cost.
- Player.UseEitr multiplies by Game.m_eitrRate. Affordability uses the same multiplier.
- Target rejection/insufficient Eitr/cooldown cause no spending or execution.
- After targeting and a second generic validation, reserve Eitr through UseEitr.
- Execution refusal refunds the actual difference through AddEitr and restores m_eitrRegenTimer.
- Only successful execution starts the per-ability cooldown and calls SkillService.AddExperience.
- Defaults: cooldown 0 seconds, skill gain 1 (temporary configurable value).
- No Focus gate yet: the requested scope explicitly defers Milestones 7–9.

Air Shift JSON uses version 1 and abilities.shift.allowAirShift under the stable custom-data key
reddeq.utilitysorcery.progression. Default is false. No native skill level is copied.
rus_debug air on/off modifies character data; status reads saved state.
AllowAirShiftDebug is a temporary OR override, never the stored source of truth.
Unknown/corrupt versions remain untouched and locked; weak per-player caching avoids stale-player
ownership and repetitive read logging. Serialization and save/reload still need an in-game check.
Only the modifier is persisted now; selection and cooldown persistence were not expanded.

## Teleport API investigation and networking

Inspected installed assembly_valheim/assembly_utils IL using installed Mono.Cecil:

- Player.TeleportTo returns acceptance, not completed movement. UpdateTeleport waits over 2 seconds,
  performs a floor/area check and can roll back a short teleport if no floor is found.
- Character.TeleportTo base is a false-returning placeholder, not an alternative immediate API.
- ZSyncTransform.SyncNow invokes owner synchronization; OwnerSync writes the Rigidbody position,
  velocity and parent relation to the native ZDO. A first-owner sync can restore the prior ZDO pose.
- Character.IsOnGround and GetRelativePosition explain why contact and platform state need resetting.
- Player.m_customData is saved/loaded by native character persistence.

ShiftTeleport validates ownership, network view, loaded area and player state. It settles first-owner
sync and rejects if that changed the captured source position. It moves Rigidbody and transform,
zeros velocities, resets contact/liquid/fall state, wakes the body, synchronizes Unity transforms and
calls SyncNow again. Existing rotation is preserved. Air destinations immediately resume gravity.

Harmony already bundled with BepInEx supplies cached field accessors for fall/contact state and the
Eitr regen timer; cached method delegates call existing internal reset routines. There are no patches,
Update interception, custom RPCs, per-frame reflection or added external packages.
Unexpected movement exceptions attempt rollback of position, velocities and cached contact/fall state;
the controller logs the failure and restores Eitr. Rollback failure is reported explicitly.

Authority remains the owning client, as for vanilla player movement; no server anti-cheat validation
was added. Remote clients observe normal ZDO replication. Dedicated servers have no input/cast work
without a local Player. Actual multiplayer visual behaviour is not claimed tested.

## Validation outcome

Real Release build against installed dependencies: succeeded.
48 framework/balance/cooldown/model checks passed; no stand-ins or fake game API.
Two pre-existing MSB3277 warnings remain: System.Net.Http and System.IO.Compression reference versions.
No new compiler warnings or errors. Native physics, JSON serialization and live multiplayer require
the checklist in VALIDATION.md; automated checks do not simulate them.

## Files created

- src/Abilities/AbilityCastSettings.cs
- src/Abilities/AbilityCooldowns.cs
- src/Abilities/Shift/ShiftAbility.cs
- src/Abilities/Shift/ShiftBalance.cs
- src/Abilities/Shift/ShiftTargetResolver.cs
- src/Abilities/Shift/ShiftDestinationValidator.cs
- src/Abilities/Shift/ShiftTargetResult.cs
- src/Abilities/Shift/ShiftTeleport.cs
- src/Progression/PlayerSorceryData.cs
- src/Progression/SorceryPersistence.cs
- docs/MILESTONES_4_6.md

## Files changed

- ReddeqsUtilitySorcery.csproj
- src/Plugin.cs
- src/Core/ModConfig.cs
- src/Core/ModConstants.cs
- src/Abilities/AbilityContext.cs
- src/Abilities/AbilityController.cs
- src/Abilities/AbilityResult.cs
- src/Input/SorceryInput.cs
- src/Debugging/DebugSkillCommand.cs
- src/Localization/LocalizationLoader.cs
- tests/Program.cs
- README.md
- docs/VALIDATION.md

## Specification choices and limits

No change to the permanent skill ID or production ability ID.
Focus/Mark and their generic requirement are deferred by the explicit task scope.
World Eitr rate remains native; the specified cost endpoints describe the normal rate.
The spec does not prescribe numerical probe depth, slope, XP or search sampling: defaults are
4 m, 45 degrees, 1 native skill gain and bounded half-radius sampling. Negligible moves below one
capsule radius are rejected to avoid stationary XP farming.
Only Air Shift persistence is introduced, as requested; selected ability persistence remains deferred.
Immediate teleport uses native replication with Unity movement because the public portal API cannot
satisfy Air Shift. Internal member access creates a game-version compatibility point, documented above.

Next milestone: 7, Sorcery Focus, only after gameplay validation and a separate request.
This task stops at Milestones 4–6.

## Follow-up: casting while other inputs are held

The installed Jötunn ZInput_GetButtonDown wrapper invokes BepInEx KeyboardShortcut.IsDown.
Inspection of KeyboardShortcut.ModifierKeyTest confirms it rejects additional held keyboard keys,
including movement and sprint. BlockOtherInputs defaults false and is not the cause.

Added src/Input/GameplayShortcut.cs: fresh main-key press plus all configured modifiers, allowing
unrelated held keys. SorceryInput applies this to both global actions and reuses the exact Jötunn
TakeInput GUI/player gate through a startup-cached delegate; no Harmony input patch or reflection
in Update. Registration, keybind config format and local-player lifecycle remain unchanged.
Tests use actual BepInEx/Unity assemblies with supplied key-state functions, not game API stand-ins.

Changed: SorceryInput.cs, tests/Program.cs, tests/FrameworkChecks.csproj, README.md, VALIDATION.md
and this report. Created: GameplayShortcut.cs. No specification deviation or next-milestone work.
Release build succeeds, 58 checks pass, including 10 input regressions. The same two pre-existing
MSB3277 warnings remain. Valheim runtime checks for movement, UI gating and remapping remain required.

## Follow-up: upward Air Shift from a supporting surface

The original global surface pass searched back to the caster and found the starting floor,
preventing ascent even when the desired air destination was above it. The latest user instruction
clarifies that standing on flat terrain must allow Air Shift upward.

Added ShiftSurfacePolicy.cs and applied it before validating surface candidates. When Air Shift
is enabled and camera-ray direction.y > 0, support must be above the original capsule bottom
plus the real Unity contact margin. Same-level/lower ground cannot intercept an upward cast.
Elevated roofs retain priority across the surface pass. Horizontal/downward aiming and Air off
retain the original behaviour. The capsule bottom uses actual centre, half-segment and radius.
Range, obstruction, clearance, resources, persistence and networking are unchanged.

This refines SPEC surface-first to mean suitable supports in the requested direction; it is
authorised by the user correction. No new balance/config value or progression change is introduced.

Created: src/Abilities/Shift/ShiftSurfacePolicy.cs.
Changed: ShiftTargetResolver.cs, tests/Program.cs, README.md, VALIDATION.md and this report.
Real Release build succeeded; 67 checks passed, including 9 ascent/surface-priority regressions.
The same two pre-existing MSB3277 warnings remain; no new errors/warnings.
Runtime tests: flat ground and roof ascent while stationary/moving; slight/steep upward aim;
elevated-roof priority; horizontal/downward aim; Air off; normal gravity and multiplayer replication.
Next step is in-game validation. No later milestone was implemented.
