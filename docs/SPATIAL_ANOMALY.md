# Spatial resonance anomaly

- The second private exploration anomaly, enabled once the owner knows Shift.
- It is violet, visible without Clairvoyance, and has two offset, moving afterimages. Normal scene geometry may occlude it.
- Both types share the existing exploration budget and the initial safe-site search (40–70 m from the player, outside player building exclusion). With both abilities learned, the server selects the types with equal probability.
- At 8 m from the player's interaction height, the spatial anomaly binds to the player's full three-dimensional movement vector. It has no collider and no terrain/obstacle avoidance.
- The invariant is `anomalyPosition = playerPosition + offset`. Every successful Shift subtracts the exact committed displacement from the offset, so Shift does not carry the anomaly.
- Capture requires at least one successful Shift, proximity within 3 m, aim and normal unobstructed interaction. It does not require Clairvoyance. A 60-second deadline starts when the bond forms and cannot be renewed by shifting or leaving range. A native portal/cutscene cancels the private encounter; a failed/expired encounter gives no reward.
- Existing reward catalog, receipt deduplication and absorption ceremony are reused, with violet energy and afterimages for spatial anomalies.
- Both anomaly types use the existing 100 m detector radius, distance-driven audio ping and Mark pulse, with the shared Both/Visual/Audio/Off preference. Spatial detection does not require Clairvoyance, and uses the current linked position after each Shift.
- Both anomaly types cause nearby creatures to flee within 30 m (3D), including animals and tamed creatures, but excluding the native Boss faction. The effect does not depend on visibility, Clairvoyance, or fear of fire. For a bound spatial rift it follows the rift for the rest of its lifetime; it ends on capture, rejection, or expiry. It does not create an obstacle or stop incoming projectiles.
- In multiplayer the server publishes active, confirmed centers over its direct connection to updated clients; the current owner of each creature runs the flee behavior. Tickets, rewards and presentation remain private. Update the server and all clients for consistent behavior across ownership changes.
- Network protocol v2: update the server and participating clients together. The server owns the ticket, binding deadline and relative offset; Shift is owner-executed and reported with bounded origin/destination and an ordinal, subject to position checks. This is validation of normal mod gameplay, not an anti-cheat guarantee against a modified client.
- Debug commands (DebugMode and administrator rights): `sorcery anomaly spawn spatial`, `sorcery anomaly spawn hidden`, `sorcery anomaly status`, `sorcery anomaly clear`.

## Manual verification

1. Spawn the spatial type; approach with Clairvoyance disabled. Before 8 m it remains stationary.
2. Walk/run in any direction, retreat, turn, jump, and pass an obstacle: once linked, the relative vector remains constant (not rotation-relative).
3. Confirm no Shift = no capture; Shift toward the rift, verify the rift stays at its pre-cast world position. Walk normally again: the new offset is preserved. If the first Shift overshoots, correct with another.
4. Interact at close range. Confirm the usual absorption ceremony, violet palette, and a single reward.
5. Let a linked anomaly expire after 60 seconds; verify the whole rift pulses faster and deeper without side-to-side rocking, expands to 1.8x over 0.25 s, holds for 0.15 s, then contracts over 0.45 s with a reversed excerpt of the absorption impact (starting at expansion and ending at disappearance) and a terrain-dust front moving from 15 m inward. The center stays fixed after expiry; no reward, renewed deadline or physical force. Repeat on a dedicated server and verify the effect survives the ticket clear. Debug clear, teleport and cutscene cancellation should not play an implosion.
6. On a dedicated server, repeat with multiple players, back-to-back Shifts, lag, and reconnect. Verify the other player does not receive or claim the owner's private ticket.
7. Spawn hidden type again; verify its original detection, visibility, interaction and gold ceremony.
8. For both types, place a monster and a passive animal inside and outside 30 m. Check that only those inside flee, including when the hidden anomaly is invisible. Repeat with a tamed creature. Verify that bosses keep their normal combat AI inside both anomaly types and never flee because of an anomaly. Walk with a bound spatial rift and verify the avoidance zone follows it, then check that creatures resume normal AI after capture or expiry.
9. On a dedicated server, repeat with a creature simulated by another player. Verify it flees for both players while the rift itself remains private.

## Reward distribution

Every successful anomaly closure saves a private choice of up to two distinct unlearned abilities or eligible modifiers instead of immediately learning one. If both catalogs have available entries, one of each is offered; if only one entry remains, a single rune appears; after all entries are learned, closures still create hunts. The explosion releases the visible runes, using canonical ability/modifier assets with layered luminous glyphs, tilted runic orbits, bobbing and hover feedback. The native interaction prompt displays the localized name and ordinary Use key with the existing Learn label. Study one to commit the unlock and remove both runes; colored threads fly to the Mark with a short local study cue. The offer persists with its center, world, orientation, options and receipt before presentation, forbids reroll on retry/reload, and reanchors the same options if the character switches worlds or travels over 200 m away. A blocked site is repositioned nearby if necessary. No new anomaly is issued to the local player until the outstanding offer is completed. Slots are purchase-only (50 and 250 knowledge); every closure still creates a bounded biome-priced creature hunt, and knowledge is earned by kills, not by closing/studying (see creature-modifiers.md).

## Mark economy

Capacity starts at 20, regeneration at 1 per second. A capacity purchase adds 1; a regeneration purchase adds 0.05 per second. Each characteristic has its own price ladder: 5 + 2 × previous purchases of that characteristic (5, 7, 9, ...). Total Mark level remains 1 + capacity purchases + regeneration purchases. Existing purchase counters, unlocked slots, knowledge balance and actual historical spending are retained without refunds or retroactive charges. Ability/modifier reward odds are unchanged.

Ordinary modifiers are unlocked exclusively through anomaly rewards; the retired resource purchase service and trance learning buttons are removed. Existing learned modifiers and historical spending remain intact. Authorized debug grants are still available for testing. Arcane Knowledge buys only Mark upgrades and additional slots.

## Multiplayer reliability (RPC v3)

Client prediction is unchanged, but binding and committed Shift reports are serialized in an ordered queue. The server acknowledges the highest applied ordinal; duplicates are acknowledged without moving the anomaly twice. The client retries the head every 0.4 seconds, blocks capture until all operations are acknowledged, and disperses an unrecoverable unconfirmed link after 8 seconds of no progress. The original replication/range checks remain intact. Accepted claims hold the frozen hunt center, seed and receipt for up to 120 seconds and are resent on heartbeats until the character owner acknowledges a successful progression write. The pending claim ID is independent from the rift presentation, allowing late replies after local dispersal. Duplicate receipts are ACKed without another hunt or offer. Study is an atomic local-owner progression update, independent of the server receipt retry. This is bounded in-memory server recovery, not a durable cross-restart journal; reconnects with a new character ZDO or server restarts may still lose an outstanding receipt. Update all clients and the server together. No new tutorial hints are introduced.

For replication races the server also accepts its own heartbeat-observed position for up to 2.5 seconds, within the same 8 m tolerance. No client-supplied position history is trusted.
