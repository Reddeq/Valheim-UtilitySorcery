> Обновление 0.7.0: ресурс US, уровни мощности, бонус навыка и развитие Метки описаны в [переходе на Концентрацию](CONCENTRATION_MIGRATION.md). Прежние значения эйтра и бонусы навыков ниже относятся к предыдущей реализации.

> Runic Deer spawn update 01.11.2026: natural spawning now allows Meadows and Black Forest via one combined native biome mask. Existing spawn chance (5%), interval (600 s), nearby cap (2), group size (1), level, drop and gameplay rules are unchanged. One shared spawn row avoids doubling spawn attempts and independent caps on biome borders. Validate both biomes, exclusion of other biomes, config reload, world reload and remote/dedicated spawning in Valheim.

> Offensive Shift buff update 31.10.2026: only a successful rear-target teleport grants a visible native status effect (same modifier icon), lasting 3 seconds. It boosts one whole melee swing by 10 to 25 percent, linearly in Shift skill, captured before cast XP. The first melee execution consumes it even on a miss; all targets of that swing receive the native multiplier. Projectile and magical attacks neither consume nor benefit. Reapplication refreshes without stacking. Configurable duration and bonus endpoints; existing saves, costs, XP and targeting/fallback are unchanged. No new RPC; owner computes native outgoing HitData, normal target authority/PvP/resistances remain in place.

> Skill update 27.10.2026: section 4 and ABILITY_SKILLS.md replace the previous shared-skill design. All Shift formulas read Shift level; all Telekinesis formulas read Telekinesis level. Later historical singular-skill references are interpreted per ability.

> Modifier update 28.10.2026: [Telekinesis Impulse](TELEKINESIS_IMPULSE.md) adds passive physical weapon projectile enhancement (10 Eitr, 1.75x launch velocity, 1.5x direct damage, five Weightless Dust to learn). It requires awakening, learned/assigned Telekinesis and the learned/enabled modifier; it is independent of selection, Mark visibility and skill level, and awards no extra XP. The report records actual native API inspection, unsupported cases and outstanding live acceptance.

> Updated for the permanent Mark task. Sections 26–37 and milestones 7–9 replace the former item/equipment design.

> Balance update 30.10.2026: successful active and passive Defensive Shift activations award native Shift skill XP using the ordinary Shift `SkillGain` setting (default 1). Rejected activations award none. Costs, reservations and cooldowns are unchanged.

> Passive defense balance update 30.10.2026: reserve is a fixed 20 maximum Eitr. Cooldown is linear in Shift level: 20 seconds at 0, 15 at 50, 10 at 100, captured before activation XP. New settings PassiveDefensiveShiftEitrReserve and PassiveDefensiveShiftCooldownMinSkill/MaxSkill replace the previous reserve endpoints and fixed cooldown; legacy config entries are no longer consumed. Saved in-progress cooldown deadlines are preserved.

> Telekinesis balance update 30.10.2026: Quick Throw grants 1 native Telekinesis XP on successful launch (including misses), costs 20 to 10 Eitr and uses 40 to 80 reference-mass impulse velocity gain across skill 0 to 100. Launch speed limit is 80 m/s so it does not truncate the new endpoint. Ordinary Telekinesis throwing retains its 0.5 XP and existing balance. Impulse costs 10 to 5 Eitr per enhanced projectile, multiplies launch velocity by 1.5 to 1.75 and direct damage by 1.2 to 1.5, and grants 1 XP only after committed enhancement. Recall returns at 25 to 50 m/s and grants 1 XP only on successful inventory recovery. All curves are linear and read Telekinesis skill. XP uses configurable SkillGain in each modifier section. Existing per-projectile/transfer receipts prevent duplicate XP. New endpoint keys replace the old fixed EitrCost, LaunchPower, Impulse velocity/damage and ReturnSpeed keys; QuickThrow LaunchSpeedLimit replaces MaximumLaunchSpeed. Old cfg entries are ignored; character data and network packet layout are unchanged. Live multiplayer, full-inventory cancellation, repeated callbacks, reconnect and 0/50/100 acceptance remain to be checked in Valheim.

# Utility Sorcery — Technical Specification v0.1

