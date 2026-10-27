# Sorcerer's Mark T1 — floating Berkana rune

Historical implementation notes below. Shoulder attachment, rune selection and placement configuration now supersede the hand-based behavior; see [current dynamic rune implementation](DYNAMIC_MARK_RUNES.md).

The existing inventory item, Focus slot, stats, recipe and progression are unchanged.
The previous wrist gem is replaced by a local rune mesh using the supplied PNG.
No AssetBundle, Unity Editor, new dependency, extra item, PointLight or particles are required.

## Files

Created:
- src/Equipment/SorcerersMarkVisual.cs — local camera-facing floating/pulse animation.
- src/Equipment/SorcerersMarkVisualConfig.cs — isolated cosmetic BepInEx configuration.

Changed:
- src/Equipment/SorceryFocusVisualAssets.cs — embedded PNG, shared material/mesh and rune template.
- src/Equipment/SorceryFocusVisualController.cs — configure the effect instance before activation.
- src/Plugin.cs — cosmetic config composition; neutral generic visual transform.
- src/Core/ModConstants.cs — stable embedded texture resource name.
- ReddeqsUtilitySorcery.csproj — EmbeddedResource and actual UnityEngine.ImageConversionModule reference.
- tests/Program.cs — checks that the compiled DLL contains the PNG with correct metadata.
- README.md, docs/VALIDATION.md, docs/FOCUS_VISUAL.md — current behavior and manual checklist.

Existing assets/textures/sorcerers_mark_t1.png is used in place; its bytes were not modified.
Manifest resource: ReddeqsUtilitySorcery.Assets.sorcerersmark_T1.png.
PNG: 256x256, eight-bit RGBA, transparent alpha range 0..255, 4884 bytes.
Extracting it from the built DLL gave byte-for-byte equality with the original.
SHA256: 6b0ff7c3c16b09d97ac7bbdd54c33ae3a8dc4d26aa91ac6e5f6f96d22f7ad57e.

## Rendering

Inactive local template ID remains ReddeqUS_SorcerersMarkVisual.
Each instance root is named SorcerersMarkVisual, with RuneQuad and Glow mesh children.
Both share one unit quad mesh, one PNG Texture2D and one material. No Collider/Rigidbody/ZNetView/ItemDrop exists.
Texture loading uses the real ImageConversion.LoadImage API, preserving PNG alpha;
the resulting texture is bilinear, clamped and non-readable after GPU upload.

The material clones Canvas.GetDefaultCanvasMaterial(), the actual transparent/unlit shader provided
by the game's Unity UI, rather than guessing a Shader.Find name.
Shader availability/support and its texture/color properties are checked at creation.
The UI clip/alpha-test keywords are disabled; unity_GUIZTestMode is set to LessEqual for world occlusion.
Render queue is transparent, shadows/probes are disabled, and glow renders behind the main rune.
The actual shader name is logged on successful asset creation.
No Bloom is necessary: a faint enlarged alpha layer provides the glow.
This is a simple readable first version; glow is not a blurred halo or an HDR lighting effect.
Actual shader appearance, depth occlusion and sorting require an in-game check.

## Attachment, orientation and animation

Generic SorceryFocusVisualController still attaches to the verified public VisEquipment.m_leftHand.
No skeleton path or bone name is invented. A cached attachment is reused.
The T1 component applies a cosmetic local offset relative to that attachment,
so the rune follows hand movement while remaining about 12.2 cm away at rest.
The plane faces the main camera in LateUpdate, preserving rune readability from either side.
Rotation config is relative to this facing plane; there is no autonomous spinning.
Without a camera, the component keeps the configured orientation relative to the hand.
Valheim Utils.GetMainCamera was inspected: it caches the main camera once per frame globally.

Sinusoidal float movement is along attachment-local up. A weak opacity pulse affects only Glow.
No position, animation phase or brightness is sent over the network.
The effect reads current cosmetic config values, with no material/texture allocation per frame.
A MaterialPropertyBlock is reused for tint and glow opacity.
Shared template, material, mesh and texture are destroyed on shutdown/failure;
existing hook teardown disables/destroys effect instances before shared assets are released.

## Configuration

BepInEx config section: [SorcerersMarkVisual]. These are client-local presentation settings.

| Entry | Default | Meaning |
| --- | --- | --- |
| Offset | (0, -0.12, 0.02) | Metres in native left-hand attachment coordinates |
| Rotation | (0, 0, 0) | Euler degrees relative to the camera-facing plane |
| Size | 0.15 | Quad side length, metres (transparent PNG padding is retained) |
| Color | (0.6, 0.85, 1, 1) | Pale-blue RGBA tint; alpha controls main opacity |
| GlowOpacity | 0.12 | Faint secondary alpha layer |
| GlowScale | 1.18 | Secondary plane size multiplier |
| BobAmplitude | 0.015 | Floating amplitude, metres |
| BobPeriod | 2.5 | Float/pulse period, seconds |
| PulseStrength | 0.08 | Relative glow-opacity variation |

