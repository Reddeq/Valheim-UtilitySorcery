# Reddeq's Utility Sorcery — Technical Specification v0.1

## 1. Goal

Create a Valheim mod that adds a dedicated **Utility Sorcery** system.

Version 0.1 must include:

- a new `Utility Sorcery` skill;
- an extensible ability system;
- two global gameplay hotkeys:
  - use selected ability;
  - switch selected ability;
- the first ability: `Blink`;
- the first required magical focus: `Sorcerer's Mark / Метка колдуна`;
- a separate equipment slot: `Sorcery Focus`;
- a basic ability modifier system;
- the first Blink modifier: the ability to Blink directly into the air;
- architecture prepared for future Sorcery Altar upgrades and progression.

Main architectural requirement:

> New abilities, Sorcery Focus items, and modifiers must be addable without requiring changes across many unrelated classes.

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
│   ├── UtilitySorcerySkill.cs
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
│   └── Blink/
│       ├── BlinkAbility.cs
│       ├── BlinkTargetResolver.cs
│       ├── BlinkDestinationValidator.cs
│       ├── BlinkModifierState.cs
│       └── BlinkDefinition.cs
│
├── Input/
│   └── SorceryInput.cs
│
├── Equipment/
│   ├── SorceryEquipmentService.cs
│   ├── SorceryFocusSlot.cs
│   ├── SorceryFocusValidator.cs
│   └── SorceryFocusStats.cs
│
├── Items/
│   └── SorcerersMark/
│       ├── SorcerersMarkItem.cs
│       └── SorcerersMarkDefinition.cs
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

## 4. Utility Sorcery skill

Create a custom Valheim skill.

Display name:

```text
Utility Sorcery
```

Permanent internal identifier:

```text
reddeq.utility_sorcery
```

This identifier must not be changed after the first public release.

Skill range:

```text
0–100
```

Requirements:

- registered through the proper Jötunn/Valheim custom skill system;
- displayed in Valheim's normal skill system;
- saved with the character;
- gains experience from successful Utility Sorcery ability use;
- accessed by other systems through a small `SkillService` abstraction.

Abilities must not directly depend on Jötunn `SkillManager`.

Preferred dependency direction:

```text
Ability
    ↓
SkillService
    ↓
Jötunn / Valheim skill system
```

Do not duplicate the Utility Sorcery numeric level in custom persistence if the custom skill system already persists it correctly.

---

## 5. Utility Sorcery experience

Experience is awarded only after a successful ability cast.

For Blink:

```text
successful teleport
    ↓
grant Utility Sorcery XP
```

Do not grant XP if:

- no Sorcery Focus is equipped;
- there is not enough Eitr;
- there is no valid destination;
- Blink was not executed;
- casting was interrupted or rejected;
- the player merely pressed the hotkey.

Blink XP gain must be configurable, e.g.:

```text
BlinkSkillGain
```

Do not hardcode the value inside `BlinkAbility`.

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

In v0.1 only Blink exists. `SwitchAbility` should therefore leave Blink selected, but the switching system must already support 0 / 1 / N abilities.

The selected ability must be tracked by stable ability ID rather than only by array index.

---

## 7. Ability framework

Create a minimal, extensible ability framework before implementing Blink.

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
- Sorcery Focus requirement;
- Eitr validation and later generic resource pipeline;
- cooldown handling;
- ability invocation;
- successful-cast XP handling.

It must not know Blink targeting internals.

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
Is a Sorcery Focus equipped?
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

## 9. Blink

Stable ability ID:

```text
blink
```

Display name:

```text
Blink
```

Type:

```text
short-range directional teleport
```

The player teleports toward the point/direction indicated by the crosshair.

Blink is a teleport, not a dash.

---

## 10. Blink range

Blink range scales linearly with Utility Sorcery.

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

BlinkDistance = 10 + 10 * t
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
BlinkBaseDistance = 10
BlinkMaxDistance = 20
```

---

## 11. Blink Eitr cost

Blink cost scales linearly with Utility Sorcery.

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

BlinkEitrCost = 20 - 10 * t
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
BlinkBaseEitrCost = 20
BlinkMinEitrCost = 10
```

---

## 12. Blink targeting concept

