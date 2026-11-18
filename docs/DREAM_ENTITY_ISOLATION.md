# Dream Entity Isolation (prototype)

Universal **Character-level** guard for follower/creature mods. No VikingsForHire
dependency, no NPC command changes, no un-taming, deletion or ownership transfer.

- Only network owners write NPC coordinates. Ordinary-world positions of nearby
  Characters are sampled into `reddeq.utilitysorcery.zdo.dream.last_ordinary_position.v1`
  when moving at least 3m, no faster than every 0.75s. A synchronous snapshot
  occurs before entering a dream if the local peer owns the creature.
- On `Character.CustomFixedUpdate`, a foreign Character crossing the allocator's
  dream slot grid at 5000m is returned to its own stored ordinary-world position.
  A valid `DreamSpawnScope` stamp exempts generated dream enemies and creatures.
  Players are always exempt.
- If the NPC's anchor is unavailable, use the ordinary origin of the matching
  dream from local run or authoritative server journal. If neither exists,
  **do not guess** a position or delete the NPC. Warn once every ten seconds.
- Reset volatile sample throttles on world change; leave persisted ZDO data intact.

## Scope and limitations

This guards *networked Characters*, not all possible foreign GameObjects,
items, vehicles or custom networking protocols. A mod that continuously
teleports a follower after each fixed-update may cause repeated corrections.
Unusual historical dream regions at nonstandard altitudes are not covered.
Ownership migration and dedicated-server behavior require actual game tests.

Automated policy/geometry checks:
`dotnet run --project tests/FrameworkChecks.csproj -- --dream-isolation`
(requires locally installed game assemblies).

## Manual verification

With VikingsForHire and UtilitySorcery on all peers: hire NPCs; enter a
dream beside them; check no companions in the dream; change floors; wake;
verify original NPCs remain alive, owned, equipped and able to follow.
Then test multiplayer/dedicated server, remote AI owner, repeated teleports,
disconnect/rejoin, resume after restart, NPCs outside snapshot range and
independent dreams. Test normal dream enemy AI, merchants/craftsmen and saves.

**No in-game integration test has been run for this commit.**
