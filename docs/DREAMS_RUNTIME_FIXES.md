# Dreams inventory and arena runtime fixes

2026-11-08, branch `dreams`. No commits or merge performed.

The Test profile's saved run backup still contained `BoarJerky` and `ArmorRagsLegs` in physical row 6 of an 8×6 inventory. AzuExtendedPlayerInventory 2.6.6 exposes four ordinary rows; additional rows back equipment/quick slots and include cells absent from the ordinary grid. Detached server inventories used vanilla bottom-first placement without AzuEPI's live-player placement hooks. The player's item-discovery state was not the cause.

The dream snapshot now records ordinary loot-row capacity. The existing transaction inventory binds that capacity, and its FindEmptySlot interceptor restricts new stacks to ordinary cells while preserving native ordering and stacking. Full ordinary rows reject the transaction rather than consuming a find into hidden space. Invalid hidden positions are relocated when installing or resuming a dream inventory; valid equipment/quick-slot positions and ordinary inventory backups are preserved. If relocation has no room, installation fails with the checkpoint retained. This does not refund items from already completed runs or edit save files.

Arena AI now targets its own run's living player immediately after combat/geometry readiness, on the native AI owner. The position is maintained across normal target updates; native attack sight checks remain active. A synchronized arena tag propagates through floor creation, object restoration and spawn scopes. Arena enemies reject mutual targeting/damage, including incidental friendly hits. Ordinary dungeon rules retain their previous behavior.

The log does not identify the cause of each previously observed enemy death. Greyling and Neck prefabs were checked in the installed resources: both use faction 2, but the previous damage guard still allowed incidental enemy-to-enemy hits inside a run. That path is now blocked on arenas; no claim of reproducing the reported deaths in a running game is made.

Verification:

- `--dream-runtime-fixes`: 65 checks passed, including actual Valheim Inventory construction, native bottom-first placement, food/armor insertion and stacking, the production slot interceptor, full-grid rejection, hidden-cell recovery, preserved equipment slots, metadata round trips and AI/optional-adapter assembly contracts.
- `--dream-transition`: 8 checks passed.
- Release build succeeded; only the two existing MSB3277 dependency-version warnings remain.
- The successful build was deployed with DeployToTestProfile; built/deployed DLL hashes were checked for equality.
- No in-game checks or game launches were performed; these remain with the user.

Implementation files: DreamInventoryPlacement.cs, DreamCharacterState.cs, DreamCharacterContext.cs, DreamContentTransactions.cs, DreamItemBoundary.cs, DreamEnemyRuntime.cs, DreamFloorManager.cs, DreamSpawnScope.cs and SorceryZdoKeys.cs. Focused regressions are in DreamRuntimeFixChecks.cs.
