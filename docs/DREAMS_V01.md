# Dreams v0.1 — audit and design

Base: progression eaa01f9 (verified against origin/progression on 2026-11-03). Work: dreams.

## Native boundary (installed Valheim assemblies)

Inspected the installed assembly_valheim.dll with Mono.Cecil, rather than assuming lifecycle signatures. Player.Save writes native format 33: max/current health, max stamina, death protection timer, guardian power/cooldown, Inventory.Save (format 110 / ItemData.Save), knowledge, appearance, food names/timers, native Skills.Save, customData, current stamina, max/current eitr, build UI, drop counters and upgrade seeds. Player.Load unequips and loads these fields in stages; it does not clear all customData. It must never be used as a context switch.

PlayerProfile.SavePlayerData only replaces m_playerData after Player.Save returns. Position is separate: Game.SavePlayerProfile calls SavePlayerData then SaveLogoutPoint; the latter delegates to SetLogoutPoint. Both explicit and automatic logout-point writes must project the ordinary position during a dream. Ordinary spawn/death points are not changed.

Skills remain on the single Player throughout. Player.OnDeath calls HardDeath (m_timeSinceDeath > m_hardDeathCooldown), clears skills for GlobalKeys skill-loss override, otherwise calls Skills.OnDeath when HardDeath is true. Skills.OnDeath uses m_DeathLowerFactor * Game.m_skillReductionRate. Dream death will call precisely that policy without tombstone, ragdoll, death point, respawn or destroying Player; reset the shared death-protection timer once. Ordinary OnDeath stays native.

Existing Harmony patches are installed once by SorceryPlayerHooks.PatchAll. ConcentrationService owns a per-Player pool and Save prefix; SorceryPersistence owns the current progression JSON. Extend these owners rather than duplicating formulas or a second character. AbilityController.OnDisable ends held sessions. Suspension and Recall need explicit boundary cleanup as well.

Bed.Interact changes spawn before sleeping. Intercept only the potion/resume path; retain AttachStart with isBed=false and native teleport fade. Never enroll a dreamer in global sleeping. Existing DreamTeleportService verifies area, assigned network room and local colliders before releasing protection.

ZDO zones are horizontal; height alone does not isolate network visibility. Existing 256m spacing is insufficient for the usual active/nearby zone range. Assign persistent non-overlapping horizontal slots on the server, validate occupied coordinates, and use at least 1024m spacing. A room is one server-created persistent Solid root at Y=5000. Run/floor tags scope all cleanup; no global prefab deletion. Persist assignments separately from transient peer IDs. Native item Save/Load preserves custom item data, quality, durability, stack, crafter, variants and upgrades; use serialization round trips rather than shallow ItemData.Clone.

## Chosen state split

DreamCharacterContext retains only ordinary transient state for the current activation: inventory item instances, equipment, foods, effects, HP/stamina/eitr, guardian cooldown and ordinary position. The stable Inventory object keeps its callbacks while its item list changes. Resume captures the current ordinary state again, including changes made in another world. No entry-time full Player blob is restored. Native skills, knowledge, appearance and permanent Sorcery data stay live.

A narrow validated Player.Save transpiler projects the ordinary inventory, food and resource reads. It does not swap Player state during serialization, and has no exception window that can leave the wrong inventory active. Native Skills.Save and customData stay in the original method. Concentration.Save chooses its retained ordinary pool. SetLogoutPoint projects the ordinary coordinates. Unknown save layouts fail initialization rather than enabling unsafe entry.

DreamPersistence stores versioned, checksummed per-world/per-character run payloads separately from ordinary inventory data. Writes validate before atomic replacement with a previous backup. The server journal controls RunId, assignment, floor, revision, completion and reward amount. The character checkpoint carries only temporary embodiment data; revision mismatches fail closed without touching the ordinary character. Missing/corrupt dream data remains available for diagnostics.

Rewards are authorized by server completion. Balance plus a processed RunId receipt are committed together in the existing progression document, then the ordinary profile is flushed before server acknowledgement. Retrying an unacknowledged completion cannot duplicate a reward. Client requests never specify reward amounts, character identities or instance coordinates.

## Verification scope

Build and pure/IL checks use real installed dependencies. Runtime physics, effects, third-party item integrations, network ownership, disconnect/restart and cloud/local saves require in-game acceptance. The game is not launched automatically. Historical docs/DREAM_SYSTEM_MVP.md describes the old disabled prototype, not this implementation.