> Quick Throw combat update 0.6.2 supersedes the steering defaults below: 50 degrees/s for 0.7 s, 35-degree cumulative applied-turn budget, mass response exponent 0.35 and close-range boost x1.25 within 6 m. Multiple enemy collider points and 0.12 s occlusion grace retain the original target without turning through obstacles. A bounded movement filter and shorter geometry-checked prediction fallbacks replace immediate lead rejection. Near-Miss defaults to an extra 0.30 m (hard cap 0.35 m), only against the original server-confirmed small target capsule (radius <=0.7 m). Native server trajectory and loaded geometry must corroborate a contact before the existing damage/receipt/item-settlement path runs. No client supplied contact coordinates or separate damage path. Resource/XP, launch balance, PvP/wards and other modifiers remain unchanged. Diagnostics are local and bounded; all gameplay values are snapshotted per lease. Existing explicit cfg values are not migrated automatically. [Report, restrictions and manual acceptance](TELEKINESIS_QUICK_THROW.md).

> Quick Throw combat update 0.6.1: independently configurable Target Assist (12 degrees, 30 m, up to 1 s prediction), Soft Homing (0.5 s, 30 degrees/s, original target only, mass-scaled physical correction), Pre-launch Lift (up to 1.2 m in 0.18 s, verified Rigidbody shape corridor), and improved object LOS. Preparing is a bounded server-authorized phase, not ordinary holding; no preparation/homing resource or XP. The server validates the target and initial cone, limits preparation displacement/time, and checks observed assisted-flight motion. Existing collisions, damage caps, item wear/PvP/ward rules and base Quick Throw balance remain authoritative. See [implementation and limitations](TELEKINESIS_QUICK_THROW.md).

> Quick Throw update: version 0.6.0 adds `ModifierIds.QuickThrow = "quickThrow"` to Telekinesis. Learn for five Weightless Dust; independent enabled state uses existing progression. With selected Telekinesis and no held object, tap on release keeps ordinary capture, while one 0.7-second hold selects the nearest visible eligible surface within 10 m and requests the existing server lease. Server-approved launch costs 20 Eitr before the native world multiplier, awards only XPPerThrow, and uses separate 50 m/s reference impulse/speed cap with the existing mass response, impacts, wear and damage limit. No ship/cart launch, no new key, no repeat while held, no holding physics/cost/XP, no extra damage multiplier. Sitting still opens trance immediately. Impulse/Recall and ordinary throwing balance are unchanged. [Implementation, protocol and outstanding acceptance](TELEKINESIS_QUICK_THROW.md).

> Recall retention update: version 0.5.8 implements the user-approved scoped world/ownership retention and native TTL item respawn described in [TELEKINESIS_RECALL.md](TELEKINESIS_RECALL.md). Speed is 50 m/s. No replacement weapon is synthesized; actual world items remain the source of truth. Runtime multiplayer/crash acceptance remains separate from managed tests.

> Recall update 28.10.2026: [Telekinesis Recall](TELEKINESIS_RECALL.md) reserves 10 maximum Eitr after Defensive Shift, costs five Weightless Dust, and returns confirmed reusable weapon ItemDrops after 0.5 seconds at 25 m/s. No cast/return Eitr debit, extra XP or return damage; selection and Mark visibility are independent. See the report for identity, inventory transfer, networking, supported paths and outstanding acceptance.

## 1. Goal

Create a Valheim mod that adds a dedicated **Utility Sorcery** system.

Version 0.1 must include:

- independent native Shift and Telekinesis skills;
- an extensible ability system;
- two global gameplay hotkeys:
  - use selected ability;
  - switch selected ability;
- the first ability: `Shift`;
- permanent awakening after the first successful use of Sorcery Dust;
- a permanent character Mark with a per-character visibility checkbox;
- a basic ability modifier system;
- the first Shift modifier: the ability to Shift directly into the air;
- architecture prepared for future Sorcery Altar upgrades and progression.

Main architectural requirement:

> New abilities, permanent Mark progression, and modifiers must be addable without requiring changes across many unrelated classes.

---

## 2. Technology

Use:

- C#
- BepInEx
- Jötunn
- Harmony only where public Valheim/Jötunn APIs are insufficient.

