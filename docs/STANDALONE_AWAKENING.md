# Standalone sorcery: awakening encounter

Status: progression transaction and encounter lifecycle foundation only. The world controller, presentation, and removal of the legacy dungeon are not implemented in this commit.

## Encounter contract

- Begin after a configurable amount of active play for an unawakened character. Do not start during combat, teleportation, death or other unsafe states.
- A guiding raven appears within sight. As the player approaches, it flies to the next safe landing point. Three approaches are the provisional default; choose points with safe ground and an accessible path.
- The last stop reveals Odin. Use a dedicated encounter-owned instance, not a patch that changes all vanilla Odin sightings.
- A validated interaction with Odin commits the permanent Mark, trance access and starter Shift in a single owner-character progression transaction. Trigger the flash and Hugin tutorial only after successful commit.
- If the encounter is interrupted before the grant, remove the encounter-owned actors and allow a fresh attempt. Once the Mark is saved, never repeat the grant.
- Local player presentation must not grant rewards to another character or introduce a remote grant RPC. Test a dedicated server and two clients.
- Tutorial: Odin has bestowed his power; sit down to enter trance. Read the actual configured controls when describing how to use it.

## Remaining extraction

Remove dungeon runtime and Harmony patches, network messages, save/checkpoint fields, dream-only items and recipes, content/assets, localization, diagnostics, package rules, commands, docs and tests. Preserve the regular sorcery progression and replace the fragment source before release. Main is the source for the future separate dungeon mod; no run migration is required. Verify standalone builds and old sorcerer character saves before merging.
