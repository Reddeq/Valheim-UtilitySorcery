# Private Odin awakening encounter

The graphical client owns its encounter. The native Odin and raven prefabs supply read-only transform, mesh, skin and material data. No native NPC is instantiated; no network view, collider, AI, RPC, ZDO or native NPC script is added to the encounter. Idle and flight animation clips are sampled when available. The permanent Mark uses the existing owner-character progression transaction and ordinary Mark visibility synchronization. The dedicated server creates only the location query service, not an encounter controller.

Defaults: 300 seconds of active play (Progression.AwakeningDelaySeconds), a dynamically selected vanilla StoneCircle, 5–16 m between stops, 3 m touch distance. The server queries its location registry and returns one eligible circle within 1800 m only to the requesting character's peer. The route screens straight-line terrain for water and uses local loaded terrain/LOS for short steps. Failed or blocked destinations are temporarily excluded. Odin appears only near the selected circle, at its verified clear center, after the raven flies to a sampled natural stone top. The raven remains perched and a subtle local point light illuminates the encounter. No terrain, pillar materials or world lighting settings are modified. This is a conservative route heuristic, not full navigation. Use the existing vanilla interaction input latch so touching Odin consumes the same E/controller press rather than also opening or picking up a world object. Local blue-white screen flash, then the private Hugin model with a localized tutorial subtitle. This is not a native Raven tutorial entry. No remote grant request is exposed.

The timer is stored in character custom data; interrupted meetings restart from the beginning. No unsafe landing is selected if ground, slope, water, clearance or line of sight checks fail. If Hugin cannot find a safe landing, the tutorial subtitle still appears. No attempt is made to modify vanilla Odin appearances or normal tutorial ravens.

## Verification

- Build the real game assemblies and run framework checks.
- With two fresh characters on a dedicated server, set the delay to 0 for testing. Both may follow their own ravens (even to the same circle) at the same time and must never see the other's private actors or flash.
- Only a character that touches its Odin gets the Mark; the normal Mark visual can be visible to others. Check reload, death, disconnect, terrain, water and UI input.
- Verify native raven prefab discovery and visual pose in the installed game; the model and animation were not tested in Unity here.

## Repeatable test command

Enable Progression.DebugMode and run `sorcery awakening path` as host/admin with a living local character. Close the console. The command discards any current private encounter and starts the same circle search without the time gate, even if the character is awakened. Awakened characters replay the effects and tutorial without calling the permanent grant; fresh characters use the normal grant upon touch. No progression reset. Server validates the debug request separately, and test mode is session-local.

Troubleshooting: the test command emits `[AwakeningPath]` messages in BepInEx LogOutput.log, covering gameplay/terrain gates, registry search, selected circle, Hugin source and visible-renderer creation. Hugin is selected from the actual native Raven component, including inactive objects, and its visual subtree is revealed without running NPC scripts.

Valheim 1.0.31 compatibility: inspect runtime location metadata (m_prefabName field or property, then the soft reference's stored m_name/Name if available, then m_name on the definition). Cache the result per definition during each registry scan. Do not bind directly to SoftReference.Name or ZoneSystem.m_locationsByHash; these are not consistently available across reference and runtime assemblies.

Runtime presentation: instantiate the native NPC under an inactive staging parent. Strip every component except an explicit presentation allowlist before activation. Preserve the native Animator/controller, original hierarchy, renderers, embedded audio and particles; disable animation events/root motion and reject executable state-machine behaviours. Drive the native controller's flight and talk parameters if present. No ZDO is created, and no existing NPC is modified. Native scripted EffectList calls are not automatically reproduced.

Hidden native Hugin: activate the body mesh and all ancestors, enable its renderers, clear forceRenderingOff, and reveal the Animator/skeleton path on the inactive stripped clone. Resolve visual references whether they are GameObjects or Components; fall back to actual mesh renderers, excluding tutorial markers. Validate visible body meshes after activation and log the count.

Guide attention: first landing is approximately 6 m toward the camera if terrain permits; then normal route stops. Play native sfx_hugin_kaw (fallback sfx_raven_kaw) clips on a local spatial AudioSource at appearance, landing and every 5–8 seconds while guiding. No SFX prefab is instantiated. Debug logs include body bounds, layer, visibility and camera viewport coordinates. Native hidden renderer property blocks/LOD are cleared on the private raven only.

Native Raven appearance: after its controller initializes, fire the native teleportin trigger once per Animator (if present). The private presentation component caches the selected body renderers and repairs their activation after animation evaluation in LateUpdate; it never reveals unrelated tutorial meshes. The body diagnostic refers to that same selected renderer, rather than an arbitrary inactive SkinnedMeshRenderer.

Teleport guidance: each stop creates a fresh private raven so the native teleportin trigger runs at every appearance. Old actor disappears immediately with local native departure FX; new actor plays arrival FX and caws. Native Raven EffectList data is read without invoking EffectList.Create, and effect prefabs are stripped under inactive staging before activation; fallback uses available raven FX. No flight interpolation or Playables remains. Effects expire after eight seconds and are cleared when the encounter ends.

Raven position regression: native appearance animation can move the selected body tens of meters away from the correct actor root. Capture the placed local rig before animation, correct gross renderer/root-bone translations after animation in LateUpdate, and if bounds remain displaced over three frames, disable the private Animator and restore the captured local pose. Teleport effects and caws remain independent. Never move the gameplay root or the original Hugin to correct visuals.
