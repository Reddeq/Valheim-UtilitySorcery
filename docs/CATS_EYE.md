# Cat's Eye

Cat's Eye is a passive Clairvoyance modifier discoverable through the existing anomaly modifier reward pool. Enable it in trance and assign Clairvoyance to any slot. The active slot does not matter. It reserves 6 Concentration at skill level zero (the normal Clairvoyance skill discount applies), even in bright areas. There is no cast or ongoing drain, and regular regeneration continues. Passive Shift and Recall retain priority; Cat's Eye is inactive if the remaining capacity cannot cover its full reserve. Suspension uses the capacity left by passive effects. Removing the modifier or unassigning Clairvoyance restores capacity without refilling it.

The owner-only camera pass measures the illuminated fraction of visible surfaces. It counts source pixels in 4×4 tiles and reduces lit area and geometry area separately on the GPU; sky and tile padding do not contribute to either area. It ignores minor fluctuations and requires about 0.12 seconds of consistent change before adapting. If almost no surfaces are visible, it holds the last reliable strength. Once adaptation starts, the effect rises over about 0.6 seconds in darkness and fades to an unchanged image over about 0.4 seconds in light, each along a smooth S-shaped curve with a slow start and finish. On an evenly lit gray wall, the effect fades out completely. Shadow gain is capped at 2× in linear light and falls off quadratically toward the highlights to preserve contrast between nearby midtones. Black, hue and light sources are preserved. It does not use time of day and does not change world lighting, enemy perception, anomaly detection, or the active Clairvoyance cast. A pixel that contains no rendered detail cannot gain detail. Metering requires no CPU readback or extra camera. History resets on death, camera/world changes, teleport, during trance and Odin rituals, and on disable.

While the reserve is active, ordinary weather fog is thinner for the owner's camera, even by daylight. Exponential fog retains 45% of its native density; linear fog starts at its native distance but takes longer to become opaque. Clear weather stays clear. This changes neither world weather nor the separate Mistlands particle mist and does not act as a wisplight. Native fog settings are restored after rendering.

## Shader build and verification

```powershell
.\tools\BuildCatsEye.ps1 -UnityEditor "C:\path\to\Unity.exe"
.\tools\BuildCatsEye.ps1 -UnityEditor "C:\path\to\Unity.exe" -GraphicsApi vulkan -VerifyOnly
```

The first command builds the Windows shader bundle in an isolated Unity project in Valheim's linear color space, reopens it, and renders the fixture before copying `assets/vfx/catseye` for embedding. The second checks those same bytes on Vulkan. The fixture distinguishes bright sky from equally bright surfaces, checks short flashes and the stability of the meter under moving slats, and checks that a sustained bright exit fades to pixel-identical output. It also checks that dark details emerge without washing out black or light sources. It samples both adaptation ramps, checks for residual brightening on an evenly lit gray wall and measures contrast between nearby midtones.

In Valheim, turn from the dark ground toward open sky at night and back, walk from the entrance of an unlit crypt into a darker area and back, and check the same daytime view with the modifier off/on (including a shaded wall). Switch to a different assigned ability and confirm vision remains available; unassign Clairvoyance or disable the modifier and confirm the reserve clears. Active Clairvoyance should still reveal the same hidden objects as before.


## Debug visual comparison

With the admin-only `DebugMode` setting enabled in the `[Debug]` section, run `rus_debug catseye` (or `rus_debug catseye toggle`) in the F5 console to toggle the complete local visual effect, including weather fog. `rus_debug catseye on` forces it on even without learning or assigning Clairvoyance; `off` forces it off; `auto` restores normal modifier/reserve control; `status` reports the override and actual camera state. This changes no saved progression, concentration reserve or server state. The override clears when the local player/world changes or debug commands are disabled. Death, teleport, trance and ritual safety checks still apply. Allow normal adaptation after switching on before comparing screenshots. No shader bundle rebuild is needed for the console command itself.
