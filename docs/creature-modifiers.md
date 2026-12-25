# Creature modifiers — experimental prototype

Ordinary creature prefabs remain unchanged. `CreatureModifierSystem.TrySet` sets or clears a stable modifier flag on the live creature's native ZDO, on its current owner only. Future spawn rules can call the same entry point; no automatic distribution is enabled in this prototype. The dormant Runic Bear and Runic Deer registration stays disabled.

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
Exposed geometry stays stable with a crisper edge; ordinary creatures retain
their revision 6 flowing style. Reduced screen effects also reduce angular
motion. An old revision 6 bundle remains functional, but only revision 7
provides the angular effect. See [shader build](CLAIRVOYANCE_DEPTH_STAGE1.md).


## Hunt knowledge and corpse presentation

An individual creature receives one permanent reward/receipt in its native ZDO
when the first known modifier is assigned. Existing tagged creatures get the
same reward once when observed by their owner. Removing/reapplying or adding a
second modifier cannot reroll or stack the reward. The health ladder uses actual
maximum health (including stars and other mods): <=50 = 1, <=150 = 2,
<=350 = 3, <=750 = 4, above 750 = 5. Native passive AnimalAI is capped at 2.
Bosses and tamed creatures have no reward. This is independent of future
anomaly spawn policy and its per-hunt budget; direct anomaly knowledge and
unlock rolls have not been changed.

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
private numeric fallback. This also applies to the current anomaly knowledge
reward and existing debug knowledge grant.

Native ragdoll removal keeps the original timer and loot. For marked corpses,
replace only native corpse destruction puff/sound prefab families with
contracting threads in the modifier palette, gold motes and a 1.8 s faded excerpt
of the existing trance whisper. Ordinary ragdolls and non-ragdoll death effects
remain native. Reduced effects and headless clients are supported.

Manual checks: assign shifted to small and large monsters, verify balance and
+amount on kill, check poison/fall finishing and unmodified kills. Remove and
reapply before killing to verify frozen reward. Verify tamed/boss no reward,
corpse whisper and gold/violet helix at native loot drop time, ordinary corpse
unaltered. Test two network peers with different creature and character owners,
one receipt per kill, no loot loss. Debug command for receipt presentation:
`rus_debug fragments 3` (with existing debug permissions).
