# Quick Throw — inventory-only shoulder preparation

Hold the primary Telekinesis input for 0.30 s to prepare one unit from the designated bottom-right main inventory cell. Suspension retains its existing priority. While held, a local render-only preview hovers over the left shoulder with the existing Telekinesis tether and wrap; no inventory or concentration mutation occurs. Release captures the crosshair ray and aim point, then requests the existing inventory permit and real-item extraction at the shoulder. The server rejects the old world QuickAcquire request. Ordinary Telekinesis, balance and equipment Recall are unchanged. Invalid state, changed source, blocked spawn or cancellation prevent release. The old inventory fallback tuning is retained as a compatibility enable gate, and SearchRadius remains an authorization bound, not a world search.

Requires in-game verification (keyboard/gamepad, interruption, walls, multiplayer, Recall, AzuEPI and preview appearance).

## 2026-12-08 extraction decoupling

The inventory transaction no longer inspects Harmony prefixes on Humanoid.DropItem or calls external mod policies. It retains native item eligibility, unequipped checks, geometry, server permit, zero-count shell and removal receipt. Other mods' actual hooks on ItemDrop.DropItem and Inventory.RemoveItem remain installed and may independently reject a transaction. Aim failures identify item name/type, stack and eligibility reason. Build and live test pending.

Selected ammunition (arrows and bolts) is eligible even when marked equipped. Only one unit is extracted; the remaining stack stays selected. On the final unit, clear native ammunition selection before removal. The published world unit is unequipped. Worn equipment remains blocked. Regression checks cover one-unit and multi-unit ammunition receipts.

Shoulder presentation now uses a 180-degree local yaw offset from the player on creation and every frame. The local preview also reuses the normal Telekinesis hold voice and its configured volume/fade, without requiring a networked item. Release, cancellation, disable and destruction retire that specific preview's audio. Physical launch and inventory transactions are unchanged.

## Multiplayer shoulder presentation

Owner publishes a single cosmetic ZDO string (operation, signed prefab hash, owner peer, synchronized timestamp), refreshed once per second while aiming. Release and cancellation clear only that operation. Observers poll every 0.1 s, reject stale records after four seconds or owner changes, skip local player and operations already represented by the native network lease, and reconstruct mesh-only previews within 60 m (max 16 per client). Remote hold audio is spatial (35 m), with existing hold/master volumes; local hold audio remains unchanged. No gameplay RPC, physical item, inventory mutation, or authorization depends on this record. Dedicated servers without a local player do not render. Live two-client test and build pending.

## Shoulder geometry and orientation

Spear drop models use zero yaw offset, including custom items with the Spears skill; ammunition and other items retain the previous 180-degree offset. The same profile is applied to local/remote preview and native physical creation. Inventory release searches seven nearby poses, using the enclosing sphere only to collect candidate colliders, then explicit-pose convex penetration, center-path rays, and sampled terrain surface checks. Ward/range limits remain conservative. The actual native shell is validated again before committing the one-unit removal, including after native callbacks. The old world-shell route retains its original sphere checks. HUD availability is now source-only, avoiding expensive physics queries every frame. Final orientation and Unity physics need live verification; the standalone regression checks do not simulate Unity physics.

## Aim-aware orientation

Directed items (weapons and ammunition) now swing their authored forward axis toward the actual crosshair world point, including elevation and near-target parallax. Local aim samples at up to 30 Hz, rotation interpolates each frame, and the owner publishes changed aim points at up to 10 Hz plus the 1 Hz idle heartbeat. The same cosmetic record accepts older four-field packets as fixed orientation. Remote previews update the point without recreating meshes or sounds. Release captures a fresh aim point before placement validation; each candidate computes its own orientation, and native extraction uses the exact pose that passed shape validation, even after permit latency. Non-weapons retain fixed orientation. Launch physics and target assistance are unchanged. Live visual/physics tests remain necessary, especially for modded item axes and near-vertical aiming.
