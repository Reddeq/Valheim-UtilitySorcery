# AGENTS.md

## Project

Project name:

`Reddeq's Utility Sorcery`

This is a Valheim mod that adds a new magic system centered around the custom skill:

`Utility Sorcery`

The mod will eventually contain:

- Utility Sorcery skill;
- multiple utility-focused magical abilities;
- ability selection and casting;
- ability modifiers and progression;
- Sorcery Focus equipment;
- Sorcerer's Mark and future focus items;
- custom UI;
- Sorcery Altar;
- multiplayer-compatible gameplay systems.

Current development is incremental.

Do not implement future features unless they are explicitly included in the current task.

---

# Technology

Primary stack:

- C#
- Valheim
- BepInEx
- Jötunn

Use Harmony only when the required behavior cannot reasonably be implemented through:

- vanilla APIs;
- Jötunn APIs;
- public methods/events;
- normal Unity components.

Do not add third-party dependencies without explicit approval.

Do not make mods such as AzuExtendedPlayerInventory mandatory dependencies unless explicitly requested.

---

# General development philosophy

Prefer:

- simple architecture;
- explicit responsibilities;
- small focused classes;
- stable APIs between internal systems;
- reusable systems where reuse is already clearly required;
- composition over large static utility classes.

Avoid:

- premature abstraction;
- speculative frameworks;
- unnecessary interfaces;
- empty placeholder classes;
- huge manager classes;
- duplicated gameplay logic;
- magic strings scattered throughout the project.

Do not build systems for hypothetical future features unless the current architecture clearly needs an extension point for them.

The project should remain understandable without needing to trace logic through many layers of indirection.

---

# Scope discipline

Only implement the requested milestone or task.

Do not continue into the next feature merely because the current feature is complete.

Examples:

If asked to implement the ability framework:

Do not implement Shift gameplay automatically.

If asked to implement Shift:

Do not automatically implement the Sorcery Altar.

If asked to implement Sorcerer's Mark:

Do not automatically create additional Sorcery Focus items.

Future compatibility should influence architecture, but should not cause unrequested functionality to be implemented.

---

# Source of truth

When requirements conflict, use this priority:

1. The user's current task/prompt.
2. `docs/SPEC.md`.
3. This `AGENTS.md`.
4. Existing code conventions.
5. Your own implementation preference.

Do not silently change gameplay requirements.

If existing code conflicts with the specification, preserve data compatibility where possible and explain the conflict in the final report.

---

# API verification

Do not invent Valheim, BepInEx, Jötunn, Unity, or modding APIs from memory.

When uncertain about:

- class names;
- method signatures;
- lifecycle;
- Jötunn managers;
- custom skill APIs;
- input APIs;
- prefab registration;
- networking;
- ZDO behavior;
- Player APIs;
- inventory/equipment behavior;

verify against:

- the actual referenced assemblies;
- installed dependency source;
- current official documentation;
- source repositories where appropriate.

Prefer real API inspection over guessing.

If an API is unavailable locally and cannot be verified, clearly state the uncertainty.

Do not create fake production wrappers around nonexistent APIs just to make code look complete.

---

# Build integrity

After meaningful code changes:

1. Build the project.
2. Fix compilation errors caused by the changes.
3. Review new warnings.
4. Do not suppress warnings merely to make output clean unless suppression is justified.
5. Do not create fake Valheim/Jötunn stubs solely to produce a successful build.

If the build cannot run because external game assemblies are unavailable, report that clearly.

Never claim that the project compiles unless a real build succeeded.

---

# Repository hygiene

Before editing:

- inspect the repository;
- inspect the `.csproj`;
- inspect existing namespaces;
- inspect dependency versions;
- inspect existing conventions.

Do not reorganize unrelated code without a clear reason.

Do not rename public/stable identifiers casually.

Do not modify generated files unless required.

Do not commit:

- game assemblies;
- BepInEx binaries;
- Jötunn binaries;
- Valheim binaries;
- local paths;
- machine-specific configuration;
- secrets;
- build output.

Respect the existing `.gitignore`.

---

# Namespaces

Use a consistent namespace rooted in something equivalent to:

`ReddeqsUtilitySorcery`

Suggested examples:

`ReddeqsUtilitySorcery.Core`

`ReddeqsUtilitySorcery.Skills`

`ReddeqsUtilitySorcery.Abilities`

`ReddeqsUtilitySorcery.Abilities.Shift`

`ReddeqsUtilitySorcery.Equipment`

`ReddeqsUtilitySorcery.Items`

`ReddeqsUtilitySorcery.Progression`

