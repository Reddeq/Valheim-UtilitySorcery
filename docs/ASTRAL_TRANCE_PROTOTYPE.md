# Astral Trance — first-person prototype (stages 1–3)

Branch: `feature/astral-trance`. Based on the existing Trance, unchanged progression, persistence, purchases, concentration and dream systems. **Do not merge into main until the player has tested it in Valheim.**

## Design

Trance is a subjective first-person vision, not a third-person character showcase. The player sits, the camera appears to dive into their eyes as dense mist shuts out the physical world, then rune seals burst from a single point ahead and spread into an explorable 3D constellation. Moving the mouse looks around the seal field, and aiming at a rune + E selects it.

The original menu remains the default and remains fully functional. The experimental scene is selection-only, pending the right-hand information panel and purchase actions in stages 4–5.

## Client implementation

- `SorceryUI` still owns the normal access rules, open/close and progression presentation; it selects the new representation using local `[Trance] AstralPrototypeEnabled=true`. No new RPCs and no changes to save formats.
- `TrancePlayerFocus` is now **rune-only first-person rendering**. It owns one disabled-for-normal-rendering Unity Camera, rendered explicitly into an RGBA RenderTexture in the menu. Its culling mask contains only the local rune presentation layer (30), not any world, player, armor, NPC, or item. The former skinned renderer copies, opaque body fallback and orbit camera are removed entirely.
- On entry the astral camera interpolates from the ordinary camera's position and rotation to the avatar's animated head/eye position over `0.9 s` with FOV `78 → 64°`. A stable seated-eye fallback is used if an Animator humanoid head cannot be resolved. The normal `GameCamera` is **not** moved, reparented, or mutated, and the actual character remains seated.
- After the dive, mouse X/Y updates the separate first-person camera with natural vertical direction and pitch clamp ±75°. The rune constellation is anchored to the character's entry position/yaw, **not attached to the camera**, so the player can turn around and see genuine depth and parallax.
- `TranceAstralLayout.WorldPosition` places the Metка, abilities, modifiers and three slot seals at distinct depths (2.2–3.4 m). All sprites retain the corrected orientation and front-facing sides and use thin 3D disc backgrounds.
- `TranceAstralLayout.RuneArrival` animates runes from `TrancePlayerFocus.BurstOrigin`, about 0.72 m in front of the eyes, to their physical world positions. Launch begins after `0.45 s`, each next rune is staggered by `0.055 s`, and each flies for `1.25 s`. Scaling starts near zero. Subsequent selection/localization updates **do not restart the burst**.
- `TranceAstralBackdrop` gradually changes the underlying full-screen backdrop from 78% opacity to **100% by 0.68 s**. No pixels of the world, furniture, inventory/HUD or other players can show through that backdrop after the entrance transition. `TranceMistVfx` overlays denser moving clouds for the astral mode only; the classic Trance retains its previous cloud opacity and dark backdrop. The solid base is retained even if the borrowed mist texture is missing.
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

Added pure checks to `tests/TranceAstralChecks.cs` for first-person mouse direction/clamps, dive easing, rune depth bands, staggered flight and full fog opacity, alongside the earlier perspective/orientation/resolution tests.

Command on a computer with real Valheim/BepInEx/Jötunn references:

```powershell
dotnet run --project tests/FrameworkChecks.csproj -c Release -- --astral-trance
```

**These tests and a Release build have not been executed in this editing environment.** Compile with the user's installed Valheim first; then test:

1. Default flag false: classic Trance and its upgrades are unchanged.
2. Flag true, seated outside and in a room: camera seems to move inward; by ~0.68 s the entire physical world and ordinary Valheim HUD have completely vanished, including bright torches, walls and furniture.
3. All runes emerge from the center at different times, disperse to correct 3D positions, and stop moving apart; no sprites are mirrored.
4. Move the mouse horizontally through a full turn and vertically: the camera actually looks around the rune field from eye height. The player model/body never appears, including armor or the camera clipping into the helmet.
5. Aim at every seal; hover and E selection work after the flight, with no accidental purchases or modification of progression.
6. Repeated Open/Esc, changing focus/Alt+Tab, changing resolution and UI scale, player death/teleport or interruption: cursor input and normal screen visibility recover without leaks.
7. Run in a dedicated-server setup; this client-side camera creates no ZNetView, player clone or network entities.
8. Compare FPS, allocations and render texture cleanup after many open/close cycles. The Unity layer-30 collision with other mods remains a known integration risk.

## Scope boundary

Stage 4 will add a floating right-side text/info/action surface; stage 5 will restore all purchases, modifier adjustments, ability assignments and fragment actions; stage 6 can polish the reverse exit choreography. This branch remains experimental until player acceptance.