The mod must be designed from the start for:

- single-player;
- listen server;
- dedicated server;
- multiplayer clients.

Do not postpone multiplayer compatibility until later.

---

## 3. Project architecture

Suggested logical structure:

```text
ReddeqsUtilitySorcery/
│
├── Plugin.cs
├── Core/
│   ├── ModConstants.cs
│   ├── ModConfig.cs
│   └── ModLogger.cs
│
├── Skills/
│   ├── AbilitySkills.cs
│   └── SkillService.cs
│
├── Abilities/
│   ├── IUtilityAbility.cs
│   ├── AbilityDefinition.cs
│   ├── AbilityRegistry.cs
│   ├── AbilityController.cs
│   ├── AbilityContext.cs
│   ├── AbilityResult.cs
│   │
│   └── Shift/
│       ├── ShiftAbility.cs
│       ├── ShiftTargetResolver.cs
│       ├── ShiftDestinationValidator.cs
│       ├── ShiftModifierState.cs
│       └── ShiftDefinition.cs
│
├── Input/
│   └── SorceryInput.cs
│
├── Equipment/
│   ├── SorceryEquipmentService.cs
│   ├── SorcerersMarkVisualController.cs
│   ├── SorcerersMarkVisualAssets.cs
│   └── SorcerersMarkVisual.cs
│
├── Items/
│   └── SorcerersMark/
│       ├── SorceryDust.cs
│       └── EarlyProgressionItems.cs
│
├── Progression/
│   ├── PlayerSorceryData.cs
│   └── SorceryPersistence.cs
│
├── Networking/
│   ├── SorceryRPC.cs
│   └── NetworkValidation.cs
│
└── Localization/
    └── LocalizationLoader.cs
```

Do not create unnecessary empty classes in advance. Introduce structure only as required, while preserving the separation of responsibilities described here.

---

## 4. Native ability skills

Each independent Utility Sorcery ability has its own native Valheim skill unless explicitly specified otherwise.

- Shift: reddeq.utilitysorcery.skill.shift.
- Telekinesis: reddeq.utilitysorcery.skill.telekinesis.
- Register through Jotunn SkillManager with separate SkillTypes, native 0–100 levels, progression curve, saving, death loss and XP modifiers.
- The old common skill is not registered, including as a hidden compatibility skill. No migration from test-character XP; do not automatically edit/delete saves.
- AbilitySkills is the registration catalog; SkillService requires an explicit ability ID for level, progress and XP operations. Unknown IDs fail safely.
- AbilityContext captures the executed definition's ability ID. Sustained sessions and passive effects use their own ability ID independently of selection.
- Never duplicate native levels or XP in PlayerSorceryData.
- Preserve current balance/XP values, permanent Mark and trance. No hide-for-XP feature in this task.

See [skill design, every level consumer, XP routing and validation](ABILITY_SKILLS.md).
---

## 5. Utility Sorcery experience

Experience is awarded only after a successful ability cast.

For Shift:

```text
successful teleport
    ↓
grant Utility Sorcery XP
```

Do not grant XP if:

- the character has not completed first awakening;
- there is not enough Eitr;
- there is no valid destination;
- Shift was not executed;
- casting was interrupted or rejected;
- the player merely pressed the hotkey.

Shift XP gain must be configurable, e.g.:

```text
SkillGain
```

Do not hardcode the value inside `ShiftAbility`.

---

## 6. Global inputs

The entire mod uses only two primary gameplay actions:

```text
UseAbility
SwitchAbility
```

They must be configurable through the appropriate Jötunn/BepInEx input system.

Do not create one gameplay hotkey per ability.

Architecture:

```text
Input
    ↓
AbilityController
    ↓
SelectedAbility
```

### UseAbility

Casts the currently selected ability.

### SwitchAbility

Cycles through abilities currently available to the player.

In v0.1 only Shift exists. `SwitchAbility` should therefore leave Shift selected, but the switching system must already support 0 / 1 / N abilities.

The selected ability must be tracked by stable ability ID rather than only by array index.

---

## 7. Ability framework

Create a minimal, extensible ability framework before implementing Shift.

Logical components:

