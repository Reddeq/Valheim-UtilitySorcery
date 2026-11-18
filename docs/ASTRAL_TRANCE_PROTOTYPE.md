# Astral Trance — 2.5D migration

Branch: `feature/astral-trance`. Experimental: do not merge into `main` without in-game testing.

## What changed

The real first-person camera dive into the character's eyes stays intact.
During the short 0.9 s dive, `TrancePlayerFocus` creates a temporary
world-preview camera and RenderTexture, then destroys them and stops updating.
No rune camera, light, 3D seal, cylinder, world-space sprite or LineRenderer
is created by the 2.5D presentation after entry.

`TranceAstral2DView` creates pooled screen-space UI Images for the Mark,
abilities, modifiers and slots. These are composed with layered aura/socket/
rim/rune/lock sprites, faux depth (scale/alpha/position), subtle cursor parallax,
floating motion, root recession and a foreground root. Children unfold from
their parent; one `Graphic` mesh draws thin curved, moving energy threads,
brightening only enabled modifiers. Slot icons resolve to assigned ability runes.
Nodes are reused across selections and updated in place on progression changes.

The right side deliberately uses `TranceInfoPanelView` in **classic**
mode with the original framed panel, native text and normal buttons.
`TranceAstralGlyphIgnition` is not instantiated for the new UI.
All original progression/purchase/assignment handlers and server validation
remain in `SorceryUI`; only representation changes.

The 2D rune field and drifting mist use their own nested Canvases to avoid
dirtying the information panel while animating. Mouse selection stays local to
the rune field. The classic Trance is still selected by the original local
`[Trance] AstralPrototypeEnabled = false` setting.

The old `TranceAstralView` 3D implementation remains in source for historical
reference but is no longer instantiated by `SorceryUI`.

## Reverse exit dive

Normal astral Trance exits (Esc, close button, or an ordinary access loss)
now play a 0.9 s reverse flight. The first-person camera travels smoothly from
the player's animated eyes toward the untouched GameCamera viewpoint, while
its real-world image emerges from the fog. The original 2D constellation and
classic information panel fade away. The preview camera and RenderTexture
exist **only** during that brief exit; they are released when the full overlay
is destroyed. Immediate shutdown (GUI replacement, component disable or
scene teardown) skips the animation.

The exit uses the original entrance easing and accommodates leaving while
the entrance is still playing. UI input is released immediately as before,
and a new Trance opening cancels any unfinished fading overlay.

## Acceptance in Valheim

1. Enable `AstralPrototypeEnabled=true`, sit and enter Trance. Verify the
   real world moves toward the player's eyes; the dive disappears after 0.9s.
   With Unity's profiler, confirm there is no persistent astral-camera render.
2. Mark and abilities emerge after the dive. Select roots and observe
   foreground scaling, recessed roots, cursor parallax and animated satellites.
3. Verify softly curved tethers, a bright active modifier, dim inactive ones,
   occupied/empty/locked slot icons and no raycast through the classic panel.
4. Verify purchases, levels, all modifier toggles, assigning/clearing slots,
   debug actions, localization, scroll, right-click back and Esc close.
5. Test 1920×1080, 1280×720, ultrawide and GUI scaling. Watch for panel overlap.
6. Press Esc or Close and watch the real-world camera move from the eyes
   back to the ordinary third-person view, revealing the world through fog.
   Check visual continuity, including early exit during the entrance.
7. Close repeatedly or reopen before the reverse flight finishes. Verify
   cleanup, input release, no additional cameras or RenderTextures left alive.
8. Compare FPS and GC allocations before and after repeated selections,
   focus switches and multiple open/close cycles.

Offline checks: `dotnet run --project tests/FrameworkChecks.csproj -c Debug -- --astral-trance`.
Requires installed Valheim, BepInEx and Jötunn assemblies.