Blink must distinguish between two separate concepts:

```text
1. Can the teleport path/line reach the target?
2. Can the player physically exist at the destination?
```

Do not treat the player's full capsule as needing to move physically along the whole path.

This distinction is intentional.

---

## 13. Narrow openings

Blink must be able to pass through real narrow openings such as windows.

Example:

```text
             WALL
            |    |
PLAYER ---->| [] |--------> TARGET
            |    |
```

If a thin ray/line-of-sight passes through the actual opening, Blink may reach a valid destination beyond it, even if the player capsule would not physically fit through the opening.

Do not use a full character capsule cast through the entire Blink path.

The path and destination checks are separate:

```text
path:
thin ray / line-of-sight

destination:
player capsule clearance
```

---

## 14. Solid walls

Blink must not pass through a solid wall.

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
AllowAirBlink = false
```

Blink must end on a valid supporting surface.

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

Blink must support reaching a surface located below the aim line.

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

If the roof is within Blink range and below a valid candidate aim point, the resolver must be able to discover it through a downward probe/search.

Expected result:

```text
Blink → roof
```

This behavior is required.

---

## 17. BlinkTargetResolver

Target resolution must be separate from actual teleport execution.

Use a result concept similar to:

```text
BlinkTargetResult
```

Possible data:

```text
Success
Destination
DestinationType
FailureReason
```

The resolver must not move the player while searching.

`BlinkAbility` performs the teleport only after target resolution succeeds.

This separation should later allow:

- destination previews;
- crosshair feedback;
- debugging;
- reuse of targeting concepts.

---

## 18. Farthest valid destination

Blink should prefer the farthest valid destination in the aimed direction.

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

## 20. Actual Blink range validation

The final actual destination must be inside Blink range.

Do not validate range only along the camera ray.

Example:

```text
Max Blink = 10 m

Aim point distance = 9.8 m
surface lies below the aim point

actual Player → Destination distance = 10.4 m
```

This destination must be rejected.

Final validation must be equivalent to:

```text
Distance(PlayerOrigin, Destination)
<=
CurrentBlinkDistance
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

Blink must not place the player:

- inside a wall;
- inside the floor;
- inside another blocking object;
- under a ceiling that is too low;
- into geometry that overlaps the character capsule.

This logic belongs in something like:

```text
BlinkDestinationValidator
```

and not directly inside `BlinkAbility`.

---

## 23. Air Blink modifier

The first Blink modifier is:

```text
AllowAirBlink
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
    Blink
        AllowAirBlink
```

---

## 24. Air Blink behavior

Air Blink uses:

```text
surface-first
air-fallback
```

Opening Air Blink must not replace normal surface targeting.

Example:

```text
aim slightly above roof
    ↓
valid roof found
    ↓
Blink onto roof
```

Even when Air Blink is unlocked.

Only if no suitable surface exists:

```text
surface not found
    ↓
AllowAirBlink?
```

If false:

```text
cast fails
```

If true:

- validate an air destination;
- ensure the player capsule fits;
- Blink into the air.

This prevents Air Blink from causing the player to hover above valid roofs when a normal landing point exists.

---

## 25. Blink cooldown

The generic ability system must support cooldowns.

Blink's balance cooldown is not yet defined.

Provide a config entry such as:

```text
BlinkCooldown
```

A temporary default of:

```text
0
```

is acceptable until a separate balance decision is made.

Do not invent an arbitrary gameplay cooldown and treat it as final.

---

## 26. Sorcerer's Mark

Add the first Sorcery Focus item:

```text
Sorcerer's Mark
Метка колдуна
```

Stable prefab/internal ID should be chosen and centralized, for example:

```text
ReddeqUS_SorcerersMark
```

The Mark:

- is not a Shield;
- is not a vanilla Utility item;
- does not occupy the left hand;
- does not replace the normal Utility slot;
- equips in the separate `Sorcery Focus` slot.

---

## 27. Sorcery Focus slot

Add a separate equipment concept:

```text
Sorcery Focus
```

It exists alongside the vanilla Utility slot.

Example:

```text
Utility:
Megingjord

Sorcery Focus:
Sorcerer's Mark
```

