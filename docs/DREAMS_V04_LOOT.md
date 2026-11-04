# Dreams v0.4 — loot and encounters

## Stage A: loot

New dungeon floors use generator 5: the second placement is a native `Room`.
Saved generators 1–4 retain their stored placements. A missing optional `DreamRun.content`
means a historical floor: no retroactive population. Arena floors have no dungeon content.

`assets/dreams/loot.json` is the versioned balance catalog. Category weights are
Food 40, Weapon 22, Equipment 18, Coins 20. Quality starts at 1. Floors 1–3 unlock
Meadows, 4–7 Black Forest, 8–11 Swamp, 12–15 Mountains, 16+ Plains. Random picks
use the current tier (75%) or previous tier (25%). First-floor food and weapon
are separate finds in the first proper room, independent of the starting item.
Additional finds have a 65% chance per attempt, with at most four finds total
and a budget based on room count. Coins: 5–12 plus three per technology tier.

The SplitMix64 stream includes seed, floor and catalog version. Item identity,
stack, room, exact local position and taken flag are saved; resume never rerolls.

The server builds a temporary, script-free room projection 128 metres above the
reserved region. The existing physical flood test supplies reachable standing
samples: owned floor, slope, elevation and free player capsule. Candidates must
be inside a `Room`, inset from walls, two metres from doors, 2.5 metres from spawn
and four metres from exit anchors. Finds are separated by 1.15 metres. Mandatory
placement failure rejects preparation; optional unplaceable finds are omitted.
The temporary geometry is immediately destroyed. Client geometry independently
passes the existing traversal validation. Physics needs actual in-game acceptance.

Finds use bounded static vanilla mesh projections and small interaction colliders
under the run/floor root, without native `ItemDrop`, `Container` or auto-pickup.
No ObjectDB item clones or replenishing chests are registered. The journal holds
availability; the root ZDO only projects it to peers. Floor-root teardown removes
all find visuals, including during suspension, transition rollback and orphan cleanup.

Authenticated run RPCs validate owner, RunId, revision, floor, active state, live
health, distance from both network character and checkpoint, sequence and availability.
A detached native Inventory is validated, modified and serialized. Inventory,
availability and the operation-ID ledger commit in the same atomic server journal
replacement before the reply or ZDO projection. Duplicate IDs replay a receipt;
old sequences cannot replace newer inventory through delayed checkpoint packets.
The client freezes inventory interactions while waiting and installs the committed
inventory once. Lost reply/failed local installation returns without uploading the
old inventory; resume reads the server journal. Receipts are bounded to 512 operations
per floor. A failed journal write leaves both inventory and content unchanged.

The checkpoint still originates on the client. This is crash/replay protection and
server authorization of these operations, **not** a fully server-authoritative inventory
or protection from a modified client fabricating its checkpoint. Inventory dimensions
are now stored (1–32; historical checkpoints use 8x4); native schema remains 110.
Ordinary inventory, rewards, skills and concentration systems are unchanged.

Visible labels reuse existing Valheim localization tokens. No custom localization
strings are introduced in this stage. Native APIs are inspected in the installed
assemblies, and prefab IDs/metadata in the installed SoftRef bundles using
`tools/AuditDreamLootAssets.py` (local UnityPy; no game asset export).

## Validation and manual acceptance

## Stage B: merchant

The separate encounter stream rolls 18% for a merchant, with at most one encounter.
Only sufficiently large `Room` placements qualify. The NPC needs a free 2.8x2.8x1.9
metre box, reachable from spawn and clear of finds and protected anchors. Failed NPC
placement omits the optional encounter. Haldor's active model is projected with
skinned meshes/bone remapping and a local idle Animator; no source script, Trader,
LookAt, AnimationEffect, AI, terrain snapping, dialogue or audio is copied.

Merchant stock has 3–5 unique offers, including food, weapon and equipment. Food
costs `6*tier` for two units; equipment/weapons cost `18*tier` for one. Each offer
can be bought once. The saved price/stack/tier and sold flag stay authoritative for
this floor. Changing catalog data doesn't recalculate saved stock; table version
and unlocked technology are recorded in the content checkpoint. Catalogue balancing
requires editing data and bumping its version, then rebuilding the embedded resource.

The dedicated Dreams window uses vanilla item icons, names, Coins and cancel labels;
buttons show the price and are disabled for sold stock, insufficient coins, no native
inventory capacity or a pending operation. It closes on death, return, floor teardown
or leaving interaction range. No StoreGui or native progression purchases are used.
Purchase validates the canonical offer, price and NPC position on the server, then
grants and pays on the detached inventory. Failed capacity/payment/serialization
never commits that candidate. A successful purchase uses the same durable operation
ledger and combined inventory/content journal commit as pickup.

Stage B results: 12,280 targeted checks passed, including 1000 encounter seeds and
the complete loot/persistence subset. Release build and Test deployment succeeded.
Native buy/payment and actual network retransmission still require manual acceptance.

Additional manual checks: buy with too few coins and with every slot occupied;
buy the same offer twice, including after reconnect/server restart; inject a crash
after payment but before acknowledgement; try another player's NPC and a stale floor.
Confirm no native trader marker, global key, inventory expansion or ordinary bonus changes.

## Validation and manual acceptance

Targeted runner: `--dream-loot`. It checks 1000 seeds at ten floor values,
determinism, first-floor room guarantees, progression gates, bounded population,
serialization/receipts, stale protocol inputs, atomic-write failure, historical
layouts and existing persistence checks. It does not simulate Unity physics.

Stage A results: 11,090 targeted checks and 15,529 Dreams regression checks passed.
Release build and the existing Test-profile deployment target succeeded. Native
33-item metadata (including Coins) and Haldor/Hildir prefabs were read from installed
bundles. Build emits the existing MSB3277 framework-reference conflicts; no C# warnings.

Manual acceptance (game is not launched automatically):

1. New run: inspect the first proper room; pick up food and a Meadows weapon.
   Test both crypt themes, walls, decoration, doors, spawn and both exits.
2. Pick up some finds, leave others. Disconnect/reconnect; then restart the server.
   Taken finds stay absent, remaining finds keep their exact stacks and positions.
3. Advance, interrupt entry and resume: rollback restores the old content and
   inventory together; successful entry cleans the previous floor.
4. Take coins through floors, then wake/die. Ordinary inventory is restored without
   dream coins/items; the copied starting item and ordinary equipment are intact.
5. Send duplicate/reordered RPCs and delayed checkpoints. One pickup commits once;
   distant/foreign/run/floor/revision mismatches cannot take it.
6. Two dedicated-server clients: isolated simultaneous runs, independent finds,
   clean suspension/resumption and no objects left after final settlement.