- `IUtilityAbility`
- `AbilityDefinition`
- `AbilityContext`
- `AbilityResult`
- `AbilityRegistry`
- `AbilityController`

The exact class names may vary if a cleaner design is found, but responsibilities must remain separated.

Do not over-engineer.

### IUtilityAbility

A concrete ability should be able to:

- expose its stable ID/definition;
- validate whether it can cast;
- perform the cast.

Prefer a clear separation between:

```text
CanCast / validation
```

and:

```text
Cast / execution
```

Do not use exceptions for expected cast failures.

### AbilityDefinition

Initially contains only metadata that is actually needed, such as:

```text
Id
NameToken
DescriptionToken
```

The architecture must allow later addition of:

```text
Cooldown
ResourceCost
RequiredSkill
RequiredSkillLevel
Icon
TargetingMode
```

without forcing a redesign.

Do not add unused speculative fields simply because they may exist later.

### AbilityContext

Carries the runtime data needed by the ability, such as:

- `Player`;
- targeting context if required;
- access to narrow shared services.

Do not turn it into a global service locator.

### AbilityResult

Ability execution/validation must return an explicit result that can distinguish success from failure.

Future generic cast rules depend on this distinction:

```text
successful cast
    ↓
spend Eitr
start cooldown
grant XP
```

Eitr, cooldown, and XP must not trigger merely because the player pressed the button.

### AbilityRegistry

Central ability registry.

Requirements:

- stable unique ability IDs;
- lookup by ID;
- enumeration;
- duplicate-ID protection;
- deterministic switching order.

The registry must not depend on input or UI.

### AbilityController

Runtime controller for the local player.

Responsibilities:

- selected ability;
- `UseAbility`;
- `SwitchAbility`;
- generic cast requirements;
- Permanent awakening requirement;
- Eitr validation and later generic resource pipeline;
- cooldown handling;
- ability invocation;
- successful-cast XP handling.

It must not know Shift targeting internals.

It must not run local input/gameplay logic for remote players.

It must handle player lifecycle safely and avoid stale `Player` references.

---

## 8. Generic cast pipeline

Ability use should follow this general flow:

```text
UseAbility
    ↓
Is an ability selected?
    ↓
Has the character completed first awakening?
    ↓
Are generic requirements satisfied?
    ↓
Is there enough Eitr?
    ↓
Can the ability resolve a valid cast/target?
    ↓
Spend Eitr
    ↓
Execute ability
    ↓
Start cooldown
    ↓
Grant Utility Sorcery XP
```

If the cast cannot be completed:

- do not spend Eitr;
- do not grant XP;
- do not start cooldown.

---

## 9. Shift

Stable ability ID:

```text
shift
```

Display name:

```text
Shift
```

Type:

```text
short-range directional teleport
```

The player teleports toward the point/direction indicated by the crosshair.

Shift is a teleport, not a dash.

---

## 10. Shift range

Shift range scales linearly with Utility Sorcery.

At skill 0:

```text
10 m
```

At skill 100:

```text
20 m
```

Formula:

```text
t = SkillLevel / 100

ShiftDistance = 10 + 10 * t
```

Examples:

```text
Skill 0   → 10 m
Skill 25  → 12.5 m
Skill 50  → 15 m
Skill 75  → 17.5 m
Skill 100 → 20 m
```

Configurable endpoints:

```text
BaseDistance = 10
MaxDistance = 20
```

---

## 11. Shift Eitr cost

Shift cost scales linearly with Utility Sorcery.

At skill 0:

```text
20 Eitr
```

At skill 100:

```text
10 Eitr
```

Formula:

```text
t = SkillLevel / 100

ShiftEitrCost = 20 - 10 * t
```

Examples:

```text
Skill 0   → 20
Skill 25  → 17.5
Skill 50  → 15
Skill 75  → 12.5
Skill 100 → 10
```

Use floating-point values internally unless the game API requires otherwise.

Configurable endpoints:

```text
BaseEitrCost = 20
MinEitrCost = 10
```

---

## 12. Shift targeting concept

Shift must distinguish between two separate concepts:

```text
1. Can the teleport path/line reach the target?
2. Can the player physically exist at the destination?
```

Do not treat the player's full capsule as needing to move physically along the whole path.