Both must be able to remain equipped at the same time.

Do not turn Sorcerer's Mark into a vanilla Utility item merely for implementation convenience.

Do not make AzuExtendedPlayerInventory or another inventory overhaul a required dependency unless explicitly requested later.

The implementation should be encapsulated enough that future compatibility adapters can integrate another inventory UI without changing ability logic.

---

## 28. Sorcery Focus abstraction

The ability system must depend on the general concept:

```text
Sorcery Focus
```

not the specific Sorcerer's Mark prefab.

Future focus items may include:

```text
Sorcerer's Mark
Runic Focus
Necromancer's Sigil
Arcane Tome
...
```

Preferred generic check:

```text
SorceryEquipmentService.HasSorceryFocus(player)
```

Do not hardcode Blink to search for a specific item.

---

## 29. SorceryEquipmentService

Create a small service responsible for the focus equipment abstraction.

Conceptual API:

```text
HasSorceryFocus(Player)

GetSorceryFocus(Player)

EquipFocus(ItemData)

UnequipFocus()
```

Exact method names may differ.

Requirements:

- abilities do not know equipment storage internals;
- Blink does not inspect raw equipment state directly;
- `AbilityController` uses the service for the generic focus requirement.

---

## 30. Sorcery Focus requirement

All Utility Sorcery abilities require an equipped Sorcery Focus unless a future explicit gameplay rule says otherwise.

The check belongs at the generic ability-controller level.

Flow:

```text
UseAbility
    ↓
AbilityController
    ↓
HasSorceryFocus?
```

If no:

```text
cast fails
```

Then:

- do not spend Eitr;
- do not grant XP;
- do not start cooldown;
- do not invoke Blink teleport execution.

A localized failure message may be shown, e.g.:

```text
$reddequs_message_focus_required
```

---

## 31. Sorcerer's Mark Eitr bonus

Initial Sorcerer's Mark property:

```text
+20 Maximum Eitr
```

Design goal:

```text
Utility Sorcery skill 0:
Blink cost = 20
Mark bonus = 20

→ enough for exactly one Blink
```

At skill 100:

```text
Blink cost = 10
Mark bonus = 20

→ enough for two Blinks
```

The bonus is a property of the focus item.

Do not hardcode `+20` in Blink or `AbilityController`.

---

## 32. SorceryFocusStats

Use a focus stat concept such as:

```text
SorceryFocusStats
```

For Sorcerer's Mark:

```text
MaxEitrBonus = 20
```

The architecture must later allow focus items with different properties such as:

```text
+40 Max Eitr
+60 Max Eitr
Sorcery cost modifier
Cooldown modifier
other focus-specific bonuses
```

without requiring changes to Blink.

---

## 33. Equipping the Mark must not refill Eitr

This is a critical anti-exploit requirement.

Disallowed behavior:

```text
Equip Mark
→ receive 20 current Eitr

Blink
→ 0 Eitr

Unequip
Equip
→ receive 20 current Eitr again
```

Equipping Sorcerer's Mark increases only:

```text
Maximum Eitr
```

It must not directly increase current Eitr.

Example:

```text
before:
Current = 0
Max = 0

after equip:
Current = 0
Max = 20
```

Eitr should recover through Valheim's normal regeneration behavior.

---

## 34. Unequipping Sorcerer's Mark

When removing the focus:

```text
Max Eitr -= FocusEitrBonus
```

Clamp current Eitr to the new maximum.

Conceptually:

```text
CurrentEitr = min(CurrentEitr, NewMaximumEitr)
```

Never allow invalid negative or above-maximum values.

---

## 35. Selected ability after removing focus

Unequipping the Sorcery Focus must not clear the selected ability.

Example:

```text
SelectedAbility = Blink
Focus = none
```

Blink remains selected but unavailable.

After equipping a valid focus again:

```text
SelectedAbility = Blink
Focus = Sorcerer's Mark
```

Blink becomes usable automatically.

