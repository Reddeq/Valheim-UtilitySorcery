# Dreams v0.4 — loot and encounters

> Enemy loot (2026-11-15): every newly accepted dream enemy death, including waves
> and bosses, has a separate 10% loot roll. Conditional weights are Coins 7,
> Food 2, Utility 1: 7% / 2% / 1% per death. Food/Utility use enabled weighted
> entries and quantity ranges from the floor's current loot tier; coins use
> 5–12 plus three per tier above T1. These drops use the existing pickup/sale
> interaction and remain separate from fragment rolls and completion rewards.
> Optional `enemyDrops` are saved atomically with death tombstones, including
> collected state; old deaths are not rerolled. Each tier must retain at least
> one Food and Utility entry after optional-resource filtering. No new game text.
> Verification: `--dream-enemy-loot` 67 checks, `--dream-wave-rewards` 54 checks,
> `--dream-fragments` 10 checks passed. Release built with the two existing
> MSB3277 warnings and installed through `DeployToTestProfile` into Test and
> Isekaiheim_Test; all 16 payload hashes matched in each profile, including the
> tested DLL. No in-game verification was performed.

> Current merchant (2026-11-15): world-space offers replace the merchant window.
> New generator-17 merchants have up to nine offers; saved 3–5-offer merchants keep
> their stock. Craftsman upgrade/repair UI remains unchanged. See
> [DREAMS_WORLD_MERCHANT.md](DREAMS_WORLD_MERCHANT.md) for implementation and verification.

> Current balance: generator 15 / content 5 replaces the historical attempt budget with independent marker rolls, adds current-tier guarantees on each dungeon floor, duplicate upgrades, Shift+E sales and ten-floor encounter guarantees. See [the November balance report](DREAMS_BALANCE_2026_11.md). The prototype descriptions below remain historical.

> Update 2026-11-05: generator 10 now activates the reviewed ForestCrypt authoring data, restores random loot and first-floor guarantees, reserves NPC rooms and adds enemies and decorative exits. See [current population and persistence rules](DREAMS_POPULATION.md). Generator-8 floors retain their saved paused-loot behavior. The implementation details below describe the historical loot prototype.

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

## Stage B: merchant

The separate encounter stream rolls 18% for a merchant, with at most one encounter.
Only sufficiently large `Room` placements qualify. The NPC needs a free 2.8x2.8x1.9
metre box, reachable from spawn and clear of finds and protected anchors. Failed NPC
placement omits the optional encounter. The merchant now projects the native Skeleton
model with remapped bones and a dedicated idle clip (see the NPC presentation update below).
No source script, Character, Trader, AI, terrain snapping, dialogue or audio is copied.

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
grants and pays on the detached inventory. Matching durable equipment now upgrades
the existing item instead; at maximum quality it fully repairs a worn item. This
also works with a full inventory. Pristine maximum-quality duplicates cannot be
purchased, and the offer/coins remain untouched. Failed capacity/payment/serialization
never commits that candidate. A successful purchase uses the same durable operation
ledger and combined inventory/content journal commit as pickup.

Stage B results: 12,280 targeted checks passed, including 1000 encounter seeds and
the complete loot/persistence subset. Release build and Test deployment succeeded.
Native buy/payment and actual network retransmission still require manual acceptance.

Additional manual checks: buy with too few coins and with every slot occupied;
buy the same offer twice, including after reconnect/server restart; inject a crash
after payment but before acknowledgement; try another player's NPC and a stale floor.
Confirm no native trader marker, global key, inventory expansion or ordinary bonus changes.

## Stage C: craftsman

The mutually exclusive roll is 18% merchant, 18% craftsman, 64% neither, before
physical placement. There is never more than one NPC, and none is guaranteed on
floor 1. The craftsman now uses a human-height Troll projection and its own Dreams interaction.
The window has Upgrade and Repair tabs. Repair lists only worn eligible temporary
equipment, restores full durability and retains quality and metadata. Its price
includes the base merchant value plus all upgrades through the current quality,
multiplied by wear and rounded up to whole Coins. See the
[current formulas and duplicate policy](DREAMS_BALANCE_2026_11.md).
The Upgrade tab pages through eligible temporary equipment, showing icon/name, current
and next quality, coin cost and disabled availability. Maximum quality is shown with
the existing vanilla label. It uses the existing mouse-button UI conventions; gamepad
navigation and actual screen layout still need in-game acceptance.