This distinction is intentional.

---

## 13. Narrow openings

Shift must be able to pass through real narrow openings such as windows.

Example:

```text
             WALL
            |    |
PLAYER ---->| [] |--------> TARGET
            |    |
```

If a thin ray/line-of-sight passes through the actual opening, Shift may reach a valid destination beyond it, even if the player capsule would not physically fit through the opening.

Do not use a full character capsule cast through the entire Shift path.

The path and destination checks are separate:

```text
path:
thin ray / line-of-sight

destination:
player capsule clearance
```

---

## 14. Solid walls

Shift must not pass through a solid wall.

Example:

```text
PLAYER ----------> | WALL | ----------> TARGET
```

If the teleport ray is blocked by wall geometry, the target behind it is inaccessible.

However, the resolver may choose a valid point before the wall.

Example:

```text
PLAYER -------> X | WALL |
                 ↑
               floor
```

---

## 15. Default surface requirement

By default:

```text
airShift = false
```

Shift must end on a valid supporting surface.

Potentially valid surfaces include:

- terrain;
- rocks;
- floors;
- roofs;
- appropriate static building geometry.

Do not use normal dynamic entities as support surfaces, including:

- players;
- creatures;
- dropped items;
- projectiles;
- VFX;
- transient gameplay entities.

---

## 16. Roofs and elevated surfaces

Shift must support reaching a surface located below the aim line.

Example:

```text
                   CROSSHAIR
                       X
                      /
                     /
             _______/_____
            /      ROOF   /
           /_____________/

PLAYER
```

The player aims slightly above the roof.

The direct camera ray may not hit the roof.

If the roof is within Shift range and below a valid candidate aim point, the resolver must be able to discover it through a downward probe/search.

Expected result:

```text
Shift → roof
```

This behavior is required.

---

## 17. ShiftTargetResolver

Target resolution must be separate from actual teleport execution.

Use a result concept similar to:

```text
ShiftTargetResult
```

Possible data:

```text
Success
Destination
DestinationType
FailureReason
```

The resolver must not move the player while searching.

`ShiftAbility` performs the teleport only after target resolution succeeds.

This separation should later allow:

- destination previews;
- crosshair feedback;
- debugging;
- reuse of targeting concepts.

---

## 18. Farthest valid destination

Shift should prefer the farthest valid destination in the aimed direction.

Conceptually:

```text
maximum distance
    ↓
validate candidate
    ↓
invalid → search closer
```

Search preference:

```text
far → near
```

The implementation does not have to be a naïve fixed-step loop if a more correct or efficient solution is available.

Physics queries should occur on cast, not continuously every frame unless a later targeting-preview feature explicitly requires it.

---

## 19. Downward surface probe

For a candidate aim point:

```text
CameraOrigin + CameraForward * distance
```

the resolver must be able to search downward for a valid supporting surface.

Example:

```text
AimPoint
   X
   |
   |
   ↓
======== roof
```

The found surface must then be validated.

---

## 20. Actual Shift range validation

The final actual destination must be inside Shift range.

Do not validate range only along the camera ray.

Example:

```text
Max Shift = 10 m

Aim point distance = 9.8 m
surface lies below the aim point

actual Player → Destination distance = 10.4 m
```

This destination must be rejected.

Final validation must be equivalent to:

```text
Distance(PlayerOrigin, Destination)
<=
CurrentShiftDistance
```

---

## 21. Surface slope

A wall must not count as ground.

Example:

```text
PLAYER → | WALL
           ↑
       invalid support
```

Validate the surface normal/slope.

The allowed slope threshold should be isolated in the destination validator/configuration rather than buried as an unexplained magic number.

---

## 22. Destination clearance

After identifying a destination, validate that the player's body can fit there.

Use an appropriate capsule/overlap test such as:

```text
CheckCapsule
OverlapCapsule
```

or an equivalent Valheim/Unity-safe implementation.

Shift must not place the player:

- inside a wall;
- inside the floor;
- inside another blocking object;
- under a ceiling that is too low;
- into geometry that overlaps the character capsule.

This logic belongs in something like:

```text
ShiftDestinationValidator
```

and not directly inside `ShiftAbility`.

---

