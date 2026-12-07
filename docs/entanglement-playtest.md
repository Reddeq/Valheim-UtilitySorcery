# Entanglement — local playtest / Сплетение — локальный тест

**Experimental branch, not for production servers.** Back up the character and world. Use a single-player world with no connected peers, empty off-hand, DebugMode enabled and an awakened Mark.

## Install

From the repository on Windows:

```powershell
git fetch origin
git switch feature/entanglement
git pull --ff-only
pwsh -File .\build-test.ps1
```

This deploys the current DLL and translations to the existing Test profile. Do not mix it with the production server or release 0.15.5 profile. The CI package is also available on successful branch workflow runs.

## First test

1. Enable DebugMode in the existing configuration. Awaken the Mark if necessary.
2. Run `rus_debug learn entanglement`, sit, open Trance and assign Entanglement to a slot.
3. Obtain Iron Sword and Krom. Before pairing, equip each individually and perform a first primary swing (no combo), allowing it to reach the hit event. This can teach the runtime the real clip corresponding to its native attack trigger. No enemy is required.
4. Unequip and drop both weapons, standing within 5 metres. Activate Entanglement and use the interaction key on the first and then second item. Or, for transaction isolation, aim at each in turn and run `rus_debug entanglement select`. The paired weapon should enter the inventory automatically when a normal slot is free. If delivery is unavailable, inspect the first world item and pick it up manually.
5. Equip it. `rus_debug entanglement inspect` logs both forms, native trigger names and resolved clips. Test normal transformation in both directions. Each must preserve quality and independent durability.
6. Start the primary attack and activate Entanglement at any point during the active native attack. Expected: independent translucent double, 0.2 s start delay, native hit event, merge after both attacks finish, new weapon equipped. Test both directions. Record a clip and BepInEx log if anything differs.
7. Test a miss, multiple enemies, an interruption after the phantom strike, repeated activation, death, item switching, and focus loss. No duplicate damage or items; the inactive wear must persist even if merge is cancelled.
8. Save, exit, reload; verify both forms. Equip paired weapon and run `rus_debug entanglement split` with a free normal inventory slot; then test a full inventory (must reject without changes).

## Known limits

- Solo and DebugMode only. No cross-ZDO crash recovery or multiplayer authorization/phantom replication yet.
- The detached second form currently uses native horizontal/vertical primary melee execution. The original attack may be a secondary swing. No off-hand (the swap requires an empty off-hand), or clips with multiple hit events. Gameplay flags do not reject melee casts; direct actor attachment is suppressed only on the detached clone.
- Clip mapping is deliberately conservative; exact normalized name or unambiguous runtime observation of a first-chain hit. If unresolved, send the log lines beginning `[Entanglement]`, including `Native hit clips` and `Observed native trigger`.
- Visual rig/attachment placement, hit geometry, shader, speed and animation transitions need client validation. Do not treat successful headless CI as a gameplay test.
- The debug split writes to normal inventory rows; inventory extensions need separate live compatibility tests.
- No release, version bump or merge to main before the playtest.

## Held-attack combo handover

Start a primary attack, hold attack continuously, then activate Entanglement. Keep holding until after the form changes. The phantom completes one independent attack while the old weapon continues any number of normal combo swings. Once the phantom finishes, only new native attack starts are deferred until the current swing naturally exits its attack animation and the merge commits. The held input then resumes the native combo with the new weapon, normally starting its first chain attack. Test both directions, especially fast sword -> Krom. No input release, forced attack cancellation, or repeat phantom damage is intended.

## Current milestone (7 December 2026)

- Live tester confirmed pairing, both idle forms, independent phantom attack and held-attack combo handover, including a stationary final phantom pose until a safe equip gap.
- CI 66 passed; do not treat headless checks as multiplayer tests.
- Next live regression: automatic delivery with empty/full inventory; save/reload; interrupt after phantom impact but before merge and verify inactive durability; normal and combat handover flash.
- The world pairing transaction remains solo-only. Before multiplayer: separate world ownership/consumption receipt from owner-local inventory operations; define server-authorized pair transaction and remote cosmetic-only playback, validate disconnect/reconnect and duplicate requests. Do not remove the solo gate until those are implemented.

## Multiplayer cosmetic experiment

