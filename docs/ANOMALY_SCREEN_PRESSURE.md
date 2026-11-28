# Anomaly screen pressure

Client-only effect for both anomaly types; does not require Clairvoyance, detector audio, or the anomaly hum. It uses the same smooth distance response as the hum (18 m by default, full at 2 m), with low-frequency coherent camera tremor for hidden anomalies and faster irregular motion for spatial anomalies.

During absorption, pressure starts at full strength and grows to 1.48 times normal intensity. The first impact adds a short kick. Pressure is cleared on the exact update where the second departure cue removes the rift and spectral copies, even if dust and reverb remain. No fade after that hit. Ordinary retreat/dispersal eases out. Audio remains independent: the hum crossfades against the riser, while world/music attenuation holds until the second impact and then recovers smoothly over 2.5 s.

## Shader build

The real scene-image refraction shader is supplied as ShaderLab source; Unity player cannot compile ShaderLab at runtime. Build it with the same Unity editor used by the existing SurfaceGlow and TranceFog tools:

```powershell
.\tools\BuildAnomalyPressure.ps1 -UnityEditor "C:\path\to\Unity.exe"
.\build.ps1 -RunChecks
```

This produces assets/vfx/anomalypressure, embedded automatically by the project. Build target Windows 64-bit, Direct3D11 and Vulkan. No additional camera or runtime downloads. Without a compiled bundle, native PostProcessingBehaviour chromatic aberration and camera tremor work independently; the true wave shader is unavailable. Native fallback requires the game's active post-processing profile.

## Configuration [Anomalies]

- ScreenEffectsEnabled=true
- ScreenEffectsRadius=18
- ScreenShake=0.7
- ScreenDistortion=0.8 (requires shader bundle)
- ScreenChromatic=0.65

All effect gains are local; set shake or chromatic to zero to disable individually. The shader performs one scene-image pass, samples RGB separately with edge-safe UV offsets, and does not apply color grading, exposure, fog, or a colored overlay. Normal screen-space overlay HUD is drawn afterward; camera-rendered UI may also be affected. Camera position is restored after rendering, and native chromatic settings are restored if still owned. Effects reset on death, world/camera change, portal travel, trance, Odin encounter, disable, and teardown.

Verify both types with Clairvoyance off/on, move close and retreat, absorb, check first impact keeps pressure and second impact clears it without a tail. Test native fallback and full shader separately in D3D11/Vulkan, with graphics mods, and confirm HUD and normal colors.