The player should not have to reselect the ability.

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
  "selectedAbility": "blink",
  "abilities": {
    "blink": {
      "allowAirBlink": false
    }
  }
}
```

Persistence must be tied to the character.

Use a version field from the beginning so future save migrations are possible.

Do not duplicate data already persisted correctly by Valheim/Jötunn.

For example, the numeric Utility Sorcery skill level should remain in the normal custom skill system.

---

## 37. Equipment persistence

The equipped Sorcery Focus must survive:

```text
logout
login
character reload
server restart where applicable
```

The actual equipped item state must be the source of truth.

Do not maintain an independent detached boolean such as:

```text
HasMark = true
```

that can drift out of sync with the inventory/equipment state.

---

## 38. Multiplayer

At minimum test:

```text
single-player
listen server / host
remote client
dedicated server
```

Blink must replicate correctly enough that other players see the player's resulting movement.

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

Blink
Blink description

Sorcerer's Mark
Sorcerer's Mark description

Sorcery Focus

Focus required message

Air Blink
Air Blink description
```

Use stable, consistently prefixed localization tokens.

---

## 40. Configuration

Minimum useful config entries:

```text
BlinkBaseDistance = 10
BlinkMaxDistance = 20

BlinkBaseEitrCost = 20
BlinkMinEitrCost = 10

BlinkCooldown

BlinkSkillGain

SorcerersMarkEitrBonus = 20

AllowAirBlinkDebug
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
multiple Sorcery Focus items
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

Do not implement Blink gameplay yet during this milestone.

### Milestone 4 — Blink basic targeting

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

### Milestone 6 — Air Blink modifier

Implement:

```text
AllowAirBlink
```

Initially test through debug/config.

Validate:

```text
surface-first
air-fallback
```

### Milestone 7 — Sorcery Focus system

Implement:

```text
SorceryEquipmentService
SorceryFocusSlot
SorceryFocusValidator
SorceryFocusStats
```

Validate a separate focus slot that does not replace vanilla Utility.

### Milestone 8 — Sorcerer's Mark

Implement the first focus item.

Stats:

```text
Sorcery Focus
+20 Max Eitr
```

Validate:

```text
equip
unequip
save
load
```

### Milestone 9 — Focus requirement

Connect the focus requirement to the generic cast pipeline.

Validate:

```text
without Mark → Blink unavailable
with Mark → Blink available
```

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
- Blink grants XP only after successful teleport.

### Input

- one global `UseAbility` action exists;
- one global `SwitchAbility` action exists;
- Blink does not read its own dedicated hotkey.

### Ability framework

- central ability registry exists;
- ability selection uses stable IDs;
- controller safely supports 0 / 1 / N abilities;
- failed casts are represented explicitly;
- generic code does not depend on Blink internals.

### Blink

- Blink is the first ability;
- range scales from 10 m to 20 m with Utility Sorcery;
- Eitr cost scales from 20 to 10;
- insufficient Eitr prevents Blink;
- failed Blink does not spend Eitr;
- Blink moves the player in the crosshair direction;
- Blink cannot pass through a solid wall;
- Blink can pass through a real narrow opening such as a window;
- Blink can land on roofs/elevated surfaces;
- Blink can find a surface below the direct aim line;
- the real final destination never exceeds current Blink range;
- Blink never places the player inside blocking geometry;
- a vertical wall is not considered valid ground;
- without Air Blink a surface is required;
- with Air Blink a valid air destination is allowed;
- valid surfaces retain priority over air destinations.

### Sorcerer's Mark

- item exists;
- item is not a Shield;
- item is not vanilla Utility;
- item uses a separate Sorcery Focus slot;
- normal Utility and Sorcery Focus can be equipped together;
- Mark grants +20 Max Eitr;
- equipping it does not refill current Eitr;
- unequipping correctly reduces Max Eitr and clamps current Eitr;
- focus equipment state persists.

### Ability requirement

- Blink cannot be used without a valid Sorcery Focus;
- failed focus requirement does not spend Eitr;
- no XP is granted;
- no cooldown starts;
- removing the focus does not clear the selected Blink;
- re-equipping the focus restores ability usability automatically.

### Multiplayer

- core systems work in single-player;
- core systems work for host;
- core systems work for remote client;
- core systems work on dedicated server;
- other players observe Blink movement correctly;
- no persistent exception/error spam is introduced.

---

## 44. Core implementation principle

When choosing between:

```text
implement Blink as quickly as possible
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
