# Creature modifiers — experimental prototype

Ordinary creature prefabs remain unchanged. `CreatureModifierSystem.TrySet` sets or clears a stable modifier flag on the live creature's native ZDO, on its current owner only. Future spawn rules can call the same entry point; no automatic distribution is enabled in this prototype. The dormant Runic Bear and Runic Deer registration stays disabled.

Shifted uses the sensed target already chosen by native AI. Combat creatures may retreat when close or approach from a distance; alerted animals only flee. It uses an eight-metre maximum shift and ten-second shared cooldown, preserves normal attack/stagger/telekinesis states, and skips swimming, airborne, unsupported/kinematic creatures and unsafe destinations. It never directly damages a target and does not confer invulnerability. The native ZDO stores both the modifier and last successful shift, so owner migration preserves the cooldown. Recent shift receipts are cosmetic and use the current spectral departure/arrival contours and unboosted spatial rustle, scaled to the creature's actual model.

## Test manually (Debug Mode, single player/host or local native owner)

Aim at a living non-player creature and use `us_creature_modifier add shifted`; `status` and `remove` take the same `shifted` argument. Remote admins must own the targeted creature's native ZDO; the command never forcibly claims it. No visible creature name or other gameplay text has been added.

Check a normal greydwarf (close retreat and pursuit), a deer (flee only), a troll (large collider), an unmodified creature, interrupted combat, obstructed terrain and the removal command. Check network ownership transfer, disappearance/reload, save/restart, and client effects on the test server with the same build installed for everyone. Flying and aquatic movement need separate validation before enabling air/water shifts.
