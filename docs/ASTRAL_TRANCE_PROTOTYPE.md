# Astral Trance — 2.5D interface

Production UI in `feature/astral-trance`. The old circular UI, world-space 3D rune renderer, and per-glyph ignition were removed. Do not merge into `main` until the in-game release checklist below passes.

## Runtime architecture

- `SorceryUI` always creates a single screen-space `TranceAstral2DView` and the frameless `TranceInfoPanelView`. No old `AstralPrototypeEnabled` toggle or alternative classic rendering path remains. Existing saved progression, authoritative purchase and assignment services are unchanged.
- `TranceAstralLayout` is the shared source of 2D node data, ability/Mark hierarchy, slot and modifier state, projection, and animation curves. Slots show their assigned ability rune; active modifiers and filled slots have bright colored tethers. One UI mesh draws all curved links.
- `TrancePlayerFocus` briefly renders the real world during the 0.9-second fly-in to the player's eyes and releases its temporary camera and RenderTexture. `TranceExitDive` performs the reverse fly-out and releases its own preview. Neither keeps a camera running while the player is reading the UI.
- `TranceMistVfx` uses the existing fog layers with a soft clearing around writing. `TranceFogWriting` animates an approximately 1.65-second text dissolve, slow UI-block drift, and old/new-page crossfade. The initial entrance opacity belongs to the panel's parent CanvasGroup; independent incoming groups allow the previous page to dissolve even without the GPU shader.
- The text shader is precompiled by Unity in `assets/ui/trance/trancefog` and embedded by `ReddeqsUtilitySorcery.csproj` when present. `unity/Reddeq-UtilitySorceryAssets/Assets/TranceFog/TranceFogUI.shader` and `tools/BuildTranceFog.ps1` are the regeneration sources. If the bundle is absent or unsupported, a simple CanvasGroup dissolve plus low-poly fog mesh is used. The fallback must remain fully functional.
- Neutral text uses dark ink on the light mist. Semantic labels retain contrasting hue. The descriptive area drifts visibly, interactive action rows only a couple pixels. Details, buttons, and notifications are visible and clickable independently of page reveal; clicks are not held for the whole 1.65-second transition.
- Rune navigation instructions use localized `reddequs_ui_trance_controls` (English and Russian).

## Compatibility and cleanup

The old UI has **not** been saved as a second mode in the shipping code; the Git branch history preserves it. The obsolete `[Trance] AstralPrototypeEnabled` configuration key, if present in a player's config, is ignored.

The following legacy implementations and their tests/assets are gone: `TranceRuneCircleView`, `TranceNodeView`, `TranceNodeClicks`, `TranceMotes`, `TranceBackgroundClick`, `TranceAstralView`, `TranceAstralGlyphIgnition`, `TranceAstralTextFade`, old 3D world positions, unused carousel art.

The **general-purpose** `TranceWidgets`, `TranceLayout` (only text/action spacing), `TranceAssetRegistry`, `TranceAnimation`, and progression/ability state services remain; they are not alternate UI implementations.

## Test / release gate

1. Build: `./build.ps1 -Configuration Release -RunChecks`; separately run `dotnet run --project tests/FrameworkChecks.csproj -c Release -- --astral-trance` and `--trance-ui`.
2. Load the mod from a **clean release archive** and verify the compiled `trancefog` bundle is embedded. Repeat once with the bundle omitted to confirm the fallback, using a fresh build.
3. Confirm 0.9-second dive in, fully 2D rune constellation, no persistent second camera, and reverse fly-out on close. Try closing during entry and reopening immediately.
4. Verify all ability/Mark/modifier unlocks, level/power changes, assign/clear slots (including empty and locked slots), debug buttons, mouse hover, right-click back, Esc close, scroll wheel/scrollbar.
5. Switch pages rapidly. Old writing should dissolve as new writing appears; try clicking immediately after a page change, and ensure outgoing buttons **cannot** be clicked.
6. Open/close and change selected rune dozens of times. Check fragment balance stays anchored, no drift accumulation, no leaked cameras/materials/RenderTextures, and no abnormal GC spikes.
7. Test English and Russian, 1280×720, 1920×1080, ultrawide, different GUI scales; inspect text contrast and pointer targets.

Only final in-game tests can confirm shader/material compatibility and actual FPS. No automatic run is implied merely by compiling this documentation.
