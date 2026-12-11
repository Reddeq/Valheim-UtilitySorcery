# Clairvoyance depth — stage 2B

Stage one pixel classification was verified in Valheim. Revision 3 keeps the
same depth comparison and composite path. By default it renders a low-alpha
faction rim on exposed geometry and a muted translucent silhouette on hidden
geometry. Stage 2B attenuates hidden fragments by the eye-space gap behind
scene geometry (3.5 m half-distance above a 28% floor), and applies a small
1.25 px, 3x3 feather only to the hidden mask. Visible pixels and diagnostic
classification bypass the filter. Cyan/magenta remains available for debugging.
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

Rebuild the bundle after pulling stage 2B; revision 1 and 2 binaries are rejected.
With [Debug] ClairvoyanceDepthShowClassification = false (default), enable
clairvoyance. Look for [ClairvoyanceDepth] Style revision 3 loaded and the
camera/depth log. The exposed body should keep its native texture with a faint
rim; behind a wall the silhouette should be muted and translucent.
Set ClairvoyanceDepthShowClassification = true to repeat the depth test.
If EnableLogging = true, the log also reports mask size and draw counts.
Check one creature in front of a wall, then one half-covered by a wall, then
fully behind it. The boundary of cyan and magenta must match the wall, and
move correctly as either camera or creature moves. Check overlapping creatures
and equipment, TAA on/off, D3D11/Vulkan if available. A uniformly cyan or
misaligned result means scene depth sampling is not yet correct in that camera
configuration; report the log and screenshot before artistic work.

Set ClairvoyanceDepthShowClassification = false to return to artistic mode.
The previous ClairvoyanceDepthDiagnostic key is retired. No noise or pulse yet.
Test hidden creatures at different gaps behind the same wall, and confirm a
partially exposed creature keeps a sharp native visible portion. The depth gap
is measured from the first opaque scene surface; it is not wall thickness.
The narrow feather can extend about one pixel beyond the creature boundary.
Check crowded silhouettes for color bleeding and FPS at native resolution.

## Implementation

Request camera DepthTextureMode.Depth without discarding existing flags.
Retain the known working AfterImageEffects command buffer. Render native
animated creature geometry once into a private color/depth target, sample
_CameraDepthTexture and compare linear eye depths with a small tolerance.
Nearest creature fragment wins in the private depth buffer; composite the mask
once into CameraTarget. The original scene depth and creature materials are
never written. Transparent geometry may not be present in the scene depth.
The first in-game test must validate UV orientation and temporal projection
alignment in Valheim's actual camera. CPU tests check flag preservation and style parameter bounds;
they cannot verify GPU pixels. Stage 2B requires a fresh in-game check.