With the same debug branch on server and clients, prepare a pair in a solo backup world first. Existing paired weapons can now be switched and used in combat by the local inventory owner in a shared world. New world pairing and split remain solo-only. Remote spectators within 60 m reconstruct only a visual rig from the owner's character ZDO: no second gameplay actor, no duplicate damage or inventory writes. The snapshot expires after 2 seconds if renewal stops. Verify both directions with another player, held input, disconnect, death, leaving range and reentering. This is an experimental owner-local native melee path, not a fully server-authorized world pairing transaction.

## Server-owned world pairing (first stage)

In shared debug worlds, the server can pair two weapons already under server ZDO ownership. Clients submit only object IDs and exact observed revisions. The server verifies requester identity, awakening, range, ward access, ownership, current native data and conflicting leases. The result remains at the first world object; pick it up normally. The solo path still delivers to inventory automatically. Weapons owned by another peer (including a remote client who just dropped them) are not yet eligible for network pairing. The next step is explicit old-owner prepare/transfer acknowledgement, not forced ownership theft.

The server records pending journal markers before consuming either object, then writes the zero-count second, the carrier first, and finally the spent/committed receipts. Pickup, other leases and ownership changes are blocked on pending journals. A failure before finalization withdraws the carrier before restoring the second; an uncertain result retains journal locks. Recovery after a crash is not automatic yet; preserve the world backup and journal/payload for diagnosis. Do not retry an uncertain request blindly. The client refunds only a confirmed rejection, never an unknown outcome. Test with backups and both clients on this branch.

## Old-owner prepare / server handover

Shared-world selection now accepts a dropped weapon with any connected native owner. The server reserves both IDs, checks range and wards, asks each old owner to save its actual loaded ItemData, publish a bounded prepare marker, and yield to the server. The server waits for matching operation markers, both acknowledgements, native ownership and the acknowledged revisions before reading native item data and committing. A timeout before commit releases only temporary reservations; no weapon has been consumed yet. Persistent transaction journals remain fail-closed. Test with two clients dropping weapons, including different owners, competing requests and disconnect during prepare. New network pairs remain on the ground for ordinary pickup; solo delivery is unchanged. Automatic crash-journal recovery is still outstanding.

## Persistent journal reconciliation

On a server world load the recovery index inspects existing persistent journal records (including unloaded sectors). For matching reciprocal journals with the original second-form snapshot, it can finalize a saved pair with a zero-count second receipt, or restore the existing second receipt if the first is still an unpaired original and the second was never marked spent. Explicit finalized/rollback markers permit completion of partially unlocked operations. It never creates a replacement physical item, steals a live remote owner's object, or clears contradictory/malformed journals. Such records remain locked and logged for manual investigation. Expired pre-commit prepare markers alone do not consume items. This does not yet cover interrupted legacy solo pairing, missing/corrupt world saves, or every possible disk failure; verify on disposable backed-up worlds. Live crash/restart tests are still required.

## Optional shared-world inventory delivery

After successful server pairing, the server may offer the exact committed world object to the requesting character, transfer native ownership under the matching temporary reservation, and send its pair ID and minimum revision. The owner waits for both native ownership and revision before reloading the ItemData from the ZDO and invoking the existing exact-reference Recall inventory transaction. A normal full inventory, range failure, missing object instance, or lost offer leaves the pair in the world once the reservation expires or is released. Before inventory insertion a persistent consumed-delivery marker locks the world shell; a confirmed rollback clears it only after restoring the native item, and successful insertion marks the shell spent before destruction. If inventory callbacks or persistence leave the result genuinely uncertain, the shell remains locked rather than being recreated. This is not a distributed durable atomic transaction across character saves and world saves; crash/disconnect regression tests and manual inspection of uncertain delivery receipts are still required. Test two clients, full normal rows with AzuEPI, duplicate replies, moving away, disconnect before ownership, and save/reload after successful transfer.

## Normal progression

Entanglement is now in the existing anomaly reward catalog alongside Shift and Telekinesis. The first absorbed anomaly guarantees a random missing ability; subsequent rewards retain the existing fixed 10% ability / 10% modifier / 80% knowledge bands, with unavailable categories falling back to knowledge. Learned Entanglement is excluded from subsequent unlocks and is saved and assigned in Trance through the existing progression system. Existing characters can discover it without a reset or save-schema change. Normal casts and multiplayer pairing no longer require DebugMode; debug console commands remain gated. The owner publishes the learned flag using native character ZDO authority, checked by the server before pairing. Multiplayer playtests remain required.
