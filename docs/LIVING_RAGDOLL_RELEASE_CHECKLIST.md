# Living ragdoll — P10 release acceptance

Status: code audit and defensive changes landed; actual Unity tests not yet performed for P10. Use the same exact build on server and every client. Do not mark checks passed on the basis of code review or the solo P9 log.

## 1. Build and automated checks

Close Valheim to avoid a locked plugin DLL. From the procedural-ragdoll branch:
```powershell
git pull
.\build.ps1 -RunChecks
```
Confirm localization, compilation and FrameworkChecks succeed. Confirm the startup marker `experiment p10.2-4 lifecycle budget and network loaded` and `native attack interruption hooks installed`. If hook installation fails, capture the complete exception; humanoid knockdowns fall back to normal force in this version. Confirm catalogue approximately 115/128 in the previous test mod set (catalogue depends on installed prefabs). Hen intentionally excluded.

## 2. Solo regression

- [ ] Greyling/Greydwarf: push/pull, recovery, normal damage and subsequent attacks.
- [ ] Skeleton/Charred: equipped items remain visible; no T-pose.
- [ ] StoneGolem, Ulv, Morgen, Barka, TrollFrost, Writhan: verify previously accepted behavior.
- [ ] Bat/Deathsquito, Ghost/Wraith, Gjall, FrostWisp: verify fall, recovery, native effects.
- [ ] Seeker, SeekerBrute, Tick, BonemawSerpent, BlobElite: no severe stretching, sinking or hovering regression.
- [ ] Start FrostTroll log attack or Gjall spit series, cast push/pull midway. No further projectiles from that attack after lock; already spawned projectiles remain. After recovery the NPC can attack again. Confirm `interrupted active attack`.
- [ ] Kill the NPC during physics and during recovery. Exactly one native death/loot event; no persistent temporary body, invisible NPC or exception.
- [ ] Save/exit or switch worlds with a knockdown active. Re-enter; no residual proxies, locks or permanently disabled AI.
- [ ] Toggle ExperimentalLivingRagdoll off during a knockdown, then on. All temporary visuals cleared; new casts work. Ordinary force remains available while disabled.
- [ ] Attempt boss, tamed creature, allied NPC, protected ward, and unsupported prefab. Existing targeting/permissions must remain unchanged.

## 3. Multiplayer

Use two players (A and B) on a hosted world and then a dedicated server. Capture both client logs and server log. Verify owner and observer messages refer to the same operation ID, and owner alone runs physics.
- [ ] A casts on locally owned NPC; B watches; reverse roles.
- [ ] A casts on NPC owned by B. Both see falling body and recovery; B can still damage/kill NPC.
- [ ] Death during either phase from the non-owner. Native corpse appears once, proxy removed on both peers.
- [ ] Owner leaves/disconnects or ownership migrates mid-session. Old proxy is terminated, native AI/visibility recover, no resumed stale session. Recast after immunity.
- [ ] Observer walks out of range / unloads; re-enters during valid session if feasible. No permanent hidden NPC and no late-frame recreation after End.
- [ ] Config disabled on server; no stranded owner/observer effects.
- [ ] Simultaneous casts on different NPCs; same target remains subject to existing immunity. No cross-session pose mixups.
- [ ] Verify ordinary telekinesis, native stagger, damage, loot and XP are unaffected.

## 4. Performance

Record baseline and comparable peak FPS/frame-time in the same scene with comparable creature count, then with simultaneous knockdowns (multiple players as needed). Compare 1, 4, 8 and as many as are practical up to admission limits. Record worst stalls and recovery after effects end. No invented measured threshold; inspect actual results before adjusting budgets.
- Owner admission: 16 rigs / 256 bodies.
- Observer admission: 32 rigs / 512 bodies (kinematic only).
- Server admission: 128 sessions / 2048 bodies.
- Owner snapshots: nominal 15 Hz. Pose payload is 20 + 28 * limb count bytes (plus 4 bytes for single-body squash and separate RPC envelope). This is an estimate, not measured bandwidth.
- Verify ordinary force fallback on admission decline; if receipt admission changes between permit and acceptance, explicit End restores the NPC.
- Track managed allocation / Unity Profiler if available. Confirm no growing persistent proxy count after repeated casts and world changes.

## 5. Release gate

- [ ] Resolve failures above; rerun regression.
- [ ] Bring current main changes into the experimental branch and repeat build/checks.
- [ ] Review config and user-facing documentation; retain admin kill switch.
- [ ] Validate same-build multiplayer and record results.
- [ ] Only then merge into main and package/publish via existing scripts.

At P9, the logs confirmed 57 native + 58 procedural registered prefabs; no remote observers were present. That is not multiplayer acceptance evidence.
