# Clairvoyance depth — stage 2E

Stage one pixel classification was verified in Valheim. Revision 8 preserves revision 6 for unmodified creatures and revision 7 angular hidden style, adding fragmented visible gold rims for modified creatures described in [creature modifiers](creature-modifiers.md). Revision 6 keeps the
same depth comparison and final camera event. By default it renders a low-alpha
faction rim on exposed geometry and a muted translucent silhouette on hidden
geometry. Stage 2B attenuates hidden fragments by the eye-space gap behind
scene geometry (3.5 m half-distance above a 28% floor), and applies a small
1.25 px, 3x3 feather only to the hidden mask. Visible pixels and diagnostic
classification bypass the hidden fill filter. Stage 2C adds a narrow gold inner
outline using the same ClairvoyanceAbility.RuneTint (RGB 255,210,120 / #FFD278)
as the rune, with a dark outside keyline for bright environments. The hidden
outline fades with depth and friendly fill shifts toward cool teal. The edge
uses silhouette coverage, not the visible/hidden classification boundary.
Stage 2E replaces the barely visible fill jitter with a drifting hidden-only
artwork layer. Resolve the hidden fill, gold outline and dark backing against
the original union coverage into a premultiplied RGBA target, then warp that
layer by up to 5 px at 1080p with smoothly moving waves and brief kicks. Blend
a 1.65 px soft filter at 48% and pulse opacity by 16%. The visible fill stays stationary and blocks warped hidden artwork. Revision 8 overlays displaced angular rim fragments only onto unoccupied mask pixels, gated by modified exposed source coverage. The encoded classification
mask stays point-filtered; only resolved artwork is bilinear-filtered.
No whole-scene blur, camera shake or random flashing.
Cyan/magenta remains available for debugging and bypasses the entire style.
The former whole-creature raycast treatment remains a fallback for missing or
stale bundles.

## Build the diagnostic bundle locally

Unity project version: 6000.0.61f1. Close any editor using the project first.
From the repository root in PowerShell:

```powershell
.\tools\BuildClairvoyanceDepth.ps1 -UnityEditor 'C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe'
.\build.ps1 -Configuration Release -RunChecks
```

The first command produces assets/vfx/clairvoyance_depth for D3D11 and Vulkan.
The second embeds that file into UtilitySorcery.dll. The old assets/vfx/clairvoyance
is unrelated and must not be replaced. Commit the new bundle after verification.
Ordinary CI can compile the C# without Unity; if the new bundle is missing,
the old visual remains and the log explicitly reports the fallback.

## Test in Valheim

Rebuild the bundle for revision 8; revision 7 retains hidden angular styling and revision 6 retains ordinary flowing outlines.
With [Debug] ClairvoyanceDepthShowClassification = false (default), enable
clairvoyance. Look for [ClairvoyanceDepth] Style revision 8 loaded and the
camera/depth log. The exposed body should keep its native texture with a faint
rim; behind a wall the silhouette should be muted and translucent. Marked creatures should have angular moving fragments just outside the exposed rim even without a wall, with unchanged native fill.
Set ClairvoyanceDepthShowClassification = true to repeat the depth test.
If EnableLogging = true, the log also reports mask size and draw counts.
Check one creature in front of a wall, then one half-covered by a wall, then
fully behind it. The boundary of cyan and magenta must match the wall, and
move correctly as either camera or creature moves. Check overlapping creatures
and equipment, TAA on/off, D3D11/Vulkan if available. A uniformly cyan or
misaligned result means scene depth sampling is not yet correct in that camera
configuration; report the log and screenshot before artistic work.

Set ClairvoyanceDepthShowClassification = false to return to artistic mode.
The previous ClairvoyanceDepthDiagnostic key is retired.
Test hidden creatures at different gaps behind the same wall, and confirm a
partially exposed creature keeps a sharp native visible portion. The depth gap
is measured from the first opaque scene surface; it is not wall thickness.
The distorted hidden artwork can extend several pixels beyond the original
creature boundary; test that it still tracks the creature and does not cover
its exposed pixels.
Check crowded silhouettes for color bleeding and FPS at native resolution.
Test friendly targets against dense foliage, hostile targets in Ashlands,
and both against fog/snow. Gold must follow the body edge, without drawing
a gold stripe along the wall occlusion boundary. Check motion at rest and
while moving the camera: hidden gold edges should visibly drift, bend and soften without
flickering or losing their readable shape. Exposed fill stays stable; only marked visible edges fragment and displace.

## Implementation

Request camera DepthTextureMode.Depth without discarding existing flags.
Retain the known working AfterImageEffects command buffer. Render native
animated creature geometry once into a private color/depth target, sample
_CameraDepthTexture and compare linear eye depths with a small tolerance.
Nearest creature fragment wins in the private depth buffer. Resolve hidden
art into a second temporary color target (no depth), then composite once into
CameraTarget. Diagnostic mode skips the extra target. The original scene depth and creature materials are
never written. Transparent geometry may not be present in the scene depth.
The first in-game test must validate UV orientation and temporal projection
alignment in Valheim's actual camera. CPU tests check flag preservation and style parameter bounds;
they cannot verify GPU pixels. Stage 2E requires a fresh in-game check, including texture alignment on both
D3D11/Vulkan and GPU cost at native resolution.


## Spectral sight refinement

The default revision 6 appearance for ordinary creatures is unchanged. With [Accessibility] ReduceScreenEffects = true,
hidden distortion uses 1.5 px instead of 5 px, pulse amplitude 4% instead of
16%, and tremor rate 0.5 Hz instead of 1.1 Hz. Outline color, opacity, blur
and detection range stay unchanged. Toggle the setting during active sight
and Afterimage, then restore it to verify the default appearance.

Creature draw preparation uses padded camera frustum bounds, not visibility
or world occlusion. Check creatures behind walls, at the viewport edges,
and outside the viewport. With no qualifying submesh, the depth path
records no temporary texture or fullscreen pass and releases its camera
depth request where safe. Compare GPU frame time at the same resolution,
with and without creatures in frame.

A CPU-side spectral render exception discards the incomplete command buffer
and latches the previous raycast silhouettes for the component lifetime.
If the fallback also throws, only creature highlighting is disabled;
resource halos remain available. Restart the mod/game to retry a failed
render path. The first depth camera attachment is logged at Info; later
attachments are logged at Debug only when EnableLogging is enabled.
GPU/driver rendering faults that do not raise a managed exception are not
automatically detectable by this fallback.
