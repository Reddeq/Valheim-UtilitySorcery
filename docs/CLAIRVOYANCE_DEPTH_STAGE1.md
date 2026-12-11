# Clairvoyance depth diagnostic — stage 1

This deliberately uses cyan for visible fragments and magenta for fragments
behind opaque scene geometry, regardless of faction. No artistic styling yet.
The former whole-creature raycast treatment remains a fallback.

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

With [Debug] ClairvoyanceDepthDiagnostic = true (default), enable clairvoyance.
Look for [ClairvoyanceDepth] Diagnostic shader loaded and the camera/depth log.
If EnableLogging = true, the log also reports mask size and draw counts.
Check one creature in front of a wall, then one half-covered by a wall, then
fully behind it. The boundary of cyan and magenta must match the wall, and
move correctly as either camera or creature moves. Check overlapping creatures
and equipment, TAA on/off, D3D11/Vulkan if available. A uniformly cyan or
misaligned result means scene depth sampling is not yet correct in that camera
configuration; report the log and screenshot before artistic work.

Set ClairvoyanceDepthDiagnostic = false to return to the previous treatment.

## Implementation

Request camera DepthTextureMode.Depth without discarding existing flags.
Retain the known working AfterImageEffects command buffer. Render native
animated creature geometry once into a private color/depth target, sample
_CameraDepthTexture and compare linear eye depths with a small tolerance.
Nearest creature fragment wins in the private depth buffer; composite the mask
once into CameraTarget. The original scene depth and creature materials are
never written. Transparent geometry may not be present in the scene depth.
The first in-game test must validate UV orientation and temporal projection
alignment in Valheim's actual camera. CPU tests check only flag preservation;
they cannot verify GPU pixels.
