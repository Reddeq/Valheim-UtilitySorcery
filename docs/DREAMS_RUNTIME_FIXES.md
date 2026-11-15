# Dreams inventory and arena runtime fixes

2026-11-08, branch `dreams`. No commits or merge performed.

The Test profile's saved run backup still contained `BoarJerky` and `ArmorRagsLegs` in physical row 6 of an 8×6 inventory. AzuExtendedPlayerInventory 2.6.6 exposes four ordinary rows; additional rows back equipment/quick slots and include cells absent from the ordinary grid. Detached server inventories used vanilla bottom-first placement without AzuEPI's live-player placement hooks. The player's item-discovery state was not the cause.

The dream snapshot now records ordinary loot-row capacity. The existing transaction inventory binds that capacity, and its FindEmptySlot interceptor restricts new stacks to ordinary cells while preserving native ordering and stacking. Full ordinary rows reject the transaction rather than consuming a find into hidden space. Invalid hidden positions are relocated when installing or resuming a dream inventory; valid equipment/quick-slot positions and ordinary inventory backups are preserved. If relocation has no room, installation fails with the checkpoint retained. This does not refund items from already completed runs or edit save files.

Arena AI now targets its own run's living player immediately after combat/geometry readiness, on the native AI owner. The position is maintained across normal target updates; native attack sight checks remain active. A synchronized arena tag propagates through floor creation, object restoration and spawn scopes. Update 2026-11-14: mutual targeting/damage is now rejected between all dream enemies, including ordinary dungeons and different native factions. The former dungeon exception allowed the reported faction fights. Ordinary-world faction rules remain native.

The log does not identify the cause of each previously observed enemy death. Greyling and Neck prefabs were checked in the installed resources: both use faction 2, but the previous damage guard still allowed incidental enemy-to-enemy hits inside a run. That path is now blocked on every dream floor; no claim of reproducing the reported deaths in a running game is made.

Verification:

- `--dream-runtime-fixes`: 65 checks passed, including actual Valheim Inventory construction, native bottom-first placement, food/armor insertion and stacking, the production slot interceptor, full-grid rejection, hidden-cell recovery, preserved equipment slots, metadata round trips and AI/optional-adapter assembly contracts.
- `--dream-transition`: 8 checks passed.
- Release build succeeded; only the two existing MSB3277 dependency-version warnings remain.
- The successful build was deployed with DeployToTestProfile; built/deployed DLL hashes were checked for equality.
- No in-game checks or game launches were performed; these remain with the user.

Implementation files: DreamInventoryPlacement.cs, DreamCharacterState.cs, DreamCharacterContext.cs, DreamContentTransactions.cs, DreamItemBoundary.cs, DreamEnemyRuntime.cs, DreamFloorManager.cs, DreamSpawnScope.cs and SorceryZdoKeys.cs. Focused regressions are in DreamRuntimeFixChecks.cs.

## Update 2026-11-14

The enemy-pair guard now rejects dream-enemy pairs on every floor, before native faction targeting or damage. Floor 5 adds Boar and the two Meadows skeleton variants to its 3/4/5-creature waves and awards 10 collectible completion fragments. Floor 10 awards 20. Later wave scaling and existing saved challenges retain their previous values; see DREAMS_PROGRESSION.md.

Release built and deployed to Test; built/installed DLL SHA-256 hashes match. `--dream-wave-rewards` passed 54 checks, `--dream-runtime-fixes` 64, and `--dream-challenges` 1505. The additional `--dream-pickup` run stopped at the pre-existing DreamPersistenceChecks assertion requiring a direct TransitionProtected call from Drop.Prefix: the current code delegates to CanDrop, which calls that guard. That unrelated assertion and runtime path were not changed. The two existing MSB3277 dependency warnings remain. No game was launched.

## Fragment pickup and native broken durability (2026-11-14)

The latest Test log repeatedly records `Invalid or foreign dream transaction item`
from `DreamContentTransactions.Decode` during fragment inventory validation. The
generic error does not identify the individual rejected item. The accepted floor-9
checkpoint contains a SpearFlint at quality 4 with 0.31 durability. Installed native
`Attack.DoMeleeAttack` and `Humanoid.DrainEquipedItemDurability` subtract wear without
clamping it to zero; negative durability is therefore a valid broken-item state.
The transaction decoder previously rejected every negative durability value, leading
to the normal error response and safe return on pickup/checkpoint.

The decoder now normalizes finite negative durability on wearing items to zero in
its detached inventory. It retains stack, slot, quality and RunId checks, rejects
NaN/infinity and negative durability on non-wearing items, and does not disable
native wear or repair anything for free. Accepted checkpoints and the user's save
files were inspected read-only; no manual archive mutation or migration is required.
Pricing and duplicate repairs are documented in DREAMS_BALANCE_2026_11.md.

Verification: `--dream-repairs` passes 25 checks (including exact whole-coin rounding,
quality-adjusted prices, native negative wear, in-place duplicate upgrade/repair and
metadata preservation); `--dream-pickup` passes 101. The broader `--dream-upgrades`
run passed 12,727 checks before the known stale assertion requiring a direct
`TransitionProtected` call from `Drop.Prefix`. That assertion now follows the actual
`Drop.Prefix → CanDrop → TransitionProtected` delegation; the affected pickup and
persistence subset was rerun successfully without repeating the thousand-seed sweep.
Localization validation reports zero errors/warnings. Release deploys through
`DeployToTestProfile`; DLL and both translations match their Test-profile copies.
Only the two existing MSB3277 warnings remain. The game was not launched.