Do not create deeply nested namespaces without benefit.

---

# Plugin.cs

`Plugin.cs` is the composition root.

It may:

- initialize systems;
- register services;
- register game content;
- bind configuration;
- bind inputs;
- initialize localization;
- log startup state.

It should not contain:

- Shift targeting logic;
- progression calculations;
- equipment mechanics;
- large Harmony patches;
- UI implementation;
- large amounts of gameplay code.

Keep it small.

---

# Stable identifiers

Treat gameplay identifiers as persistent API.

Centralize stable IDs.

Examples include:

- plugin GUID;
- skill IDs;
- ability IDs;
- prefab names;
- localization tokens;
- persistent save keys;
- RPC names;
- custom data keys.

Do not duplicate literal IDs across many files.

Once released publicly, do not change persistent identifiers without an explicit migration strategy.

---

# Utility Sorcery skill

Permanent skill identifier:

`reddeq.utilitysorcery.skill.utility_sorcery`

Do not change this identifier.

Utility Sorcery uses the proper Valheim/Jötunn custom skill system.

Do not maintain a separate duplicate numeric level if the native custom skill system already stores it.

Gameplay systems should access the skill through a small abstraction such as:

`SkillService`

Abilities should not directly depend on Jötunn `SkillManager`.

Preferred dependency direction:

`Ability -> SkillService -> Valheim/Jötunn`

---

# Ability architecture

Abilities are selected and invoked through a shared ability system.

Expected high-level flow:

`Input -> AbilityController -> Selected Ability -> Ability implementation`

Individual abilities must not read gameplay hotkeys directly.

Do not create one keybind per ability.

The mod has two global gameplay actions:

- `UseAbility`
- `SwitchAbility`

The ability system must support:

- zero abilities;
- one ability;
- multiple abilities;
- deterministic switching;
- stable ability IDs.

---

# Ability responsibilities

A concrete ability should own its ability-specific behavior.

For example Shift may own:

- target resolution;
- destination validation;
- teleport execution;
- Shift-specific modifiers.

A concrete ability should not own:

- global input handling;
- ability selection;
- generic equipment lookup;
- generic resource pipeline;
- global UI state.

---

# Ability validation and execution

Prefer separating:

- validation / target resolution;
- execution.

Failed casts should be represented by explicit results, not routine exceptions.

The generic casting pipeline must be able to distinguish success from failure.

Resources, XP, cooldowns, and other success effects must only be applied after an actual successful cast unless a specific ability explicitly requires another behavior.

Do not spend Eitr merely because the player pressed the button.

---

# Shift

Stable ability ID:

`shift`

Shift is a teleport, not a dash.

Do not treat the player's physical capsule as needing to travel along the entire path.

Shift targeting must distinguish:

1. line/path visibility for the teleport;
2. destination validity for the player.

This distinction is intentional and must be preserved.

Shift must therefore be capable of travelling through narrow real openings such as windows if:

- the ray/path is unobstructed;
- the destination itself is valid.

Do not replace this behavior with a full-player capsule cast through the entire path.

---

# Shift destination

Shift target resolution should be separate from actual teleport execution.

Prefer a result object conceptually similar to:

`ShiftTargetResult`

with data such as:

- success;
- destination;
- destination type;
- failure reason.

Target resolution must not teleport the player while searching for a destination.

This separation will later support:

- target previews;
- crosshair feedback;
- AI/debug inspection;
- additional targeting UI.

---

# Shift progression

Shift distance scales linearly with Utility Sorcery:

Skill 0:

`10 m`

Skill 100:

`20 m`

Formula:

`distance = 10 + 10 * (skill / 100)`

Shift Eitr cost scales linearly:

Skill 0:

`20 Eitr`

Skill 100:

`10 Eitr`

Formula:

`cost = 20 - 10 * (skill / 100)`

Keep internal calculations as floating-point values unless the game API requires another representation.

Balance values should be configurable rather than duplicated as constants inside gameplay methods.

---

# Shift surface behavior

Without the Air Shift modifier, Shift requires a valid surface.

Valid targets may include:

- terrain;
- rocks;
- floors;
- roofs;
- appropriate static building geometry.

Invalid support targets include ordinary dynamic entities such as:

- players;
- creatures;
- dropped items;
- projectiles;
- VFX.

A wall must not be interpreted as valid ground.

Validate surface slope/normal.

Shift should be capable of selecting a roof or elevated surface even when the aim ray passes slightly above it.

Use an appropriate downward surface search/probe from candidate aim positions.

The final actual destination distance must not exceed Shift range.

Do not validate range only along the camera ray.

