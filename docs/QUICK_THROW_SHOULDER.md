# Quick Throw — inventory-only shoulder preparation

Hold the primary Telekinesis input for 0.30 s to prepare one unit from the designated bottom-right main inventory cell. Suspension retains its existing priority. While held, a local render-only preview hovers over the left shoulder with the existing Telekinesis tether and wrap; no inventory or concentration mutation occurs. Release captures the crosshair ray and aim point, then requests the existing inventory permit and real-item extraction at the shoulder. The server rejects the old world QuickAcquire request. Ordinary Telekinesis, balance and equipment Recall are unchanged. Invalid state, changed source, blocked spawn or cancellation prevent release. The old inventory fallback tuning is retained as a compatibility enable gate, and SearchRadius remains an authorization bound, not a world search.

Requires in-game verification (keyboard/gamepad, interruption, walls, multiplayer, Recall, AzuEPI and preview appearance).

## 2026-12-08 compatibility fix

Game log confirmed `DropPolicyUnavailable owner=reddeq.dreams` on release. Dreams' verified prefix calls its boundary scope and CanDrop checks; Quick Throw now recognizes that exact shape and invokes the ordinary-world policy, not the Harmony prefix. Dream inventories remain fail-closed pending scoped integration. Unknown patches remain rejected. Aim failures now identify item name/type, stack and eligibility reason (including arrows). Build and live test pending.
