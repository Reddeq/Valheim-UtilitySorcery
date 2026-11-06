# Dreams: room showroom and authored spawn points

The showroom is a local development tool for room catalog 3: ForestCrypt has 12 ordinary rooms followed by all 3 endcaps (15 sections), and SunkenCrypt has 8 ordinary rooms followed by all 5 endcaps (13 sections). Endcaps are appended in ID order, retaining existing ordinary-room indices. Geometry is instantiated from the same prepared, restored projection used by ordinary dreams, including its materials, decoration and colliders. Each section has a separate local landing outside its first portal; navigation does not alter the dungeon graph generator.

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

Place on a room surface, aim at the crystal and briefly press/release the normal Use key (E by default):

```text
Loot -> Enemy -> Merchant -> Craftsman -> Exit -> Loot
```

Holding Use for half a second opens a small type-selection menu without first cycling the marker. Select any combination of the five types and apply; the last selected type cannot be unchecked. Cancel/Escape discards the draft. A short press returns to a single type, advancing from the first type in canonical cycle order. The existing object updates its slash-separated label and primary unlit color while retaining its ID, local position and yaw. The arrow displays the forward direction. Only a small trigger collider is used for interaction. Remove a marker with the hammer's usual demolition action; it updates the workspace and gives no resources. Ordinary construction and demolition by the showroom's local player are blocked for the session. The menu closes on Debug-off, marker removal, navigation and world teardown, and does not pass its closing click to the hammer.

## Files and coordinate contract

All paths below are relative to the active BepInEx directory:

* Working autosave: `config/UtilitySorcery/Dreams/spawn_points.working.json`.
* Export and import: `config/UtilitySorcery/Dreams/spawn_points.json`.
* Repository production resource: `assets/dreams/spawn_points.json`, embedded as `UtilitySorcery.Dreams.SpawnPoints`.

Every edit validates and atomically replaces the working file before changing active data. Existing files receive a `.bak` backup. Import first validates the entire export file and commits a detached candidate. Bad input or a failed write retains the previous workspace. Reopening the tool or restarting the game loads the working autosave. An invalid working file is preserved and reported instead of silently replaced; an explicit import of a valid export can recover it while retaining the damaged working file as a backup.

```json
{
  "version": 2,
  "roomCatalogVersion": 3,
  "rooms": [
    {
      "id": "sunkencrypt_new_Room1",
      "markers": [
        { "id": "marker_example", "types": ["Merchant", "Craftsman", "Exit"], "position": [2.1, -1.2, 3.4], "yaw": 90 }
      ]
    }
  ]
}
```

Example coordinates are illustrative, not approved spawn positions. IDs are stable within each room ID. The editor assigns GUID-based marker IDs. Positions and yaw are relative to the original room root, using inverse Transform operations. No rounding, common floor height, surface re-sampling or world-space gallery offset enters the catalog. Cardinal room rotation is applied mathematically at generation, including fractional Y values and arbitrary hammer yaw. Only yaw is needed because standard hammer rotation is around the vertical axis.

Schema 1 records with a single `type` load as a one-element `types` array without reauthoring. Opening an old workspace does not rewrite it; the next successful edit/export writes schema 2. Validation rejects empty or duplicate type arrays, unknown types, simultaneous `type` and `types`, unsupported schema/geometry versions, missing or unknown templates, duplicate IDs, nonfinite values, positions outside authoring bounds and yaw outside `[0,360)`. Endcaps accept every existing marker type and type combination, using the same placement, editing and export/import workflow as rooms. Ordinary-room bounds are unchanged. Thin endcaps use their portal width on a zero-sized horizontal axis for authoring only, so points on the wall surface are accepted without altering native geometry or placement bounds. Canonical serialization sorts template IDs, marker IDs and allowed types, without changing marker identity. A SHA-256 fingerprint identifies the exact canonical catalog revision; reordering JSON records or type arrays does not change random selections.

Generator 13 reads markers from both placed ordinary rooms and selected endcaps, including the ForestCrypt shelf's Loot/Exit marker. Endcaps retain their closure role and are not added to the dungeon room-selection pool. An attached endcap shares its parent room's start/NPC reservation. See [current population rules](DREAMS_GENERATOR13.md).

## Production activation and generator 12

The production resource contains the updated ForestCrypt gallery export from the Test profile: ten template records, 72 markers with 20 Loot, 50 Enemy, two Merchant, two Craftsman and ten Exit assignments. Shared points retain every authored type, ID, position and yaw. All seven ForestCrypt room templates have authored content; unmarked corridors remain empty. Editing/importing a local file still cannot replace the embedded resource.

New dungeon floors use generator 13 and the explicit ForestCrypt-only theme policy: initially 18–30 rooms/corridors with a 12–18-transition main route, expanding when enemy-marker capacity is insufficient. Entry selects an Enemy marker in any placed ordinary room; that room excludes NPCs, enemies and exits while permitting other Loot markers. NPC rooms are exclusive. Both exits prefer distant routes from the actual player start. Enemy marker chance grows with depth and the initial population is at least the floor number. SunkenCrypt remains available for editing and historical saved layouts. Planning has 96 bounded data-only attempts and backtracking, with a 256-room resource guard in the existing reserved area. Insufficient candidates fail before world geometry is constructed, without physical probes or guessed positions. See [generator 13 rules and validation](DREAMS_GENERATOR13.md).

