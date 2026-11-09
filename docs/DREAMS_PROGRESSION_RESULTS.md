# Dreams progression — validation record

This records the initial progression implementation. Follow-up inventory/arena fixes and their current deployment are recorded in [DREAMS_RUNTIME_FIXES.md](DREAMS_RUNTIME_FIXES.md).

Date: 2026-11-08. Branch: `dreams`. No commits, merge or push were performed.

Implemented: physical inventory fragment item with server-journal manual pickup objects, one-time death/reward transactions, milestone floor progression, sequential saved waves, Eikthyr/Elder, server exit gating, T1–T5 tables and ordered external patches.

## Automated verification

| Command / area | Result |
|---|---|
| `--dream-progression` | Passed 5545 checks |
| `--dream-pickup` | Passed 101 checks |
| `--dream-economy` | Passed 12486 checks |
| `--dream-population` | Passed 176 checks |
| `--dream-upgrades` | Passed 12574 checks |
| `--dream-wake` | Passed 136 checks |
| Localization | English/Russian: 215 keys each; 0 errors, 0 warnings |
| Release build | Passed; 0 errors, 2 pre-existing MSB3277 warnings |
| `git diff --check` | Passed |

Counts overlap because existing suites invoke shared regression checks. The progression suite includes 4000 actual seeded loot generations and the floor 1–20 challenge sequence over ten seeds. The population suite aggregates additional thousand-seed batches. At floor 9, 99/1000 seeds produced a next-tier find; the default chance is 10%. The fragment chance check produced 2011/10000 successful rolls for floor 20.

The two build warnings concern existing System.Net.Http and System.IO.Compression dependency version conflicts; the same warnings occur in the pre-change build logs. No new C# warnings were introduced. Local detailed logs remain under ignored `.tools/` paths.

All newly configured vanilla loot prefab names, Crystal, Eikthyr and gd_king were audited against installed Valheim resource manifests/assets. The boss component audit confirms native Humanoid, MonsterAI and CharacterDrop. Native coroutine/owner signatures were checked against the installed game assembly.

## Initial local deployment

`DeployToTestProfile` completed. The built and installed UtilitySorcery.dll files have identical SHA-256:

`DDB22C806785BFA3E8FE9F5F1D880477A0D71115619D4D89B5DBB46678851CF2`

Both deployed dreams.json translations match the source files byte for byte. Build.local.props and its TestProfilePluginPath were preserved. Profile configuration, saves and dependency binaries were not changed.

## In-game verification

Not performed. The user explicitly took responsibility for local and dedicated-server in-game checks. No game was launched. Automated logic and assembly-contract checks do not establish live boss AI, animations, arena navigation, ownership transfer or disconnect timing. The manual acceptance cases are listed in DREAMS_PROGRESSION.md.

## Remaining content / explicit choices

- The Elder reward remains `null` (no configured fragment reward); no later-boss balance was invented.
- Floors 21+ need boss rows at 30/40/50, further rewards and biome-specific wave composition/playtesting. T3–T5 loot tables and the data extension mechanisms are implemented.
- A missing configured boss or mandatory prefab stops the operation with a diagnostic.
- Fragments use the permitted special manual-pickup-object option, rather than independent native ItemDrop ZDOs, to keep pickup and inventory persistence atomic.
- Old test runs receive no migration; permanent progression and ordinary-character recovery mechanisms are retained.

## Changed files

- `README.md`
- `ReddeqsUtilitySorcery.csproj`
- `Translations/English/dreams.json`
- `Translations/Russian/dreams.json`
- `assets/dreams/challenges.json`
- `assets/dreams/loot.json`
- `docs/DREAMS_PROGRESSION.md`
- `docs/DREAMS_PROGRESSION_RESULTS.md`
- `src/Core/SorceryPrefabIds.cs`
- `src/Core/SorceryRpcIds.cs`
- `src/Dreams/DreamArenaBuilder.cs`
- `src/Dreams/DreamAuthoredContent.cs`
- `src/Dreams/DreamContentTransactions.cs`
- `src/Dreams/DreamContentView.cs`
- `src/Dreams/DreamDungeonBuilder.cs`
- `src/Dreams/DreamEncounter.cs`
- `src/Dreams/DreamEnemyCatalog.cs`
- `src/Dreams/DreamEnemyLedger.cs`
- `src/Dreams/DreamEnemyRuntime.cs`
- `src/Dreams/DreamFloorContent.cs`
- `src/Dreams/DreamFloorManager.cs`
- `src/Dreams/DreamFragments.cs`
- `src/Dreams/DreamItemBoundary.cs`
- `src/Dreams/DreamLootCatalog.cs`
- `src/Dreams/DreamLootPatches.cs`
- `src/Dreams/DreamPersistence.cs`
- `src/Dreams/DreamPickupFeedback.cs`
- `src/Dreams/DreamPotion.cs`
- `src/Dreams/DreamProgression.cs`
- `src/Dreams/DreamRewardService.cs`
- `src/Dreams/DreamRun.cs`
- `src/Dreams/DreamRunManager.cs`
- `src/Dreams/DreamRunRules.cs`
- `src/Dreams/DreamRunServer.cs`
- `src/Dreams/DreamRunUI.cs`
- `src/Dreams/DreamSpawnScope.cs`
- `src/Localization/SorceryLocalizationKeys.cs`
- `tests/DreamArenaChecks.cs`
- `tests/DreamLootChecks.cs`
- `tests/DreamPersistenceChecks.cs`
- `tests/DreamPickupFeedbackChecks.cs`
- `tests/DreamPopulationChecks.cs`
- `tests/DreamProgressionChecks.cs`
- `tests/DreamSpawnPointChecks.cs`
- `tests/DreamWakeChecks.cs`
- `tests/Program.cs`
- `tools/AuditDreamContentAssets.py`