Price is `upgradeBaseCost * itemTechnology * currentQuality²`, with base cost 8.
The floor snapshots the base cost. Generated loot supports technologies 1–5. An
additional 153 explicitly listed vanilla prefabs support carried starting equipment
through technology 8; these lists do **not** add advanced items to loot or merchant
stock. Unknown mod items/IDs are excluded rather than receiving an invented tier.
The complete identifier lists are in [the data catalog](../assets/dreams/loot.json).
Actual eligibility also requires single-stack durable weapon, armor, shield or tool,
the current RunId tag, valid quality and native maximum quality greater than one.
Consumables, Coins and ordinary inventory are excluded.

The server validates NPC kind/position, the selected slot, prefab and expected quality.
It checks native maximum quality and pays in the detached inventory. The existing
ItemData is modified in place; no replacement item is granted. Native
`GetMaxDurability(quality)` determines both maxima. Durability keeps its previous
fraction (broken stays broken; undamaged stays full), clamped to the new maximum.
Custom data, variant and crafter survive. On the client, installation retains the
existing ItemData references in unchanged slots, including the equipped upgrade target.

Receipt admission distinguishes Apply/Replay/Reject. Replaying an older operation
after another operation also remains a replay. Suspended runs reject operations.
Client checkpoint packets carry the content sequence, preventing a delayed old inventory
from overwriting a committed spend/grant/upgrade. This remains a client-checkpoint
trust model, not anti-cheat inventory authority.

After selecting positions, the server repeats the flood test with the exact loot/NPC
interaction colliders and a minimum 0.5 m player radius. It checks approach distance
to every find. An NPC obstructing connectivity is omitted and checked again; a still
obstructed floor fails preparation. These are implemented runtime guards, not claims
that Unity physics was exercised by the command-line tests.

## NPC presentation update (2026-11-13)

DreamMerchant uses Skeleton at its native model scale and the verified looping `Idle`
clip (1.933 s). Its weapon/shield factories live on Humanoid, outside the projected
animator subtree, so its hands stay empty. DreamCraftsman uses Troll and its looping
`Idle_Breathing` clip (7.5 s), uniformly reduced to approximately 1.85 m standing height.
Both clips were read from the installed bundles: non-legacy, looping, zero average
movement and no animation events. Native Playables, Animator and BakeMesh signatures
were checked in the installed Unity assemblies.

NPCs still use `DreamContentVisual.Project`, with its optional animator copying disabled
only for these models. Their own Animator retains the native avatar but has no enemy
controller: a single AnimationClipPlayable is sampled in a manual graph. Root motion,
events and both IK modes are disabled. Each sample restores the fitted model position,
rotation and scale. Disabling/destroying the NPC releases the graph; re-enabling rebuilds
it. No source Character/Humanoid/MonsterAI/ZNetView or equipment behaviour is created.

Standing bounds come from a one-time BakeMesh of the idle pose, rather than authored
bounds covering combat animations. Those bounds set grounding, centering and capsule
dimensions. Labels are “Dream Merchant” / “Dream Craftsman” and «Торговец сновидений» /
«Ремесленник сновидений», shared by hover text and the existing encounter window.
Trading, upgrading, campfires, marker placement, saved data and the network protocol
are unchanged by this presentation update.

Focused runner: `--dream-npc-visuals` (33 pure/compiled-IL checks). Localization validation
passes with no errors/warnings. Release builds and Test-profile deployment succeed;
the two existing MSB3277 framework-reference warnings remain. A separate Unity 6000.0.61f1
batch playback probe could not run: the installed Editor reports no valid license
(exit 198), including outside the sandbox. Consequently actual animated bone motion,
appearance and clean runtime animation logs still require in-game acceptance.

Manual acceptance: watch both NPCs for at least 20 seconds (several idle loops), check
empty Skeleton hands, native Skeleton size, human-height Troll, fixed spawn/yaw, floor
contact and collider targeting. Open both windows, buy and upgrade once, then leave
and reload the floor. Check for animation/event/IK/controller errors in the player log.

### NPC bounds correction (2026-11-14)

The invisible merchant, distant interaction prompt and blocked approach were traced
to applying the imported skinned-renderer scale twice while measuring the idle pose.
Skeleton's mesh transform is approximately 133.38x; Troll's is approximately 130x.
The resulting bounds displaced the visual and enlarged the merchant's solid capsule.
`StandingBounds` now uses `BakeMesh(mesh, true)` to compensate for that scale before
transforming the mesh corners into anchor space, as specified by the
[Unity 6000.0 API](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/skinnedmeshrenderer/bakemesh).
The NPC's native scale, fitted position and targeting capsule use these corrected
bounds; interaction, placement, animation playback, saves and networking are unchanged.