* The NextFloor marker is selected at the greatest graph depth among feasible Exit pairs that leave enough mandatory Loot slots. Wake uses the other available Exit position. Their positions must be at least one metre apart to leave separate interaction footprints. Rooms may differ.
* Exit positions, yaws, room indices, marker IDs, marker schema version and catalog fingerprint are saved in the layout. Their visual roots use those transforms without historical sideways offsets.
* NPC selection reserves its whole room before loot/enemy placement, prefers rooms without exits and yields to first-floor guarantees. Its optional roll, stock, payment and upgrades retain the existing rules.
* Floor 1 reserves cooked food and a Meadows weapon on distinct Loot markers, preferring early graph depths. Additional loot retains category weights, tier probabilities, budget and chance; unused markers remain empty.
* NPC, loot, enemy occupancy, enemy species, exit anchors and exit visuals use separate RNG streams. Greyling and Neck use native network AI. Start-room and NPC-room Enemy markers are excluded.
* The selected exit models and complete final content are persisted. See [enemy probabilities, death receipts and decorative exit catalog](DREAMS_POPULATION.md).
* A marker may allow multiple categories, but allocation consumes it once: Exit, optional NPC room, required loot, extra loot, then enemies. NPC cannot reuse an exit; loot/enemies cannot reuse any earlier reservation. Saved generator 11 content rejects duplicate marker identities across categories, even if positions differ. See [multi-purpose rules and compatibility](DREAMS_MULTI_MARKERS.md).
* Authored content is already placed when created. Generators 9–12 create no measurement dungeon and perform no placement Raycast, CheckCapsule or CheckBox. Ordinary teleport readiness/support/clearance checks remain in place.

Previously saved floors use their stored data. Generators 1–11 retain their historical sizes, entry rooms, anchors, models, projections and content behavior. Saved authored data validates without requiring its old marker catalog or rolling again. Pickups, sold offers, upgrades, request receipts, temporary inventory, checkpoints and rollback still use the existing systems. Generator 10 keeps content schema 2 and marker schema 1; generators 11 and 12 use content schema 3 and marker schema 2. Decorative exit payloads remain compatible.

## Session safety

The gallery is local geometry at height 8000, outside persistent dream regions at height 5000. It allocates no dream slot, ZDO or run. Opening is refused during a dream, pending request, teleport or unstable source position. A session disables ability casting; entering a dream through its potion, bed or run debug commands is blocked until return. Damage protection prevents gallery falls from killing the character. A fall below the room area returns to its landing.

Exit and disabling Debug initiate a protected native teleport to the recorded ordinary position and heading. Geometry remains until safe return is confirmed, then all gallery geometry and marker views are destroyed. If the original surface has disappeared, bounded nearby return targets and the existing start-location fallback are tried with protection retained. The logout/save-position hook projects the original position throughout the session, so a quit/crash does not save a gallery location. World teardown restores the original position and releases local geometry and resources. Debug-off also removes the hammer entry and refreshes a stale preview.

Navigation checks the already built local landing's support and capsule clearance before starting teleport. Its network sector need not be loaded yet: native teleport requests the destination, and completion still waits for network-area readiness and a safe supported position. This also applies when moving from the last column of one gallery row to the first column of the next.

## Verification and remaining manual checks

Run focused checks with the repository's local SDK or another .NET 8 SDK:

```text
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-spawn-points
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-multi-markers
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-preparation
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --dream-economy
```

The marker-editor suite uses explicitly synthetic mathematical fixtures and 1000 ForestCrypt first floors. The separate `--dream-population` suite uses the real production export on 1000 seeds at each of seven depths. Both test reordered JSON, transforms, exits, typed NPC placement and save round trips. Editor checks also cover invalid imports and failed atomic writes. Historical layout, checkpoint, inventory and RPC checks use real referenced assemblies; these tests do not simulate Unity physics or hammer UI.

The in-game checks remain manual. Without changing an existing real run: open each gallery, verify all 15 ForestCrypt / 13 SunkenCrypt sections including endcaps and restored decoration, navigate by next/prev/goto, place/rotate markers on floors and elevated dry surfaces, cycle all five types, remove one by hammer, export, restart and import. Check the ordinary inventory, skills, learned recipes and saved run before/after; toggle Debug off while editing and while teleporting; quit while inside and verify ordinary login position and no remaining network editor objects. After approving and embedding real room points, test generation, both exits, a first-floor food/weapon, NPC stock, pickup, purchase/upgrade and reconnection. The game is not launched automatically by the authoring tool or tests.

No in-game playtest or Unity frame-time benchmark is claimed by the automated checks. Authored placement avoids the old geometry/probe work for generators 9–11; historical pending content retains its original bounded resolver for compatibility. The showroom intentionally uses separate sections instead of a continuous dungeon or a new level-editor window.

Verification record for this implementation (2026-11-05):

* `--dream-spawn-points`: 2323 checks passed; synthetic first-floor seeds included 1000 SunkenCrypt and 1070 ForestCrypt, plus higher-floor and corruption/recovery cases. The seed block took 10696 ms including repeated deterministic generation and serialization; this is not a Unity runtime benchmark.
* `--dream-preparation`: 435 checks passed.
* `--dream-economy`: 12542 checks passed.
* `--dream-upgrades`: 12630 checks passed. The economy and upgrade groups overlap historical regression coverage.
* Localization validation: 0 errors, 0 warnings. Release rebuild: 0 errors, 2 existing MSB3277 reference-version warnings (`System.Net.Http`, `System.IO.Compression`).
* The standard `DeployToTestProfile` target completed and the output/profile DLL SHA-256 values matched. No game launch, live save modification or manual in-game verification was performed.
