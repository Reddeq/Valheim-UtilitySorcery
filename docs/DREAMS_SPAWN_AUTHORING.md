# Dreams: room showroom and authored spawn points

The showroom is a local development tool for the 12 ForestCrypt and 8 SunkenCrypt main templates in room catalog 3. Native endcaps remain outside the main authoring route. Geometry is instantiated from the same prepared, restored projection used by ordinary dreams, including its materials, decoration and colliders. Each room has a separate local landing outside its first portal; navigation does not alter the dungeon graph generator.

## Commands and authoring workflow

Enable UtilitySorcery `Progression.DebugMode` and use a local host or an administrator client. The existing `EnableDebugCommands` setting for run diagnostics is independent. Stand on stable ordinary-world ground, finish any dream/transition, then use:

```text
sorcery dream showroom forestcrypt
sorcery dream showroom sunkencrypt
sorcery dream showroom next
sorcery dream showroom prev
sorcery dream showroom goto <roomId>
sorcery dream showroom list
sorcery dream showroom exit
sorcery dream mark export
sorcery dream mark import
```

Exit the current gallery before opening the other theme. `list` prints stable room IDs, indices and marker counts. On navigation or placement/removal, the center notification shows the theme, room ID, room number and marker count.

Use an ordinary Hammer and select **Dream Spawn Marker** in Misc. It has no resource or station requirements. Native hammer preview and yaw rotation are retained. Placement is intercepted before native instantiation, statistics, skill credit, resource consumption and tool wear. The marker is not registered as a network prefab or persisted building piece. The menu receives an ephemeral known-name set; native discovery of this editor piece is suppressed so it cannot become an ordinary learned recipe.

Place on a room surface, aim at the crystal and press the normal Use key (E by default):

```text
Loot -> Enemy -> Merchant -> Craftsman -> Exit -> Loot
```

The existing object changes label and unlit color immediately, retaining its ID, local position and yaw. Holding Use does not repeat changes. The arrow displays the forward direction. Only a small trigger collider is used for interaction. Remove a marker with the hammer's usual demolition action; it updates the workspace and gives no resources. Ordinary construction and demolition by the showroom's local player are blocked for the session.

## Files and coordinate contract

All paths below are relative to the active BepInEx directory:

* Working autosave: `config/UtilitySorcery/Dreams/spawn_points.working.json`.
* Export and import: `config/UtilitySorcery/Dreams/spawn_points.json`.
* Repository production resource: `assets/dreams/spawn_points.json`, embedded as `UtilitySorcery.Dreams.SpawnPoints`.

Every edit validates and atomically replaces the working file before changing active data. Existing files receive a `.bak` backup. Import first validates the entire export file and commits a detached candidate. Bad input or a failed write retains the previous workspace. Reopening the tool or restarting the game loads the working autosave. An invalid working file is preserved and reported instead of silently replaced; an explicit import of a valid export can recover it while retaining the damaged working file as a backup.

```json
{
  "version": 1,
  "roomCatalogVersion": 3,
  "rooms": [
    {
      "id": "sunkencrypt_new_Room1",
      "markers": [
        { "id": "marker_example", "type": "Loot", "position": [2.1, -1.2, 3.4], "yaw": 90 }
      ]
    }
  ]
}
```

Example coordinates are illustrative, not approved spawn positions. IDs are stable within each room ID. The editor assigns GUID-based marker IDs. Positions and yaw are relative to the original room root, using inverse Transform operations. No rounding, common floor height, surface re-sampling or world-space gallery offset enters the catalog. Cardinal room rotation is applied mathematically at generation, including fractional Y values and arbitrary hammer yaw. Only yaw is needed because standard hammer rotation is around the vertical axis.

Validation rejects unsupported schema/geometry versions, missing or unknown rooms, endcaps, duplicate room IDs, duplicate marker IDs within a room, malformed IDs, unsupported types, nonfinite values, positions outside room bounds and yaw outside `[0,360)`. Canonical serialization sorts room IDs and marker IDs with ordinal ordering, without changing marker identity. A SHA-256 fingerprint identifies the exact canonical catalog revision; reordering JSON records does not change random selections.

## Production activation and generator 9

**The initial production resource is intentionally empty, as agreed for this implementation.** Editing/importing a local file never enables production generation. Until manually authored points are reviewed and copied into the repository resource followed by a rebuild, new dungeon floors continue to use generator 8 and its existing paused procedural loot. No guessed production positions are shipped.

Once the embedded production resource contains markers, new dungeon floors use generator 9. Planning has the existing bounded 24 attempts. Each candidate must contain at least two separate Exit positions and, on floor 1, at least two distinct Loot positions. Incomplete candidates are rejected before world geometry is constructed. A nonempty but insufficient production catalog fails generation rather than falling back to physical probes or making an incomplete floor. Authors should finish both themes before promoting a catalog.

