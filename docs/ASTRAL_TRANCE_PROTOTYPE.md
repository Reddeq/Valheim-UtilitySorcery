# Astral Trance — first-person prototype (stages 1–3)

Branch: `feature/astral-trance`. Based on the existing Trance, unchanged progression, persistence, purchases, concentration and dream systems. **Do not merge into main until the player has tested it in Valheim.**

## Design

Trance is a subjective first-person vision, not a third-person character showcase. The player sits, the camera appears to dive into their eyes as dense mist shuts out the physical world, then rune seals burst from a single point ahead and spread into an explorable 3D constellation. Once inside, the camera holds its first-person orientation while a normal mouse cursor selects 3D rune seals with left-click. Only the Mark and primary abilities are visible at first; a chosen root comes forward, the others recede, and its children emerge on swaying threads.

The original menu remains the default and remains fully functional. The experimental scene is selection-only, pending the right-hand information panel and purchase actions in stages 4–5.

## Client implementation

- `SorceryUI` still owns the normal access rules, open/close and progression presentation; it selects the new representation using local `[Trance] AstralPrototypeEnabled=true`. No new RPCs and no changes to save formats.
- `TrancePlayerFocus` owns **two completely separate client-side cameras during the entrance**. The short-lived dive camera copies the actual Valheim world's culling mask and renders the character, room and surrounding scene into a temporary full-screen RGBA texture. Its position really travels from the third-person camera toward the character's animated eyes. The world image starts fully visible, begins dissolving at 0.18 s, and reaches 0 opacity by 0.9 s. The temporary camera and texture are then destroyed. The permanent astral camera uses only the local rune presentation layer (30): it never renders any world, player, armor, NPC or item. The original skinned-renderer clones and body workaround have been removed.
- Both presentation cameras follow the same third-person-to-eyes path over `0.9 s`, starting with the actual game's current FOV and ending at `64°`. This is a **visible scene-space camera motion**, not just movement of the transparent rune-only camera underneath static fog. A stable seated-eye fallback is used if an Animator humanoid head cannot be resolved. The normal `GameCamera` is **not** moved, reparented, or mutated, and the character remains seated.
- After the dive, the **astral camera stays at its first-person orientation**, while the player gets an unlocked, visible system cursor. The normal world camera and character orientation are not modified. Rune seals remain real 3D elements in the local astral scene, not UI Buttons.
- `TranceAstralLayout.WorldPosition` places the Mark and registered primary abilities at distinct depths (currently about 4.65–5.15 m for visible roots; the associated slot/modifier positions remain separate). Initial display shows **only those root nodes**; this automatically accommodates abilities added later. Their children are created locally but remain invisible until expanded. Clicking a root moves it to a foreground anchor; other roots ease farther into the fog. The Mark reveals the three ability slots; each ability reveals only its own modifiers, arranged around that parent.
- **Layout refinement (17 November):** following a second in-game video review, resting root distances increased from 3.65/4.1 m to **4.65/5.15 m** (ability/Mark), while the selected rune stays below eye height at `(0, 1.22, 3.75)` instead of `(0, 1.22, 2.85)`. Recessed roots move 2.0 m deeper into the fog. Modifier satellites now use a substantially wider orbit: `x = ±sin(angle) × 1.40 m`, `y = cos(angle) × 0.90 m − 0.35 m`, `z = +0.72 m` relative to the parent. This increases separation between the parent disc and four child discs without letting the upper satellites escape the viewport. Mark slot positions and all input, animation, progression and persistence logic remain unchanged.
- `TranceAstralLayout.RuneArrival` animates **only the root runes** from `TrancePlayerFocus.BurstOrigin`, about 0.72 m in front of the eyes, to their physical world positions. Launch begins after 0.96 s and root runes are staggered at 0.055 s intervals. When a root is selected, the chosen seal approaches the camera and its children unfold from that seal through `ChildArrival`; independent thin `LineRenderer` threads sway between parent and children. Previous rune positions and scales are preserved when progression/localization refreshes the presentation.
- `TranceAstralBackdrop` gradually changes the underlying full-screen backdrop from 78% opacity to **100% by 0.68 s**; the separate real-world transition image is intentionally still partially visible above it until it dissolves by 0.9 s. Afterwards, no world, furniture or inventory/HUD can show through. `TranceMistVfx` overlays denser, slowly drifting clouds for the astral mode only. The previous fake expanding mist tunnel is removed, since it made the cloud texture appear to fly toward the stationary player. Classic Trance keeps its original backdrop and fog.
- A normal **unlocked visible cursor** replaces the aiming reticle and E interaction. Hover detection compares `UnityEngine.Input.mousePosition` with each active seal's `Camera.WorldToViewportPoint` projected circle. Hidden children are not interactive; no colliders or world raycasts are involved. The 3D artwork stays in the RenderTexture and the caption/hint remains on `CustomGUIFront`.
- **LMB** on a root opens its child constellation; LMB on that root again collapses it; LMB on a child selects that page without spending fragments. **RMB** returns to the root constellation, while **Esc** exits the full Trance. Children retract along their moving threads over ~0.42 seconds on back or group change. The cursor's pre-trance lock/visibility state is restored on exit. The existing fog/menu fade, music and world-volume ducking remain unchanged. Purchase and power controls are reserved for later stages.
- When the experimental scene cannot be created, `SorceryUI` restores the classic translucent backdrop/UI rather than leaving an unusable opaque screen.

