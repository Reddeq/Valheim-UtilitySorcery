# Quick Throw — inventory-only shoulder preparation

Hold the primary Telekinesis input for 0.30 s to prepare one unit from the designated bottom-right main inventory cell. Suspension retains its existing priority. While held, a local render-only preview hovers over the left shoulder with the existing Telekinesis tether and wrap; no inventory or concentration mutation occurs. Release captures the crosshair ray and aim point, then requests the existing inventory permit and real-item extraction at the shoulder. The server rejects the old world QuickAcquire request. Ordinary Telekinesis, balance and equipment Recall are unchanged. Invalid state, changed source, blocked spawn or cancellation prevent release. The old inventory fallback tuning is retained as a compatibility enable gate, and SearchRadius remains an authorization bound, not a world search.

Requires in-game verification (keyboard/gamepad, interruption, walls, multiplayer, Recall, AzuEPI and preview appearance).

## 2026-12-08 extraction decoupling

The inventory transaction no longer inspects Harmony prefixes on Humanoid.DropItem or calls external mod policies. It retains native item eligibility, unequipped checks, geometry, server permit, zero-count shell and removal receipt. Other mods' actual hooks on ItemDrop.DropItem and Inventory.RemoveItem remain installed and may independently reject a transaction. Aim failures identify item name/type, stack and eligibility reason. Build and live test pending.

Selected ammunition (arrows and bolts) is eligible even when marked equipped. Only one unit is extracted; the remaining stack stays selected. On the final unit, clear native ammunition selection before removal. The published world unit is unequipped. Worn equipment remains blocked. Regression checks cover one-unit and multi-unit ammunition receipts.

Shoulder presentation now uses a 180-degree local yaw offset from the player on creation and every frame. The local preview also reuses the normal Telekinesis hold voice and its configured volume/fade, without requiring a networked item. Release, cancellation, disable and destruction retire that specific preview's audio. Physical launch and inventory transactions are unchanged.