## 23. Air Shift modifier

The first Shift modifier is:

```text
airShift
```

Default:

```text
false
```

After the future Sorcery Altar upgrade:

```text
true
```

The altar itself does not need to be implemented as part of the current core scope.

Until the altar exists, the modifier may be enabled for testing through:

- a debug command;
- or a debug/config option.

The modifier state belongs to player progression data.

Conceptually:

```text
PlayerSorceryData
    Shift
        airShift
```

---

## 24. Air Shift behavior

With learned and enabled Air Shift, holding the native Sneak action while casting selects
the [vertical mode](VERTICAL_AIR_SHIFT.md) before Offensive Shift: straight up by
`3 + 0.12 × AirShiftPower` metres, with a full capsule path sweep, no required support,
and unchanged ordinary Shift cost/cooldown/XP. Ceiling clearance may shorten the ascent;
less than 1 metre cancels it. Existing fall apex and velocity are preserved, with no landing protection.
The surface-first behavior below applies when Sneak is not held.

Air Shift uses:

```text
surface-first
air-fallback
```

Opening Air Shift must not replace normal surface targeting.

Example:

```text
aim slightly above roof
    ↓
valid roof found
    ↓
Shift onto roof
```

Even when Air Shift is unlocked.

Only if no suitable surface exists:

```text
surface not found
    ↓
airShift?
```

If false:

```text
cast fails
```

If true:

- validate an air destination;
- ensure the player capsule fits;
- Shift into the air.

This prevents Air Shift from causing the player to hover above valid roofs when a normal landing point exists.

---

## 25. Shift cooldown

The generic ability system must support cooldowns.

Shift's balance cooldown is not yet defined.

Provide a config entry such as:

```text
Cooldown
```

A temporary default of:

```text
0
```

is acceptable until a separate balance decision is made.

Do not invent an arbitrary gameplay cooldown and treat it as final.

---

## 26–35. Permanent Sorcerer's Mark

Sorcery Dust (`ReddeqUS_SorceryDust`) is crafted at a level-1 workbench from exactly
one Greydwarf Shaman trophy (`TrophyGreydwarfShaman`), producing one item.
Its icon is a mound of white powder on parchment; its world model uses the native
BarleyFlour cloth sack. Description: «Лучше не злоупотреблять.» / “Best not to overdo it.”
No compatibility alias or migration for the replaced consumable is required.


The first successful use of Sorcery Dust sets FirstAwakeningCompleted, unlocks trance
and the first ability slot, and grants the permanent Mark. It does not learn Shift.
Debug trance access and administrative slot/ability operations do not grant awakening.

There is no inventory Mark, equipment slot, Focus stat/registry or AzuEPI integration.
Normal ability use requires permanent awakening plus all existing learned/assigned,
owner, resource, cooldown, state and targeting checks.

The configured Mark bonus defaults to +20 maximum Eitr. Add it once to native food
and other bonuses, then apply the existing passive reservation. Recalculations must
only clamp current Eitr; never refill it. Death, respawn and character reload retain
awakening. Visibility never changes access, bonus, reservation or passive mechanics.

MarkVisible is per-character progression data, default true when absent.
Its trance checkbox immediately hides/shows only the existing rune, its glow,
surface reactions and orbital indicators. Preserve the current artwork, attachment,
ability palette and animations. Ability VFX/SFX remain independent of this setting.

Publish owner-derived awakened/visible state and selected visual in ZDO, only on
changes. Remote characters use replicated state and fail closed until awakening is
known. Orbit/Mark motion stays local. Headless servers create no graphics objects.

See [permanent Mark implementation and validation](PERMANENT_MARK.md).

---

## 36. Player progression persistence

Create a versioned player-specific Utility Sorcery persistence model.

Conceptually:

```text
PlayerSorceryData
```

Minimum shape:

```json
{
  "version": 1,
  "selectedAbility": "shift",
  "abilities": {
    "shift": {
      "airShiftEnabled": false
    }
  }
}
```

Persistence must be tied to the character.

Use a version field from the beginning so future save migrations are possible.

Do not duplicate data already persisted correctly by Valheim/Jötunn.

For example, the numeric Utility Sorcery skill level should remain in the normal custom skill system.