`DreamNpcBoundsChecks.Run` adds a real Unity skinning regression with the imported
scales, nonzero renderer offsets, a rotated anchor and both ordinary and 5000 m
altitudes. It checks measured size and center, so the previous double scaling fails.
Run in an empty Unity 6000.0.61f1 test project with the built mod assembly loaded,
using `-batchmode -executeMethod DreamNpcBoundsChecks.Run` (without `-quit`).
The test compiles against the installed Editor assemblies without warnings.
Execution is blocked by Editor licensing (`com.unity.editor.headless` unavailable);
no successful Unity runtime or in-game verification is claimed.
The existing 33 focused NPC checks pass. Release builds with the two existing
MSB3277 warnings and deploys to Test; source/profile DLL SHA-256 hashes match.
Revisit the saved merchant room to verify visibility, capsule size, free approach
and hover targeting, then open the trading window and check idle playback.

## Drop prefab table

| Floors / technology | Food | Weapons | Equipment |
| --- | --- | --- | --- |
| 1–3 / Meadows | CookedMeat, NeckTailGrilled | Club, SpearFlint, KnifeFlint | ShieldWood, ArmorRagsChest, ArmorLeatherLegs |
| 4–7 / Black Forest | DeerStew, CarrotSoup | SwordBronze, AxeBronze | ShieldBronzeBuckler, ArmorBronzeChest |
| 8–11 / Swamp | Sausages, TurnipStew | MaceIron, SwordIron | ShieldBanded, ArmorIronChest |
| 12–15 / Mountains | WolfMeatSkewer, WolfJerky | SwordSilver, SpearWolfFang | ShieldSilver, ArmorWolfChest |
| 16+ / Plains | Bread, LoxPie | SwordBlackmetal, KnifeBlackMetal | ShieldBlackmetal, ArmorPaddedCuirass |

All bands also allow vanilla `Coins`. Category weights and the 75/25 current/previous
technology selection are applied before selecting a prefab within that category.

## Validation and manual acceptance

Targeted runner: `--dream-loot`. It checks 1000 seeds at ten floor values,
determinism, first-floor room guarantees, progression gates, bounded population,
serialization/receipts, stale protocol inputs, atomic-write failure, historical
layouts and existing persistence checks. It does not simulate Unity physics.

Stage A results: 11,090 targeted checks and 15,529 Dreams regression checks passed.
Release build and the existing Test-profile deployment target succeeded. Native
33-item metadata (including Coins) and Haldor/Hildir prefabs were read from installed
bundles. Build emits the existing MSB3277 framework-reference conflicts; no C# warnings.

Final stage C results: **12,569 targeted loot/economy/upgrade checks passed**, including
1000 seeds across ten floor values, 1000 encounter rolls, signed seed boundaries,
durable duplicate-ID admission and real installed ItemData quality/durability checks.
**15,529 Dreams regression checks passed**, including Dungeon/Arena transitions,
historical layouts, save projection, restart state recovery and region isolation.
The two suites overlap in persistence coverage and are not distinct live game scenarios.
All 186 item prefabs plus Haldor/Hildir (188 assets) were read from installed bundles;
no assets or dependency binaries were committed. Release **0.12.0** compiled and the
existing `DeployToTestProfile` target succeeded. The patch-strict network version was
bumped because checkpoint RPC bodies now include the content sequence.

Build still has the same two MSB3277 framework-reference conflicts seen in the prior
v0.3 build (`System.Net.Http`, `System.IO.Compression`); no new C# warnings. Actual
native inventory grant/payment, Unity rendering/physics, live RPC retries, process
crashes and simultaneous dedicated-server clients have **not** been exercised in game.
The game/server was not launched or restarted. The final gameplay acceptance criterion
therefore remains unverified. The implemented guards must pass the checklist below.

Logical commits: stage A `942a519`, stage B `5ba5a64`, and stage C
`Add dream craftsmen and safe native quality upgrades` (see branch history for its hash).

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
7. Craftsman: test partial/full/broken durability, equipped and carried gear, maximum
   quality, no coins, missing/changed slot, foreign run tag and duplicate upgrade RPC.
   Check variant, crafter and third-party custom data before/after reconnect.
8. Interrupt a purchase/upgrade before journal replacement, after replacement but
   before reply, and during local installation. Resume must show either the entire
   previous state or the entire committed result, with no second payment/grant.