---

# Air Shift modifier

The first Shift modifier is:

`airShift`

Default:

`false`

When enabled:

- still prefer a valid surface;
- use an air destination only as fallback when no suitable surface is found.

Behavior:

`surface-first -> air-fallback`

Do not make Air Shift cause the player to hover above valid roofs simply because the crosshair is above the roof.

Modifier state belongs to player progression data, not to hardcoded Shift configuration.

Until the altar exists, a debug/config mechanism may be used for testing.

---

# Sorcery Focus

Utility Sorcery abilities require a valid equipped `Sorcery Focus`.

This requirement is generic.

Do not hardcode every ability to check specifically for `Sorcerer's Mark`.

Preferred flow:

`AbilityController -> SorceryEquipmentService -> HasSorceryFocus`

This allows future focus items to work without modifying Shift.

---

# Sorcery Focus equipment slot

`Sorcery Focus` is a custom equipment concept.

It is separate from vanilla:

- Utility;
- shield;
- left hand;
- weapon slots.

A player must be able to equip simultaneously:

- a normal Utility item;
- a Sorcery Focus.

Do not convert Sorcerer's Mark into a vanilla Utility item merely for convenience.

Do not make it a shield.

The implementation should be encapsulated so that future compatibility integrations can replace or adapt the slot UI/storage without requiring changes to ability logic.

---

# Sorcerer's Mark

Sorcerer's Mark is the first Sorcery Focus.

It is mandatory for Utility Sorcery abilities unless future gameplay rules explicitly change that.

Initial property:

`+20 maximum Eitr`

This bonus belongs to the focus item's stats.

Do not hardcode "+20" inside AbilityController or Shift.

The architecture should allow future focus items to define different properties.

---

# Eitr equipment behavior

Equipping Sorcerer's Mark increases maximum Eitr.

It must NOT refill current Eitr merely because the item was equipped.

Example:

Before:

`Current Eitr = 0`
`Max Eitr = 0`

After equipping Mark:

`Current Eitr = 0`
`Max Eitr = 20`

This is required to prevent equip/unequip resource exploits.

When a focus is removed:

- reduce maximum Eitr;
- clamp current Eitr to the new maximum;
- never create negative or invalid Eitr values.

---

# Focus removal

Removing Sorcery Focus disables ability use but does not clear the selected ability.

Example:

`Selected ability = Shift`
`Focus = none`

Shift remains selected but unavailable.

After equipping a valid focus again, the selected ability becomes usable automatically.

---

# Player progression

Player-specific Utility Sorcery data must support versioning.

Conceptually:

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

Do not duplicate data already correctly persisted by Valheim/Jötunn.

For example:

Utility Sorcery numeric skill level should remain in the game skill system rather than being separately copied into mod JSON unless there is a demonstrated need.

Persistent custom data requires a version field for future migrations.

---

# Equipment persistence

The equipped Sorcery Focus must survive:

- logout/login;
- character reload;
- server restart where applicable.

The source of truth should be the actual equipped item state.

Do not rely on a detached boolean such as:

`HasMark = true`

that may become inconsistent with inventory state.

---

# Multiplayer-first rule

Every gameplay system must be considered in the context of:

- single-player;
- listen server;
- remote client;
- dedicated server.

Do not assume `Player.m_localPlayer` exists on every process.

Do not execute local input logic for remote players.

Avoid adding RPCs until there is an actual synchronization requirement.

Do not build a speculative universal networking framework.

When an action becomes network-sensitive, identify:

- ownership;
- authority;
- replication;
- validation;
- what other clients need to observe.

Abilities must not create obvious desynchronization between:

- local character state;
- ZDO state;
- remote player representation.

---

# Harmony

Before adding a Harmony patch, verify that the same result cannot be achieved with:

- Jötunn hook;
- event;
- component;
- public API;
- existing game callback.

Harmony patches must:

- target the narrowest reasonable method;
- avoid broad behavioral changes;
- contain comments explaining why the patch is necessary;
- avoid unnecessary allocations in frequently called methods.

Do not patch `Update`-style methods if a cleaner lifecycle hook exists.

---

# Performance

Avoid unnecessary work in frame loops.

Especially avoid:

- repeated scene-wide searches;
- repeated prefab lookup;
- allocations every frame;
- physics queries every frame when only needed on cast;
- reflection inside gameplay loops.

Shift physics queries should occur when resolving a Shift cast, not continuously unless future visual targeting explicitly requires continuous preview.

Cache stable references when safe.

Do not cache references whose Unity lifecycle can invalidate them without handling invalidation.

---