## Enable / revert

Set in the BepInEx configuration:

```ini
[Trance]
AstralPrototypeEnabled = true
```

Restart or reload configuration before opening Trance; the flag is read on entry. Sit down, activate Trance (normally G), observe the camera dive and the initial three root runes, point the unlocked cursor at the Mark/Shift/Telekinesis and **left-click** to expand. Click an individual modifier or slot to select it; **right-click** goes back and Esc exits. Return `AstralPrototypeEnabled=false` for the normal, fully operational progression menu.

## Tests and manual acceptance

Added pure checks to `tests/TranceAstralChecks.cs` for dive timing, rune flight and fog; in addition, the tests verify **root-only display classification, Mark→slots and ability→own modifiers**, stable group keys, foreground/recessed placement, child offsets and staggered reveal, and cursor/rune hit testing.

Command on a computer with real Valheim/BepInEx/Jötunn references:

```powershell
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --astral-trance
```

- New geometry checks cover the relative depth and height of focused/unselected roots, lower satellite positions, a safe vertical margin for all four modifiers at fallback eye height (1.28 m) and 64° FOV, plus projected **non-overlap and at least 20 px clearance** between each modifier and its parent (and 25 px between child discs) in the baseline 1080p view.

**These tests and a Release build have not been executed in this editing environment.** Compile with the user's installed Valheim first; then test:

1. Default flag false: classic Trance and its upgrades are unchanged.
2. Flag true, seated outside and in a room: **verify the actual scene moves forward toward the back/head of the seated character**, including changing perspective of nearby room objects (not only mist or rune movement). The background begins to fade after ~0.18 s, becomes completely opaque underneath by ~0.68 s, and the temporary world image disappears by ~0.9 s. Bright torches, walls, furniture and ordinary Valheim HUD must then be fully hidden.
3. Rune emergence begins after the camera dive; only the Mark and primary abilities (currently Shift/Telekinesis) appear. Modifiers and slots must be absent until selected. No sprites may be mirrored.
4. Move the mouse: the visible cursor moves naturally instead of turning the camera; no gameplay movement, attacks or inventory interactions occur. Click the Mark: it moves nearer, the other roots drift away, and three slot seals unfold on gently swaying threads. Click Shift/Telekinesis: only that ability's modifiers unfold. Check focus transitions from group to group.
5. Left-click every root and child, check the hover caption and selection; left-click the active root again or RMB to collapse. Empty-space clicks should not cause purchase/action. Esc exits and restores the original cursor lock. No accidental fragment spending or modification of progression.
6. Repeated Open/Esc, changing focus/Alt+Tab, changing resolution and UI scale, player death/teleport or interruption: cursor input and normal screen visibility recover without leaks.
7. Run in a dedicated-server setup; this client-side camera creates no ZNetView, player clone or network entities.
8. Compare FPS, allocations and render texture cleanup after many open/close cycles. The Unity layer-30 collision with other mods remains a known integration risk.

## Scope boundary

Stage 4 will add a floating right-side text/info/action surface; stage 5 will restore all purchases, modifier adjustments, ability assignments and fragment actions; stage 6 can polish the reverse exit choreography. This branch remains experimental until player acceptance.