* The NextFloor marker is selected among Exit candidates at the greatest graph depth from the entrance. Wake is selected from another available Exit position. Their positions must be at least one metre apart to leave separate interaction footprints. Rooms may differ.
* Exit positions, yaws, room indices, marker IDs, marker schema version and catalog fingerprint are saved in the layout. Their visual roots use those transforms without historical sideways offsets.
* Floor 1 reserves a food and a Meadows weapon slot before additional rolls. Additional loot retains the existing categories, category weights, tier probabilities, quantity limits and additional chance. Selection consumes distinct Loot positions; unused points remain empty.
* The existing optional encounter roll and stock generation are retained. Merchant and Craftsman select only their corresponding marker type; absent candidates omit that optional encounter. The selected position/yaw and marker ID are saved along with stock and transaction state.
* Loot, NPC and Exit selections have separate stable RNG salts. Enemy markers are serialized and available in the catalog but spawn no enemies. No monster tables, AI, waves or combat mechanics were added.
* Authored content is already placed when created. Generator 9 creates no measurement dungeon and performs no placement Raycast, CheckCapsule or CheckBox. Ordinary teleport readiness/support/clearance checks remain in place.

Previously saved floors use their stored data. Generators 1–8 retain their historical anchors, projections and content behavior; generator 8 is still reproducible independently of future activation of marker generation. New optional members are omitted from historical serialization. Loading saved generator 9 data validates the saved transforms without requiring the old marker catalog revision or rolling again. Pickups, sold offers, upgrades, request receipts, temporary inventory, checkpoints and rollback still use the existing systems.

## Session safety

The gallery is local geometry at height 8000, outside persistent dream regions at height 5000. It allocates no dream slot, ZDO or run. Opening is refused during a dream, pending request, teleport or unstable source position. A session disables ability casting; entering a dream through its potion, bed or run debug commands is blocked until return. Damage protection prevents gallery falls from killing the character. A fall below the room area returns to its landing.

Exit and disabling Debug initiate a protected native teleport to the recorded ordinary position and heading. Geometry remains until safe return is confirmed, then all gallery geometry and marker views are destroyed. If the original surface has disappeared, bounded nearby return targets and the existing start-location fallback are tried with protection retained. The logout/save-position hook projects the original position throughout the session, so a quit/crash does not save a gallery location. World teardown restores the original position and releases local geometry and resources. Debug-off also removes the hammer entry and refreshes a stale preview.

Navigation checks the already built local landing's support and capsule clearance before starting teleport. Its network sector need not be loaded yet: native teleport requests the destination, and completion still waits for network-area readiness and a safe supported position. This also applies when moving from the last column of one gallery row to the first column of the next.

## Verification and remaining manual checks

Run focused checks with the repository's local SDK or another .NET 8 SDK:

```text
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-spawn-points
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-preparation
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-economy
```

The new suite uses explicitly synthetic mathematical marker fixtures, never production authoring data. It exercises at least 1000 first-floor seeds per theme, deterministic output under reordered JSON, separate exits, guaranteed and optional loot, typed NPC placement, fractional-height rotations, save round trips, invalid imports and failed atomic writes. Historical layout, checkpoint, inventory and RPC persistence checks run alongside it. These tests verify managed code using the real referenced mod/game assemblies; they do not simulate Unity physics or hammer UI.

The in-game checks remain manual. Without changing an existing real run: open each gallery, verify all 12/8 main templates and restored decoration, navigate by next/prev/goto, place/rotate markers on floors and elevated dry surfaces, cycle all five types, remove one by hammer, export, restart and import. Check the ordinary inventory, skills, learned recipes and saved run before/after; toggle Debug off while editing and while teleporting; quit while inside and verify ordinary login position and no remaining network editor objects. After approving and embedding real points, test generation, both exits, a first-floor food/weapon, NPC stock, pickup, purchase/upgrade and reconnection. The game is not launched automatically by the authoring tool or tests.

No in-game playtest or Unity frame-time benchmark is claimed by the automated checks. Runtime placement removes the old geometry/probe work only for generator 9; historical pending content retains its original bounded resolver for compatibility. The showroom intentionally uses separate sections instead of a continuous dungeon or a new level-editor window.

Verification record for this implementation (2026-11-05):

* `--dream-spawn-points`: 2323 checks passed; synthetic first-floor seeds included 1000 SunkenCrypt and 1070 ForestCrypt, plus higher-floor and corruption/recovery cases. The seed block took 10696 ms including repeated deterministic generation and serialization; this is not a Unity runtime benchmark.
* `--dream-preparation`: 435 checks passed.
* `--dream-economy`: 12542 checks passed.
* `--dream-upgrades`: 12630 checks passed. The economy and upgrade groups overlap historical regression coverage.
* Localization validation: 0 errors, 0 warnings. Release rebuild: 0 errors, 2 existing MSB3277 reference-version warnings (`System.Net.Http`, `System.IO.Compression`).
* The standard `DeployToTestProfile` target completed and the output/profile DLL SHA-256 values matched. No game launch, live save modification or manual in-game verification was performed.