---

## 37. Mark persistence

Permanent ownership uses the existing FirstAwakeningCompleted flag. MarkVisible is
saved in the same versioned progression. No inventory/equipped-state persistence is
needed. Do not automatically delete existing user characters or worlds.

---

## 38. Multiplayer

At minimum test:

```text
single-player
listen server / host
remote client
dedicated server
```

Shift must replicate correctly enough that other players see the player's resulting movement.

Do not create RPCs without an actual synchronization requirement.

However, architecture must leave room for later server validation of:

```text
ability unlocks
altar upgrades
resource consumption
progression
```

Consider ownership and authority explicitly when networking becomes necessary.

Do not assume `Player.m_localPlayer` exists on dedicated server processes.

Do not execute local input logic for remote player representations.

---

## 39. Localization

Do not hardcode final player-facing text inside gameplay logic.

Initial supported languages:

```text
English
Russian
```

Minimum localization coverage:

```text
Utility Sorcery
Utility Sorcery description

Shift
Shift description

Sorcerer's Mark
Sorcerer's Mark description

Permanent Mark visibility

Awakening state

Air Shift
Air Shift description
```

Use stable, consistently prefixed localization tokens.

---

## 40. Configuration

Minimum useful config entries:

```text
BaseDistance = 10
MaxDistance = 20

BaseEitrCost = 20
MinEitrCost = 10

Cooldown

SkillGain

SorcerersMarkEitrBonus = 20

```

Do not scatter balance magic numbers throughout gameplay code.

Do not expose every internal implementation constant as a config option.

---

## 41. Features intentionally out of scope for the first core implementation

Do not implement yet unless explicitly requested:

```text
full Sorcery Altar
full altar UI
ability skill tree
multiple abilities
multiple permanent Mark progression
complex custom VFX
complex custom animation systems
separate magical currency
final balance
PvP balance
```

The architecture must still make these future additions possible without rewriting the foundation.

---

## 42. Implementation order

### Milestone 1 — Plugin skeleton

Implement:

```text
BepInEx plugin
Jötunn dependency
config
logging
localization
```

Success criteria:

```text
game starts
mod loads
no registration errors
```

### Milestone 2 — Utility Sorcery skill

Implement:

```text
Utility Sorcery custom skill
SkillService
```

Validate:

```text
skill registers
range 0–100
level persists
XP can be raised
```

### Milestone 3 — Ability framework

Implement:

```text
IUtilityAbility
AbilityDefinition
AbilityRegistry
AbilityController
AbilityContext
AbilityResult
UseAbility input
SwitchAbility input
```

Validate:

```text
input
→ selected ability
→ ability invocation path
```

Do not implement Shift gameplay yet during this milestone.

### Milestone 4 — Shift basic targeting

Implement:

```text
distance scaling
Eitr scaling
ray/line targeting
surface search
destination validation
```

Initially without custom VFX.

### Milestone 5 — Surface logic

Validate:

```text
terrain
floors
roofs
rocks
slopes
solid-wall blocking
window traversal
roof detection via downward probe
```

### Milestone 6 — Air Shift modifier

Implement:

```text
airShift
```

Initially test through debug/config.

Validate:

```text
surface-first
air-fallback
```

### Milestones 7–9 — Permanent awakening and Mark

Implement permanent awakening, maximum-Eitr bonus, the existing character rune and
the per-character trance visibility checkbox. Validate casting without equipment,
hidden ability VFX/SFX, native resource clamping and passive reservation.

### Milestone 10 — Multiplayer validation

Validate:

```text
single-player
listen server
remote client
dedicated server
```

---

## 43. Definition of Done

### Utility Sorcery

- custom skill exists;
- range is 0–100;
- skill level persists;
- Shift grants XP only after successful teleport.

### Input

- one global `UseAbility` action exists;
- one global `SwitchAbility` action exists;
- Shift does not read its own dedicated hotkey.

### Ability framework

- central ability registry exists;
- ability selection uses stable IDs;
- controller safely supports 0 / 1 / N abilities;
- failed casts are represented explicitly;
- generic code does not depend on Shift internals.

### Shift