Manual acceptance: break a weapon, pick up a death fragment, resume the same floor;
buy and pick up duplicates below/at maximum quality with a full inventory; ensure a
pristine maximum duplicate is rejected without payment or consumption. Open Repair, check
prices against current quality/wear, repair equipped and unequipped gear, try too
few Coins, and reconnect/retry an accepted operation to check its receipt.

## Stale selected ammunition cache (2026-11-15)

The latest Test log records two automatic returns from floor 8 (08:05:28 and
08:06:16): `Equipment references an item outside its character inventory` in
`DreamCharacterContext.Slot → Capture → Checkpoint → Update`. The failing DLL's
MVID was matched to the installed profile. Its Capture offset `0x01f6` is exactly
the ammunition-slot capture, not either hidden-hand slot. Recovery's second
checkpoint failed for the same reason. No merchant projection exception appears
at these events.

The server journal was inspected read-only: the saved floor is 8, its encounter
kind is Campfire (2), and it has no merchant offers. Its last accepted ammo slot
is (1,3), containing one ArrowFire. This further rules out shelf rendering on that floor as the direct fault;
it does not establish when the stale reference first arose.

Installed `Humanoid.GetAmmoItem` returns its cached `m_ammoItem` without checking
inventory membership. Native `Attack.UseAmmo` explicitly checks membership,
discards stale selections and falls back to inventory ammunition. A removed or
replaced stack can therefore legitimately leave a stale cached ItemData reference.
The log does not identify which action first removed/replaced that instance;
it does not establish a merchant purchase as the trigger. Decorative shelf models
do not become inventory items or assign the player's ammunition selection.

Capture now uses `AmmoSlot` only for this optional native cache: a still-present
instance records its current coordinates; an absent instance records no ammo
selection. It never substitutes another item occupying the same cell, modifies
the live cache, creates ammunition, or changes inventory contents. Both hidden-hand
references still use strict Slot validation. Save format, transactions, shop
visuals and manually stored checkpoints are unchanged; no migration is required.

Verification: `--dream-ammo-slot` passes 11 focused checks using the real native
Inventory, including partial/final stack consumption, a replacement instance in
the same cell, moved stacks, read-only capture and strict hidden-hand rejection.
`--dream-pickup` passes 101 regression checks. Release built with only the two
existing MSB3277 warnings and deployed through DeployToTestProfile; source and
Test-profile DLL SHA-256 hashes match. The Valheim session itself has not been
rerun. Manual check: consume or remove selected arrows, wait for the periodic
checkpoint on the saved floor, buy/pick up an item with ammunition selected, then
suspend/resume and advance a floor. No stale-ammunition checkpoint exception should
occur; remaining ammo must still be selectable through native controls.

## Next-floor ready and delayed network position (2026-11-15)

The Isekaiheim_Test log records successful first-floor entry and creation of
floor 2 (seed 845459752), followed by `Ready rejected outside accepted entry
target`. No item-boundary exception accompanies this return. The old diagnostic
combined checkpoint and network-position failures and omitted their coordinates,
so it cannot establish which position was wrong or name a conflicting mod.

The installed ValheimCommunityPatch 0.46.0 has `Fix Loading Screen Wait` enabled.
Its actual LoadingWaitPatch IL reduces the native arrival minimum from eight
seconds to two for a host/confirmed destination. Native Player.UpdateTeleport
also first moves the transform after two seconds; completion can therefore occur
before the next network-transform publication. ValheimPlus's separate
`disableEightSecondTeleport` option is false in this profile. Delayed network
position is a supported explanation, not a confirmed attribution of this run.

Server ready validation now distinguishes the two positions. A checkpoint outside
the accepted entry still receives an error. If only the native player ZDO is
outside, no reply/commit/combat grant is sent; the existing pending request retries
until both checks pass or normal client/server transition timeouts recover safely.
The entry radius, identity, root, sequence, checkpoint, region and inventory checks
remain unchanged. Diagnostics include checkpoint/network/target coordinates, with
network-wait warnings limited to once per five seconds per server instance.
No protocol or persisted format changes were made.

Verification: Release built with zero errors and the two existing MSB3277 warnings.
`--dream-loading` passes 241 checks and `--dream-item-boundary` passes 160. New
checks cover stale/current position conditions and inspect the shipped server IL
for retry without error/commit, immediate invalid-checkpoint rejection and bounded
diagnostics. These are managed/IL checks, not an in-game reproduction with the
full mod pack. The standard DeployToTestProfile target installed the build in
Test and, with a command-line destination override, Isekaiheim_Test. Build, tested
and both deployed DLLs share SHA-256
`11441721D60F5E9822B1374FA9A047E16526AC60830FAB219F609148D5860DD6`.
Build.local.props and profile settings/saves/dependency binaries were not changed.
Manual check: restart the compatibility profile and descend to floor 2 with its
current loading mods enabled. If ready still fails, use the new coordinate
diagnostic to distinguish a stale network position from a wrong checkpoint target.
