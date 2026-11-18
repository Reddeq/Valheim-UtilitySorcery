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

The right side reuses `TranceInfoPanelView` and its **original progression
actions**, now as frameless pale fog writing. The optional GPU dissolve is
available through a built shader bundle; a soft CanvasGroup fade is the
no-bundle fallback. `TranceAstralGlyphIgnition` is not instantiated.
All original progression/purchase/assignment handlers and server validation
remain in `SorceryUI`; only representation changes.

The 2D rune field and drifting mist use their own nested Canvases to avoid
dirtying the information panel while animating. Mouse selection stays local to
the rune field. The classic Trance is still selected by the original local
`[Trance] AstralPrototypeEnabled = false` setting.

The old `TranceAstralView` 3D implementation remains in source for historical
reference but is no longer instantiated by `SorceryUI`.

## Fog writing prototype (GPU reveal + drifting text)

The 2.5D trance no longer displays the carved classic panel. Instead it
keeps **all the same progression information and native UI actions** as
before, but renders them as readable pale writing directly over the fog.

- **Compiled shader path**: `unity/Reddeq-UtilitySorceryAssets/Assets/TranceFog/TranceFogUI.shader`
  implements one low-cost UI texture pass. A static 64x64 noise texture
  dissolves the existing text pixels over ~0.68 seconds. A second shader
  mode softly reduces opacity of the six *existing* drifting fog layers
  around the writing. No per-glyph `BaseMeshEffect`, `Outline` or `Shadow`
  is installed; the legacy `TranceAstralGlyphIgnition` remains unused.
- **Contrast (revision)**: pale/white text was unreadable against Valheim's
  bright fog, so body text and headings now use deep cold blue-green ink,
  while controls preserve a high-contrast dark normal state. Rune captions
  and bottom hints are similarly darkened.
- **Motion**: the detail viewport now drifts perceptibly (up to 12 px
  horizontally / 10 px vertically); action buttons only move ~2.5 px
  to preserve precise native hit targets. The new page also rises gently
  from the fog during its longer 1.65 s reveal.
  Buttons' visual surfaces and hit targets move together.
- **Switching pages**: the old text/buttons are briefly reparented into
  non-interactive dissolving layers (not cloned); new writing emerges
  concurrently. These outgoing objects are destroyed after their fade.
  The content's ScrollRect and regular purchase/assignment actions remain.
- **GPU fallback**: if the compiled shader is absent or unsupported, the
  interface still works with a CanvasGroup dissolve. A low-vertex-count
  (`12x12` per existing cloud) mist mesh softly opens around the text.
  It runs only while the opening is visible.
- **Isolation**: the mist and constellation use separate UI Canvases;
  there are no persistent additional render cameras or full-screen
  RenderTextures for the writing.

### Building the optional shader bundle

ShaderLab source is **not** a runtime shader in Unity Player. Build the real
AssetBundle once from the repository's Unity project (Unity version must
match that project, with the Windows D3D11/Vulkan built-in pipeline):

```powershell
.\tools\BuildTranceFog.ps1 -UnityEditor "C:\Path\To\Unity\Editor\Unity.exe"
# Then rebuild the DLL so the generated bundle is embedded in the assembly.
.\build.ps1 -Configuration Debug
```

The builder writes `assets/ui/trance/trancefog`, embedded into
`UtilitySorcery.dll` by the conditional project resource. No extra
file is required in the Thunderstore package. The runtime can alternatively
load `assets/ui/trance/trancefog` adjacent to the plugin DLL.

### Manual visual/performance checks

1. Enter Trance and confirm text and actions emerge only after the dive.
   They should appear from the fog, with a faint opening behind them.
2. Switch between Mark/abilities/modifiers repeatedly; old text dissolves
   out while new text appears. Scroll and click actions during/after the
   transition; stale buttons must not be clickable.
3. Test disabling/removing the shader bundle: plain text still works and
   the local fog opening remains visible.
4. Check at 1080p, 720p, ultrawide, different GUI scales and localizations.
5. Compare FPS, draw calls and GC allocations with the previous 2.5D build.
   Avoid claiming performance parity until measured inside Valheim.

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