- Shift is the first ability;
- range scales from 10 m to 20 m with Utility Sorcery;
- Eitr cost scales from 20 to 10;
- insufficient Eitr prevents Shift;
- failed Shift does not spend Eitr;
- Shift moves the player in the crosshair direction;
- Shift cannot pass through a solid wall;
- Shift can pass through a real narrow opening such as a window;
- Shift can land on roofs/elevated surfaces;
- Shift can find a surface below the direct aim line;
- the real final destination never exceeds current Shift range;
- Shift never places the player inside blocking geometry;
- a vertical wall is not considered valid ground;
- without Air Shift a surface is required;
- with Air Shift a valid air destination is allowed;
- valid surfaces retain priority over air destinations.

### Sorcerer's Mark and ability requirement

- First successful use of Sorcery Dust permanently awakens the character.
- No inventory item, equipment slot or item-replacement XP cost exists.
- Awakened characters receive the configured max-Eitr bonus without refill.
- Visibility is per character and independent of stats, access and ability VFX/SFX.
- Unawakened normal gameplay cannot cast; learned and assigned checks remain.
- Mark and passive orbs restore correctly after hide/show, death and reload.

### Multiplayer

- core systems work in single-player;
- core systems work for host;
- core systems work for remote client;
- core systems work on dedicated server;
- other players observe Shift movement correctly;
- no persistent exception/error spam is introduced.

---

## 44. Core implementation principle

When choosing between:

```text
implement Shift as quickly as possible
```

and:

```text
make the current system slightly more generic
so that the next known ability can be added cleanly
```

prefer the second option where the abstraction is already justified by known requirements.

At the same time, avoid speculative architecture.

The project should satisfy both principles:

```text
adding the next ability should be straightforward
```

and:

```text
the mod must not become an abstract framework
for features that do not exist yet
```

Build the smallest clean system that satisfies the current gameplay requirements while keeping the agreed future extensions possible.


## Trembling Dust learning material

`ReddeqUS_TremblingDust` / «Дрожащая пыль» / Trembling Dust is crafted at a level-1
workbench from exactly one Runic Antler and one Sorcery Dust, producing one portion. No hide ingredient is required.
Its icon is the Sorcery Dust parchment icon with luminous purple powder in the Shift
primary color (#A475FF). Its world model is the same native BarleyFlour cloth sack.
RU description: «Так и норовит ускользнуть сквозь пальцы.»
EN description: “Always trying to slip through your fingers.”
The existing Shift, Air Shift and defensive/offensive Shift learning rules consume this
material with unchanged costs. It is not a consumable awakening item. Stack 50 and
weight 1 are retained. No old item ID aliases or save migrations are required.
Both learning dusts are always crafted at the workbench.


## Weightless Dust learning material

`ReddeqUS_WeightlessDust` / «Невесомая пыль» / Weightless Dust is crafted at a level-1
workbench from exactly one Runic Claw and one Sorcery Dust, producing one portion. Its world model is the
native BarleyFlour cloth sack, shared in appearance with the other dusts. The icon
is the Sorcery Dust parchment icon with luminous powder in Telekinesis primary color
#55CFFF. RU description: «Не использовать на ветру.» EN: “Do not use in the wind.”
Telekinesis and its Impulse, Recall and Quick Throw modifiers consume this new material
with unchanged learning costs. It remains Material, stack 50 and weight 1. No aliases or
save migration are required. The former configurable material crafting station is removed:
both learning dusts use the level-1 workbench explicitly.


## Trembling Neck Tail food

`ReddeqUS_TremblingNeckTail` / «Дрожащий хвост никса» / Trembling Neck Tail uses the
native NeckTailGrilled world model and inventory sprite with violet Shift glow.
A level-1 cauldron consumes four NeckTailGrilled and one TremblingDust to produce
four items. RU description: «Так и норовит выбраться наружу.» EN: “Always trying to
wriggle its way out.” Food defaults match NeckTailGrilled with added Eitr: health 25,
stamina 8, Eitr 25 and duration 1200 seconds; native regeneration 2 HP/10s, weight 0.5 and stack 20.
The four Food configuration keys are named TremblingNeckTailHealth/Stamina/Eitr/Duration.
Other native food behaviour is retained. No previous item aliases or save migration are required.