No changes to SorcerersMarkEitrBonus or other gameplay configuration.
Restart after editing the file unless using an existing config reload/editor mechanism.

## Equipment and multiplayer

The existing registry definition identifies the visual; the generic controller has no T1-specific equipment rule.
Equip/remove/change/load uses the existing immediate refresh and duplicate prevention.
One instance is retained for matching Focus ID and attachment; old visuals are hidden before deferred destruction.
Death, disappearance, disable and player recreation keep existing cleanup behavior.
Shield, torch, weapons, Utility items and Sorcery Focus still occupy independent gameplay slots.

Existing owner-only ZDO key reddeq.utilitysorcery.focus_visual carries the stable Focus ID.
Only the actual local character owner publishes it; temporary server ownership of a remote
representation cannot erase it using an empty remote inventory.
Other clients and late/streamed-in representations create their own local rune and animate it locally.
No new network field, RPC, authority rule or gameplay source of truth was added.
Missing shader/texture/attachment only disables cosmetic rendering, never Focus stats or casting.
Dedicated/headless servers skip graphics resource creation.

## Validation and Valheim checklist

Release build against real installed game/BepInEx/Jotunn assemblies succeeded:
328 checks, 0 errors, no new warnings.
The two pre-existing MSB3277 reference conflicts remain: System.Net.Http and System.IO.Compression.
Five new checks verify the actual assembly resource, PNG signature, dimensions and eight-bit RGBA metadata.
Embedded bytes and alpha channel were also independently inspected using the supplied image.

No live Valheim/Unity GPU tests were performed. Required checks:
1. Install built DLL, restart Valheim, equip the existing Mark and look for the pale-blue Berkana rune.
   Check the successful embedded-rune log and actual shader name.
2. Confirm transparent corners, readability in day/night/interiors and with Bloom off.
   Check that walls occlude the rune and overlapping transparent effects sort acceptably.
3. Remove/re-equip rapidly and replace equipped Mark: exactly one rune or none.
4. Run, attack, block with a shield, hold a torch, swim and emote.
   Test male/female models, gloves/armor and camera angles; tune Offset/Rotation/Size if needed.
5. Verify about 1.5 cm gentle floating and 2.5-second weak glow pulse, without rotation/flashes.
6. Test logout/login, world changes, death/respawn, Mark drop/removal and missing-camera transitions.
7. Host and remote client observe equip/remove independently. Test late join, reconnect and
   streaming a remote character out/in; dedicated server must not initialize graphics.
8. Confirm Focus bonus and Shift still work if cosmetic assets cannot be created.

Scope deviation: none. Supplied texture location was retained instead of creating a duplicate under Assets.
Next work is in-game visual/multiplayer validation; no other tiers or sorcery mechanics were implemented.

## Character-selection preview correction

FejdStartup.SetupCharacterPreview intentionally disables ZNetView initialization, then loads the character inventory.
The visual controller now recognizes only the exact Player returned by FejdStartup.GetPreviewPlayer and reads its equipped Focus flags without ZDO or gameplay authority.
A narrow SetupCharacterPreview hook attaches the cosmetic controller after loading and scopes preservation of already-equipped Focus flags during native EquipInventoryItems.
No preview stats, inventory slot, saved profile, input or networking authority is modified.
World Players retain their existing owner/ZDO path. Offset is unchanged.

Changed: SorceryEquipmentHooks.cs, SorceryFocusVisualController.cs and this document.
Build: 328 checks passed; 0 errors, two existing MSB3277 warnings.
Manual validation still required: equip Mark, logout to character selection, rotate preview, switch to a character without Mark and back, then enter a world; also check a saved unequipped Mark stays invisible.
## Inventory icon

The existing Mark now uses a runtime-generated 256x256 Sprite from the same embedded rune alpha.
SorcerersMarkIconPixels resamples the rune with a 24px transparent border, applies a separable Gaussian
blur (sigma 6px, radius 18px), and composites a bright pale-blue core over a weaker blue halo.
The halo is baked into the Sprite, so normal inventory/hotbar UI needs no special material, Bloom,
frame updates or extra networking. This is a static glowing icon, not a pulsing UI animation.
Source PNG, hand visual, equipment rules, stats and acquisition are unchanged.

Created: src/Items/SorcerersMarkIcon.cs and src/Items/SorcerersMarkIconPixels.cs.
Changed: src/Items/SorcerersMark.cs, tests/Program.cs and this report.
The icon is assigned to the existing custom item's SharedData.m_icons during registration.
One Sprite/Texture2D is retained; the temporary source texture is destroyed after generation.
Owned icon resources are released at shutdown or on registration/generation failure.
Headless servers skip generation; errors retain the vanilla placeholder without breaking item registration.

Build: 334 checks passed, 0 errors, two pre-existing MSB3277 warnings; no new warnings.
Manual test: restart with the new DLL; inspect an existing Mark in inventory, hotbar and tooltip,
on normal/dim inventory backgrounds and different UI scales. Confirm a readable rune, soft halo,
transparent corners, unchanged equip behavior, and no icon-generation warning.
Unity Sprite creation and actual in-game appearance have not been live-tested.
