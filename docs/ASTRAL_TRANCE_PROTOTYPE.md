# Astral Trance — first-person prototype (stages 1–3)

Branch: `feature/astral-trance`. Based on the existing Trance, unchanged progression, persistence, purchases, concentration and dream systems. **Do not merge into main until the player has tested it in Valheim.**

## Design

Trance is a subjective first-person vision, not a third-person character showcase. The player sits, the camera appears to dive into their eyes as dense mist shuts out the physical world, then rune seals burst from a single point ahead and spread into an explorable 3D constellation. Moving the mouse looks around the seal field, and aiming at a rune + E selects it.

The original menu remains the default and remains fully functional. The experimental scene is selection-only, pending the right-hand information panel and purchase actions in stages 4–5.

## Client implementation

- `SorceryUI` still owns the normal access rules, open/close and progression presentation; it selects the new representation using local `[Trance] AstralPrototypeEnabled=true`. No new RPCs and no changes to save formats.
- `TrancePlayerFocus` owns **two completely separate client-side cameras during the entrance**. The short-lived dive camera copies the actual Valheim world's culling mask and renders the character, room and surrounding scene into a temporary full-screen RGBA texture. Its position really travels from the third-person camera toward the character's animated eyes. The world image starts fully visible, begins dissolving at 0.18 s, and reaches 0 opacity by 0.9 s. The temporary camera and texture are then destroyed. The permanent astral camera uses only the local rune presentation layer (30): it never renders any world, player, armor, NPC or item. The original skinned-renderer clones and body workaround have been removed.
- Both presentation cameras follow the same third-person-to-eyes path over `0.9 s`, starting with the actual game's current FOV and ending at `64°`. This is a **visible scene-space camera motion**, not just movement of the transparent rune-only camera underneath static fog. A stable seated-eye fallback is used if an Animator humanoid head cannot be resolved. The normal `GameCamera` is **not** moved, reparented, or mutated, and the character remains seated.
- After the dive, mouse X/Y updates the separate first-person camera with natural vertical direction and pitch clamp ±75°. The rune constellation is anchored to the character's entry position/yaw, **not attached to the camera**, so the player can turn around and see genuine depth and parallax.
- `TranceAstralLayout.WorldPosition` places the Metка, abilities, modifiers and three slot seals at distinct depths (2.2–3.4 m). All sprites retain the corrected orientation and front-facing sides and use thin 3D disc backgrounds.
- `TranceAstralLayout.RuneArrival` animates runes from `TrancePlayerFocus.BurstOrigin`, about 0.72 m in front of the eyes, to their physical world positions. **Launch begins after 0.96 s, once the camera has reached the eyes and the physical scene has disappeared.** Each next rune is staggered by `0.055 s`, and each flies for `1.25 s`. Scaling starts near zero. Subsequent selection/localization updates **do not restart the burst**.
- `TranceAstralBackdrop` gradually changes the underlying full-screen backdrop from 78% opacity to **100% by 0.68 s**; the separate real-world transition image is intentionally still partially visible above it until it dissolves by 0.9 s. Afterwards, no world, furniture or inventory/HUD can show through. `TranceMistVfx` overlays denser, slowly drifting clouds for the astral mode only. The previous fake expanding mist tunnel is removed, since it made the cloud texture appear to fly toward the stationary player. Classic Trance keeps its original backdrop and fog.
- The aiming reticle and small hover label stay in `CustomGUIFront`; the rune artwork is rendered in the 3D RenderTexture. Targeting projects actual 3D positions with `Camera.WorldToViewportPoint`, ignores physical-world raycasts and disregards in-flight runes until they are nearly at their destinations.
- E selects without spending fragments. Esc exits using the **existing fog/menu fade**; a reverse converge/dive-out transition has **not yet been implemented**. The existing music and world-volume ducking remain unchanged.
- When the experimental scene cannot be created, `SorceryUI` restores the classic translucent backdrop/UI rather than leaving an unusable opaque screen.

## Enable / revert

Set in the BepInEx configuration:

```ini
[Trance]
AstralPrototypeEnabled = true
```

Restart or reload configuration before opening Trance; the flag is read on entry. Sit down, activate Trance (normally G), observe the fogging camera dive and rune burst, move the mouse to look, press E to select, and Esc to leave. Return `AstralPrototypeEnabled=false` for the normal, fully operational progression menu.

## Tests and manual acceptance

Added pure checks to `tests/TranceAstralChecks.cs` for first-person camera pitch/clamps, dive easing, **real-world transition opacity/timing**, rune flight beginning after the dive, rune depth bands, staggered flight and fog opacity, alongside earlier perspective/orientation/resolution checks.

Command on a computer with real Valheim/BepInEx/Jötunn references:

```powershell
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --astral-trance
```

**These tests and a Release build have not been executed in this editing environment.** Compile with the user's installed Valheim first; then test:

1. Default flag false: classic Trance and its upgrades are unchanged.
2. Flag true, seated outside and in a room: **verify the actual scene moves forward toward the back/head of the seated character**, including changing perspective of nearby room objects (not only mist or rune movement). The background begins to fade after ~0.18 s, becomes completely opaque underneath by ~0.68 s, and the temporary world image disappears by ~0.9 s. Bright torches, walls, furniture and ordinary Valheim HUD must then be fully hidden.
3. Rune emergence begins **after** the visible camera movement ends (~0.96 s), not during the dive; runes emerge from the center at different times, disperse to their 3D positions and stop flying. No sprites may be mirrored.
4. Move the mouse horizontally through a full turn and vertically: the camera actually looks around the rune field from eye height. The player model/body never appears, including armor or the camera clipping into the helmet.
5. Aim at every seal; hover and E selection work after the flight, with no accidental purchases or modification of progression.
6. Repeated Open/Esc, changing focus/Alt+Tab, changing resolution and UI scale, player death/teleport or interruption: cursor input and normal screen visibility recover without leaks.
7. Run in a dedicated-server setup; this client-side camera creates no ZNetView, player clone or network entities.
8. Compare FPS, allocations and render texture cleanup after many open/close cycles. The Unity layer-30 collision with other mods remains a known integration risk.

## Scope boundary

Stage 4 will add a floating right-side text/info/action surface; stage 5 will restore all purchases, modifier adjustments, ability assignments and fragment actions; stage 6 can polish the reverse exit choreography. This branch remains experimental until player acceptance.
