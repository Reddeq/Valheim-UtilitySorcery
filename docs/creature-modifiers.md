# Creature modifiers — experimental prototype

Ordinary creature prefabs remain unchanged. `CreatureModifierSystem.TrySet` sets or clears a stable modifier flag on the live creature's native ZDO, on its current owner only. The one-shot anomaly hunt uses the same entry point. In addition, each eligible newly created natural creature from the native biome spawn lists has an independent 1% chance of receiving a modifier, with its normal frozen biome award. The native zone and creature owner alone roll; no existing ZDO, raid/event, summon, passive animal or player-spawned actor is rerolled. No extra creature is spawned, normal level rolls remain native, and standard mod-added spawn rows participate. A changed native creation site fails closed without affecting ordinary spawning. The dormant Runic Bear and Runic Deer registration stays disabled.

Shifted follows the first remaining corner of an alerted creature's own native `BaseAI.MoveTo` path, whether pursuing, circling or retreating. It never chooses a separate threat-relative direction. It does not shift when the AI stops, has no path, or retains a cached route for a different destination. Nearby corners are walked normally; if a full shift is blocked it tries a shorter step on the same segment, not a sideways point. It uses an eight-metre maximum shift and ten-second shared cooldown, preserves normal attack/stagger/telekinesis states, and skips swimming, airborne, unsupported/kinematic creatures and unsafe destinations. It never directly damages a target and does not confer invulnerability. The native ZDO stores both the modifier and last successful shift, so owner migration preserves the cooldown. Recent shift receipts are cosmetic and use the current spectral departure/arrival contours and unboosted spatial rustle, scaled to the creature's actual model.

## Test manually (Debug Mode, single player/host or local native owner)

Aim at a living non-player creature and use `us_creature_modifier add shifted`; `status` and `remove` take the same `shifted` argument. Remote admins must own the targeted creature's native ZDO; the command never forcibly claims it. No visible creature name or other gameplay text has been added.

Check a normal greydwarf pursuing along a path around a wall, a deer fleeing along its own route, a troll (large collider), an unmodified creature, interrupted combat, obstructed terrain and the removal command. Check network ownership transfer, disappearance/reload, save/restart, and client effects on the test server with the same build installed for everyone. Flying and aquatic movement need separate validation before enabling air/water shifts.


## Presentation

The native enemy HUD name and current health fill use the registered primary
ability color (Shifted: Shift violet). The damage trail and original name,
health values, visibility, level and faction remain native. Removing the
modifier restores the original colors. HUD hooks are client-only.

Clairvoyance keeps creature filtering and faction fill; revision 7 of the depth
shader marks modified pixels in the shared point mask, then resolves angular
hidden artwork into a separate temporary texture only when a modified creature
is drawn. Its sharp triangular displacement has no soft blur or smooth pulse.
Revision 8 keeps exposed faction fill and the native model stable, but breaks
and displaces short angular pieces of the gold visible rim into nearby empty
pixels. This is resolved directly from the same point mask without a new pass
or texture. Ordinary creatures retain their revision 6 flowing style. Reduced
screen effects also reduce angular motion. Revision 6 remains functional with
ordinary outlines; revision 7 adds hidden angular artwork and revision 8 adds
visible fragments. See [shader build](CLAIRVOYANCE_DEPTH_STAGE1.md).


## Hunt knowledge and corpse presentation

An individual creature receives one permanent reward/receipt in its native ZDO
when the first known modifier is assigned. Existing tagged creatures get the
same reward once when observed by their owner. Removing/reapplying or adding a
second modifier cannot reroll or stack the reward. Existing saved awards stay
unchanged; previously unpriced tagged creatures use their current biome once.
The native spawn-point biome sets the fixed amount: Meadows 1, Black Forest 2,
Swamp 3, Mountains 4, Plains 5, Mistlands 6, Ashlands 7, Deep North 8; Ocean 5,
unknown/mixed 1. Debug passive animals are capped at 2; boss/tamed zero.
Health and stars no longer affect the award.

After each accepted anomaly closure, the server sends the frozen center and
seed with its existing one-use receipt. The character owner commits that
receipt, then immediately creates one bounded hunt from the locally loaded
native SpawnSystem tables (including standard mod additions). Only eligible
networked MonsterAI prefabs, not bosses, neutral Dvergr, player-spawned
entities, or passive animals, participate. Enabled rows must match current
biome, day/night, world keys, weather and normal native spawn-point checks.
Event-only persistent rows are excluded. The normal spawn clock, chance and
population cap are not modified; the batch uses relative spawn rates and the
native level roll, with each new actor tagged before its cost is deducted.
The budget is 3 times the closure-biome reward (3–24 knowledge); the hunt
prefers that biome, then allows safe adjacent-biome points fitting the
remaining budget. Position radius 40–100 m, 12 m separation, max 8 creatures
and 192 point attempts. No spawning inside player-base/NoMonsters areas or
too near players. An unavailable or obstructed site can produce a partial
batch; no delayed spawn zone, refund, retry, or recurring job is persisted.
The same receipt never spawns another batch. Like the existing owner-saved
anomaly system, this is not a durable cross-restart/anti-cheat transaction.
All peers must use the same build. Creatures from a completely separate
custom spawn system are not recruited unless also present in native spawn rows.

All closures start hunts independently of the private one-of-two rune choice
for unlearned abilities/modifiers. A completed catalog leaves hunts available.
The old direct 5–10 knowledge award is removed so there is no double currency payout.

Native death on the creature owner records one claim before ZDO destruction.
The recipient is the player whose real hit caused death, or the last player to
deal damage within 30 seconds if death has no attacker (e.g. burning/falling).
A different creature finishing the kill clears player credit. No reward for
unmodified mobs, unawakened players, or death with no recent player hit.
Server verifies the sender owns the creature ZDO and that flags, receipt
and reward match replicated metadata; then it routes a bounded 120-second
retry/ACK receipt to the identified character. Its local progression owner
commits reward and recent receipt history together. As with other Valheim
owner-simulated systems this is not an anti-cheat guarantee; an interrupted
connection before the server observes the creature metadata or receipt may
lose a pending award. No duplicate grant on the normal retry path.

The local Mark crossfades to the exact Trance knowledge icon for 1.85 seconds,
gently glimmers and emits the rising +amount; simultaneous receipts coalesce.
Hidden or unavailable Marks keep their visibility preference and show a
private numeric fallback. This also applies to the existing debug knowledge grant.

Native ragdoll removal keeps the original timer and loot. For marked corpses,
replace only native corpse destruction puff/sound prefab families with
contracting threads in the modifier palette, gold motes and a 1.8 s faded excerpt
of the existing trance whisper. Ordinary ragdolls and non-ragdoll death effects
remain native. Reduced effects and headless clients are supported.

Manual checks: close hidden/spatial anomalies in several biomes, compare the spawned batch budget, verify native and mod-added spawn rows, check a remote client and dedicated server, and ensure retransmitted receipts do not start a second hunt. Assign shifted to small and large monsters, verify balance and
+amount on kill, check poison/fall finishing and unmodified kills. Remove and
reapply before killing to verify frozen reward. Verify tamed/boss no reward,
corpse whisper and gold/violet helix at native loot drop time, ordinary corpse
unaltered. Test two network peers with different creature and character owners,
one receipt per kill, no loot loss. Debug command for receipt presentation:
`rus_debug fragments 3` (with existing debug permissions).
