# Dreams v0.2 — audit and implementation
Native audit uses the installed Valheim DLLs, Jötunn 2.30.2 and the actual SoftRef manifests/bundles. No guessed room APIs or downloaded assets.

## Choice
DungeonGenerator owns static placed/open room lists, global Unity Random, vanilla room spawning, doors/endcaps and soft-reference lifetime. Calling it on an isolated instance does not isolate those side effects. Jötunn DungeonManager.GetRoom returns registered CustomRoom entries, not arbitrary native soft references. CustomRoom registration would also add geometry to ordinary generation. Use a small server-only graph planner and a private geometry catalog instead; do not register custom rooms in DungeonDB.

DungeonDB.GetRooms exposes RoomData.m_prefab. RoomInPrefab only returns an already loaded asset. SoftReference.LoadAsync/IsLoaded/Asset/Release provide explicit lifetime. The main SoftRef manifest contains native room references missing from manifest_extended. RoomConnection rotations point into these rooms; outward direction is the negative forward vector. Native collision tests use Room.m_size minus 0.1 m against placed room bounds.

## Audited initial allowlist
| ID | Native size | Theme | Connections |
| --- | --- | --- | --- |
| forestcrypt_Corridor1 | 4 × 5 × 8 | ForestCrypt (also Hildir flag) | 3 |
| forestcrypt_Corridor3 | 8 × 5 × 10 | ForestCrypt (also Hildir flag) | 3 |
| sunkencrypt_new_Corridor1 | 12 × 10 × 10 | SunkenCrypt | 2 |
| sunkencrypt_new_Corridor2 | 12 × 10 × 8 | SunkenCrypt | 2 |

All four have empty native connection type strings. Forest port centers are y=-1; Sunken port centers y=-2.5. Direct string matching therefore proves neither floor alignment nor clearance. Explicit enclosed adapters separate placements, align port centers and provide a common passage. Static geometry and player clearance still require runtime checks. Stairs, water endcaps, special entrances, burial chambers and other rooms are excluded from the allowlist.

Only transforms, mesh rendering, supported solid colliders, LODs and lighting are projected from source assets. Branches with creatures, spawners, items, containers, pickables, destructible loot, traps and vanilla vegvisirs are excluded before activation. Original prefabs are never modified or instantiated with their scripts. Shared asset references remain held until teardown.

## Validation boundary
Offline metadata/graph tests do not prove mesh traversal in Unity. Native loading, portal clearance, floors, visible seams, save/restart and two clients remain mandatory in-game acceptance. No game is launched automatically.
