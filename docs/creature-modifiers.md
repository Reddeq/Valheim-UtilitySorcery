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