# Local player lifecycle

Valheim players can be:

- created;
- destroyed;
- recreated;
- disconnected;
- changed between sessions.

Do not permanently store stale local Player references.

Controllers/listeners must be attached/detached safely.

Input handlers must tolerate:

- no local player;
- loading screens;
- character transitions;
- world transitions.

---

# Logging

Use meaningful logging.

Log:

- plugin startup;
- registration failures;
- invalid duplicate IDs;
- critical persistence failures;
- unexpected casting failures useful for debugging.

Avoid log spam.

Do not log every frame.

Debug-level diagnostic output should be easy to disable.

---

# Localization

Player-facing strings must use localization tokens.

Initial supported languages:

- English;
- Russian.

Do not hardcode final user-facing English strings inside gameplay logic.

Keep localization keys stable and consistently prefixed.

---

# Configuration

Balance and developer-adjustable values should live in config where appropriate.

Do not expose every internal constant as a config option.

Good candidates include:

- Shift minimum/base distance;
- Shift maximum distance;
- Shift Eitr cost endpoints;
- Shift cooldown;
- Shift skill gain;
- Sorcerer's Mark Eitr bonus;
- debug-only Air Shift toggle where still needed.

Gameplay code should not contain duplicated balance magic numbers.

---

# Debug functionality

Temporary debug functionality is allowed when necessary to test systems that do not yet have gameplay UI.

Examples:

- add Utility Sorcery XP;
- inspect Utility Sorcery level;
- toggle Air Shift before altar implementation.

Debug functionality must:

- be clearly marked;
- be isolated;
- not silently affect normal gameplay;
- be easy to remove or disable later.

Do not build an elaborate debug framework.

---

# UI

Do not implement new UI unless requested in the current milestone.

When UI is introduced later:

- gameplay state must remain authoritative;
- UI should display state, not own it;
- cooldowns/progression must not be calculated independently in UI;
- closing/reloading UI must not destroy gameplay progression.

---

# Error handling

Prefer guard clauses and explicit failure results.

Do not swallow exceptions.

Avoid:

```csharp
catch (Exception)
{
}
```

If an exception must be caught:

- log meaningful context;
- preserve safe game state;
- avoid infinite repeated logging.

Expected cast failures are not exceptions.

---

# Comments

Comment:

- unusual Valheim behavior;
- non-obvious multiplayer decisions;
- reasons for Harmony patches;
- persistent compatibility constraints;
- physics logic whose intent is not obvious.

Do not comment obvious C# syntax.

Prefer comments explaining "why", not "what".

---

# Tests and manual validation

Where practical, separate pure calculations from Unity-dependent behavior so they can be inspected or tested independently.

Examples:

- skill interpolation;
- ability cycling;
- modifier state;
- progression serialization.

For Unity/Valheim behavior, provide a manual test checklist when automated testing is impractical.

For every gameplay milestone, consider at least:

- expected success;
- invalid state;
- repeated use;
- reload;
- multiplayer client;
- dedicated server;
- null/local-player lifecycle.

---

# Required completion report

After completing a Codex task, provide a concise report containing:

1. Files created.
2. Files changed.
3. Main implementation decisions.
4. Any deviation from the specification.
5. Build result.
6. Warnings/errors remaining.
7. Manual tests still required in Valheim.
8. Recommended next milestone.

Do not simply say "done".

If the implementation could not be fully validated because Valheim or dependency binaries were unavailable, say so explicitly.

---

# Refactoring rule

When existing code makes a requested feature difficult:

Do not immediately rewrite the project.

First determine whether a small local refactor is enough.

Large refactors require a clear benefit such as:

- duplicated gameplay logic;
- broken lifecycle;
- impossible extension;
- unsafe multiplayer state;
- tightly coupled ability implementations.

Preserve working behavior unless the task explicitly changes it.

---

# Final principle

The most important long-term property of this project is:

`adding the next ability should be straightforward`

But the second most important property is:

`the project must not become an abstract framework for abilities that do not exist yet`

Build the smallest clean system that satisfies the current gameplay requirements while keeping the known next steps possible.

# Test profile deployment

The user has authorized installing every new successful mod build into the local Test profile.
Keep `TestProfilePluginPath` configured in ignored `Build.local.props`; never put machine-specific paths into tracked files.
The `DeployToTestProfile` build target copies the mod DLL and current translation JSON files automatically after successful compilation and Unity synchronization.
After builds, verify deployment succeeded; do not finish by merely providing a DLL path for manual installation.
Preserve profile configuration, saves and dependency binaries. Do not launch or restart Valheim unless requested.
