# Dream Entity Isolation (experimental)

Generic isolation for **networked Character entities**, independent of VikingsForHire.

## Mechanisms

1. A Harmony prefix on `ZDO.SetPosition(Vector3)` refuses attempts to move
   an already-observed, untagged foreign Character into the reserved dream grid.
   It requires a valid saved ordinary-world anchor: fresh ZDOs may not have
   been initialized yet, so their initial spawn is left intact for the server
   sweep. Player ZDOs and valid run-stamped creatures are exempt.
2. On the NPC's owner, `Character.CustomFixedUpdate` restores its Transform
   if a third-party teleport already moved it into the dream (including cases
   where the ZDO write was vetoed). Whenever possible, the guard retains the
   NPC's last observed ordinary position in its own ZDO.
3. The **server** scans reserved zones during an active/entering run every 2 s
   and immediately before `DreamFloorManager.CheckVacant`. This catches
   objects created at dream coordinates (no SetPosition call) and abandoned
   ZDOs whose Unity Character no longer exists. Only verified Character
   prefabs are evacuated; other blockers still fail closed.
4. The server restores the NPC's last ordinary position, falling back to the
   matching dream's recorded ordinary origin if no previous NPC anchor exists.
   The server moves the ZDO without stealing ownership, and sends a validated
   RPC to a connected remote owner to move its Unity instance as well.
   If no ordinary return point exists, it logs a warning and does **not**
   delete, overwrite or teleport the entity to arbitrary coordinates.
5. On world reset, only transient sampling/rate-limit dictionaries are cleared.

## Limits

- This covers `Character` objects using native ZDOs, **not** modded items,
  vehicles, or completely custom networking.
- Nonstandard historical allocations outside the current grid are not guarded.
- Mods that spawn NPCs directly in dreams may still briefly instantiate them
  before the next server sweep, or repeatedly attempt the forbidden transition.
- Native ZDO mutations from a different owner need in-game validation; neither
  local Unity state nor remote ownership is modified destructively.
- A stored ordinary-world position is not necessarily a traversable spot when
  world terrain has changed. Take backups before testing on valuable worlds.

## Log evidence (2026-11-18)

`[DreamRun] ... Foreign network object occupies reserved dream instance:
prefab=VNPC_Viking position=(-31.73, 5000.30, 38.42)`

The same test log shows `Spawned VNPC_Viking` twice while a dream run
was active. Thus a Character-only fixed-update guard was insufficient:
native ZDO-level creation/movement must be handled before floor occupancy.

## Tests

`dotnet run --project tests/FrameworkChecks.csproj -- --dream-isolation`

Requires the installed Valheim, BepInEx, Jotunn DLLs as project references.
Gameplay acceptance must cover: VikingsForHire following, NPC spawning while
in a dream, floor transitions, wake, respawn, dream resume, client ownership
migration and dedicated servers, plus other dream players and ordinary AI.

**This change has not yet been compiled or playtested in this environment.**
