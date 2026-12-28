# Changelog / Изменения

## 0.17.0 - Anomalous Creatures

- Added Shifted and Slowing creatures, with distinctive health bars, angular Clairvoyance outlines and unique effects. Anomalous creatures can occasionally spawn naturally.
- Anomaly closures now start hunts for anomalous creatures. Earn Arcane Knowledge from their kills, with rewards scaled by biome. Anomalies are rarer, and unfinished hunt budgets are preserved.
- Choose one of two floating rune stones to learn a new ability or modifier, with a new ritual and audiovisual effects.

**Multiplayer:** Update the server and all clients together. Creature modifiers, hunt persistence and reward synchronization introduce new network and save data.

## 0.16.4 — Raven Flight

- Reworked the raven guide: natural takeoff, flight and landing instead of teleporting, with improved route selection.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.16.3 — Trance UI & Branding

- Improved trance responsiveness, one-click ability slot fan, and consistent button and rune sounds.
- Updated the mod icon and short description.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.16.2 — Trance Lightning

- Added atmospheric lightning in the trance mist, colored by learned abilities.
- Varied discharge shapes and cloud illumination. Respects ReduceScreenEffects.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.16.1 — Mark Card & Input Settings

- Simplified the Sorcerer's Mark card: removed the awakened/permanent Mark message and the Rested and Resting regeneration rows. Base regeneration, available capacity, upgrades, and actual regeneration mechanics are unchanged.
- Added two editable controls directly to the Mark card in Sorcery Trance: use ability and switch ability. Click the current binding and press the desired key or shortcut. Changes take effect immediately and are saved in the client-local mod configuration; no restart is needed.
- Both controls support the middle and side mouse buttons (Mouse 3–5), including modifier combinations and press-and-hold abilities. Left and right mouse buttons remain reserved for Trance navigation. Esc cancels rebinding, and using the same physical key for both actions is rejected.
- Ability descriptions and the awakening tutorial now show the configured ability binding, including readable mouse button names in English and Russian. Added regression checks for the Mark card, key capture, conflicts, and mouse button mapping.
- Added animated demonstrations of Telekinesis Push and Pull to the README, plus compact Discord and Boosty links.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). Input preferences are client-local; no gameplay mechanics or network formats changed.

## 0.16.0 — Cat's Eye

- Added Cat's Eye, a passive Clairvoyance modifier unlocked through sorcery anomalies. It adapts your vision to darkness and thins ordinary weather fog, but does not clear Mistlands mist.
- Enable it in Sorcery Trance and assign Clairvoyance to any slot. Cat's Eye reserves 6 Concentration at base skill level without a cast or ongoing drain. Active Clairvoyance is unchanged.
- Updated the Clairvoyance modifier icons and documented Afterimage and Cat's Eye in both README languages.

**Multiplayer:** Use 0.16.0 on the server and all clients. The vision and fog effects are local to the player.

## 0.15.14 — Concentration HUD Placement

- Moved the Concentration bar below the native adrenaline bar to prevent overlap. The spacing matches the gap between the stamina and adrenaline bars.
- Added a regression check for the new HUD placement.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.13 — Recall: Cleaner Visuals

- Removed the old Recall particles and weapon trail. Only weapon glow and energy threads remain.
- Improved the reliability and cleanup of Recall visual effects.

**Multiplayer:** Update the server and all clients together.

## 0.15.12 — Recall: Telekinetic Threads

- When Recall enters the return phase, three luminous Telekinesis strands wind around the caster's right hand and lower forearm, following the animated hand attachment.
- Returning weapons are wrapped in the same animated energy strands, fitted to their model bounds and following their position and rotation throughout the flight.
- The bindings appear immediately and tighten over 0.1 seconds, then clear on recovery or cancellation. Existing outbound hand particles, weapon glow, particle trail and sounds are preserved.
- Reuse the existing Telekinesis visual settings and verified Recall network state for local and remote presentation. Added regression checks for thread activation and cleanup.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.11 — Spectral Sight Refinement

- Cull creature geometry outside a conservatively padded camera frustum before recording spectral draws. Skip temporary render targets and fullscreen passes when no qualifying submesh is present, and release the camera depth request where safe.
- Respect the existing client-local `[Accessibility] ReduceScreenEffects` setting: reduce hidden silhouette distortion from 5 to 1.5 pixels, pulse amplitude from 16% to 4%, and tremor rate from 1.1 to 0.5 Hz. Preserve the default appearance, outline color, opacity, blur and detection range.
- Fall back to the previous raycast-based creature silhouettes after a managed spectral rendering exception. If that path also fails, disable only creature highlighting while retaining resource halos. Prevent repeated retries of a failed render path until the component is recreated.
- Log the first depth camera attachment at Info and subsequent attachments at Debug only when diagnostic logging is enabled. Retain warnings for rendering and bundle failures.
- Added regression checks for reduced motion and empty render passes, and updated the spectral sight testing documentation. The existing revision 6 shader bundle is unchanged.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.10 — Clairvoyance: Spectral Sight

- Reworked creature perception into a per-pixel, depth-aware effect: exposed and occluded portions of the same creature are distinguished using the camera depth texture, instead of classifying the whole creature by raycasts.
- Exposed creatures retain their native appearance with a subtle surface rim and a stable gold outline. Hidden creatures retain muted translucent faction tints (red for hostile creatures, cool teal for friendly and neutral creatures).
- Added a readable spectral outline using Clairvoyance's existing golden rune color (#FFD278), with a dark contrast keyline for foliage, fog and bright environments.
- Hidden silhouettes and their golden contours now drift, bend and soften with animated distortion, brief tremors and gentle opacity modulation. Depth-dependent attenuation is preserved, while exposed portions remain stable and readable.
- Resolve the nearest animated creature fragments into a private depth mask, then soften and distort only the hidden artwork before compositing. Preserve native scene depth and creature materials.
- Added separate local activation and deactivation sounds for Clairvoyance while retaining its continuous whisper ambience.
- Embedded the tested Clairvoyance shader bundle (style revision 6). Added a local Unity bundle builder, stale-bundle checks, optional cyan/magenta depth diagnostics and regression checks for the visual configuration.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). The new visuals and activation/deactivation audio are local; no network formats changed.

## 0.15.9 — Telekinesis Reliability & Optimization

- Optimize Quick Throw aiming with a reusable raycast buffer and nearest-valid-hit selection, retaining a complete-query fallback for exceptionally dense scenes.
- Use weak keys for the Telekinesis object-radius cache so destroyed or unloaded objects can be collected during long world sessions.
- Reduce Quick Throw diagnostic overhead when logging and debug visuals are disabled; expected rejections now use optional, rate-limited debug logging instead of warnings.
- Preserve launch completion and network notification if an optional skill-experience callback fails after the physical throw and Concentration payment have committed.
- Make Impulse projectile trails distance-based rather than frame-based, preventing particle buildup while stationary and bounding emission during long frames.
- Added regression checks for aim queries, cache lifetime, launch completion, diagnostic logging and Impulse trail sampling.
- Updated the Russian and English README with a Quick Throw demonstration and clarified that thrown weapon damage depends on weapon stats.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.8 — Impulse Synergy

- Impulse now enhances both ordinary Telekinesis throws and Quick Throw, including weapons, ammunition, stones and other eligible physical objects.
- Reuse the existing Impulse balance: +40% launch speed and +25% direct damage for an additional 8 base Concentration, with the normal skill discount. The base combined cost is 15 for ordinary throws and 18 for Quick Throw; the latter's speed cap increases from 45 to 63 m/s.
- If the modifier is unavailable or the combined cost cannot be paid, the throw proceeds without the bonus as long as its base cost can be paid.
- Apply the enhancement once at launch, using a combined Concentration debit and rollback on failed pre-launch setup. Preserve item expenditure, Recall and native weapon projectile behavior.
- Authorize the enhancement on the server and use the authorized speed for trajectory validation, prediction, steering and impact checks. Scale direct damage without amplifying damage-over-time payloads.
- Updated Russian and English Impulse descriptions and added regression checks for authorization, affordability, fallback, speed limits, damage and payment.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). Throw requests and lease snapshots now carry optional Impulse authorization and confirmation data.

## 0.15.7 — Quick Throw Reimagined

Quick Throw is now a dedicated inventory-based combat ability: hold the ability key to prepare a projectile above your left shoulder, aim, and release to throw.

- Quick Throw now uses only the marked bottom-right cell of the normal inventory, including compatible extended-inventory layouts. Throwing objects from the ground remains part of ordinary Telekinesis.
- Added a visual-only preparation stage with the Sorcerer's Mark energy tether, glowing object bindings and the existing Telekinesis hold sound. The real item is extracted only after release and server authorization; Concentration is spent on launch, not while aiming.
- Weapons and ammunition smoothly turn toward the crosshair's world-space target, including vertical aiming and close-range parallax. Spear orientation is corrected independently of arrows and bolts; non-directional items retain their previous orientation.
- Replicate the held projectile and its aim to nearby players, with local interpolation, spatial hold audio, rate-limited aim updates and automatic cleanup on cancellation, ownership changes or expired state. No extra physical network item is created during aiming.
- Improved placement reliability: test the actual rotated colliders and terrain clearance rather than treating the enclosing sphere as a solid obstacle. Try six nearby alternative spawn positions when necessary and revalidate the native item before inventory removal.
- Allow selected ammunition to be thrown one unit at a time while retaining the remaining selected stack. Clear selection when throwing the final unit. Equipped weapons and armor remain protected.
- Removed external drop-policy checks from inventory extraction. Preserve native inventory transactions, server authorization, impact settlement and Recall, and add explicit rejection diagnostics.
- Updated Russian and English Quick Throw descriptions to display the configured ability shortcut; added regression checks for inventory extraction, shoulder presentation, aim replication, orientation and placement.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). This update adds and extends cosmetic player ZDO state for Quick Throw preparation; the existing physical throw and Recall protocol remains in place.

## 0.15.6 — Clairvoyance Optimization

- Reduced global resource catalogue searches from once per second to once every two seconds, while keeping nearby target selection at 250 ms and refreshing immediately on activation.
- Skip resource or creature discovery entirely when all corresponding perception categories are disabled.
- Cache resource Pickable components and fallback collider lists; reject unrelated network objects before unnecessary component lookups. Preserve native and modded resource discovery, highlight range and target limits.
- Move detailed Clairvoyance resource diagnostics behind `[Debug] EnableLogging` at Debug level and avoid collecting diagnostic statistics when disabled. Warnings remain unconditional.
- Added regression checks for disabled categories and catalogue refresh timing.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.5 — Anomaly Interaction & Pause Fixes

- Restore keyboard interaction with private anomalies and Odin even when vanilla skips its interaction block or an optional input transpiler is unavailable. Preserve the shared press latch and held-object priority.
- Freeze the spatial anomaly's 60-second bond lifetime during a real single-player pause on both client and authority. Network retries and reward receipt deadlines remain independent.
- Separate private encounter interaction from deliberate ability casting while preserving hard character-state restrictions and held-object priority.
- Added regression checks for the shared interaction latch, the independent world-interaction gate, and the pause-aware spatial anomaly clock on both client and authority.
- Synchronize the disappearance of both anomaly rift types with the initial absorption shockwave; preserve the later player spectral glitch, audio and reward presentation.
- Include nested visible equipment geometry in spectral Shift departure echoes, arrival contours, stationary flickers, Offensive Shift targeting phantoms and motion trails. Share one player visual collector with LOD, ownership and effect filtering; original equipment materials are unchanged.
- Fix missing rigged leg armor and capes in Shift phantoms by validating the baked equipment pose instead of rejecting padded culling bounds. Use the first available mesh LOD and add bounded per-mesh diagnostic messages.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.4 — Input Compatibility

- Avoid rewriting `Player.HandleRadialInput` when Zen.ModLib is installed. Other gamepad filters remain available; Zen's sit binding takes precedence.
- Run the optional input transpilers at low priority, install them separately from core sorcery hooks, and leave existing IL unchanged when the expected input reads do not match.
- Added a local, restart-required `EnableGamepadGestures` setting under `[Input]` to disable gamepad chords and their native input filters without disabling keyboard casting.
- Added regression checks for Zen's radial-input exclusion and for foreign or unexpected IL in the gamepad and interaction filters.
- Deliberate ability input and sustained casting now respect character state: sitting, stagger, attack, dodge, attachment, death, teleport and cutscenes block casting. Pending gestures and active casting sessions are interrupted without committing a release-to-cast action. Seated Trance access remains available; passive effects and independently suspended objects are not governed by the new input gate.

**Multiplayer:** Update the server and all clients together (patch-version compatibility). No network formats changed.

## 0.15.3 — Telekinesis Reimagined

Telekinesis now feels like a living extension of the Sorcerer's Mark, from the rune itself to the object held in its grasp.

- Replaced the thin particle stream with a layered white-blue energy tether. Its flexible, inertial curve bends in response to movement and settles with damped waves instead of following a rigid straight line.
- Added a luminous core, soft halo, intertwined energy strands, traveling light pulses and sparks that flow along the actual curve.
- Added energy bindings around actively held objects: three glowing strands branch from the tether and wind around the target, adapting to its dimensions and rotating with it. Existing surface glow remains independent.
- Added three animated threads that emerge directly from the visible strokes of the Telekinesis rune, intertwine and merge into the main tether. Their roots follow the Mark's live orientation, scale and movement.
- Added distinct visual transitions for grabbing, releasing, throwing and transferring an object to Suspension. Quick Throw retains its existing preparation and projectile trail.
- Added client-local `TelekinesisTetherWidth` and `TelekinesisObjectWrapEnabled` settings in `[SorceryEffects]`. The existing `ParticleIntensity` setting also controls the new tether and bindings.
- Previously introduced but not documented in 0.15.2: improved vertical Telekinesis control with nonlinear sensitivity relative to the capture angle, separate horizontal distance adjustment, bounded range and the actual captured height as the starting point. Throw direction remains tied to the real aim; transferring an actively held object to Suspension no longer requires exact crosshair alignment, but still requires visibility.
- Added regression checks for tether dynamics, object-wrap geometry and rune attachment, and improved regression coverage for the existing Recall and living-ragdoll attack integrations.
- Added a GitHub Actions build and release pipeline with validated packages and publication guards, and a development support link in the README.

**Multiplayer:** Update the server and all clients together. The new visual effects are calculated locally using existing telekinesis events; no new network messages are required.

## 0.15.2 — Shift Reliability

- Improved both Defensive Shift modifiers in confined spaces, including dungeons. The destination search now tries shorter distances and alternative directions, with improved floor recognition and clearance checks.
- If no safe destination exists, Active Defensive Shift now phases in place with a brief spectral flash, retaining its normal Concentration cost and dodge invulnerability window.
- Passive Defensive Shift can also phase in place to negate the triggering hit. Its existing Concentration reservation and cooldown remain unchanged; no additional invulnerability window is granted.
- Offensive Shift still prefers a rear landing, but can now use diagonal, side or frontal positions when the preferred route is blocked. Landing distance accounts for actual collider surfaces rather than only their bounding box.
- Reworked automatic melee attack assistance to track nearby hitboxes at strike height, with a bounded facing correction immediately before the native swing. This reduces misses against large or moving creatures, particularly when approaching from the side.
- Replaced accumulated root motion with bounded horizontal physics assistance, preserving vertical velocity and collision checks to prevent unintended launches. Pulling stops after the swing resolves; native hit detection, damage and player interruption rules are preserved.
- Added defensive destination and offensive strike diagnostics for debug logging.

**Multiplayer:** Update the server and all clients together for consistent Shift behavior. Existing network message formats are unchanged.

## 0.15.1 — Anomaly Implosion & Repulsion

- Both hidden and spatial anomalies now repel nearby creatures within 30 metres, even when the anomaly is not visible. The effect also applies to animals and tamed creatures, but bosses retain their normal combat behavior.
- Reworked spatial anomaly visuals: removed side-to-side rocking and introduced progressively stronger and faster whole-rift pulses, with a restrained final frequency to keep the motion readable.
- Replaced the abrupt expiry with an implosion: the rift expands, briefly freezes, then collapses to a point as a terrain-following dust shockwave travels inward.
- Added a louder reversed version of the absorption impact sound, synchronized with the implosion. The original absorption and awakening sounds remain unchanged.
- Preserved the 60-second binding deadline, reward rules and private anomaly presentation. Creature avoidance is synchronized through server-published anomaly centers and runs on the creature owner.

**Multiplayer:** Update the server and all clients together for consistent creature avoidance and boss immunity.

## 0.15.0 — Living Ragdolls

Push and Pull now physically knock creatures down without killing them.

- Added living ragdolls to Telekinesis Push and Pull. Creatures retain their native health, damage handling and loot while temporarily losing control of their bodies.
- Added automatic discovery of native ragdolls and procedural physics rigs for creatures without suitable native ragdolls. The development test catalogue registered 115 of 128 candidate prefabs (57 native and 58 procedural), including humanoids, insects, flying creatures, serpents, blobs, Frost Trolls and Gjall. Unsupported creatures use the original force behavior; existing targeting restrictions remain in effect.
- Added smooth recovery from the physical pose into the creature's normal animated state, with support for equipped weapons and creature-specific visual effects.
- Added interruption of ongoing attacks and projectile bursts during knockdown and recovery. Already launched projectiles are unaffected.
- Added owner-authoritative ragdoll physics and server-validated pose synchronization for nearby multiplayer observers.
- Added bounded physics and network budgets, reusable pose buffers and defensive cleanup on death, unload, ownership changes, configuration changes and world exit.
- Preserved mass-dependent Concentration costs, travel distances, native stagger feedback and existing immunity rules from 0.14.5.

**Configuration:** The admin-controlled `ExperimentalLivingRagdoll` setting can disable ragdolls and restore the original Push/Pull movement.

**Multiplayer:** Update the server and all clients together. The creature force protocol now includes ragdoll authorization and pose messages.

## 0.14.5 — Contextual Mark & Telekinesis

Cumulative update since 0.14.3, including the creature force balance introduced in 0.14.4.

- Added experimental gamepad support for sorcery, including ability selection, primary/alternate actions and tap/hold gestures.
- Added contextual feedback to the Sorcerer's Mark: available actions appear around the rune, with primary actions above, alternate actions below and hold actions on the left. Alternate symbols appear only while the corresponding input modifiers are held.
- Improved contextual icon readability, contrast and fade transitions. Feedback is available by default during eligible gameplay; the optional activity timer remains configurable.
- Fixed the conflict between Push and Quick Throw: a short release performs Push, while holding the ability key activates Quick Throw without triggering an extra Push on release.
- Reworked Push and Pull audiovisual feedback, with distinct shockwave profiles, sounds and native stagger feedback.
- Rebalanced Push and Pull: Concentration costs scale with target mass, capped at 32 and 40 respectively before skill discounts. Heavy creatures can be moved farther than before. Contextual availability now checks the actual mass-dependent cost.
- Added server and creature-owner mass validation, preserved refunds for rejected casts and excluded training dummies from creature force.
- Clarified Push and Pull descriptions in English and Russian, including temporary target immunity, configurable shortcuts and a note beside the reference cost explaining its dependence on target mass.
- Added Afterimage for Clairvoyance: detected objects remain highlighted for 10 seconds after deactivation, then fade. The modifier can be discovered through anomalies.
- Added the local `us_dump_creatures` console command for exporting creature prefab masses, combat data, theoretical Push/Pull distances and costs to CSV.
- Updated the mod icon.

**Multiplayer:** Update the server and all clients together. The creature force packet layout changed in 0.14.4.

## 0.14.4 — Creature force balance

- Push and Pull costs now scale with creature Rigidbody mass (up to 32/40 Concentration before skill discounts); heavy creatures travel farther than under the old square-root resistance rule.
- Contextual Mark availability checks the mass-scaled cost. Server and creature owner verify the mass snapshot; rejected effects refund the original payment.
- Excluded the two training dummy prefabs. Creature CSV diagnostics now include skill-zero costs.

**Multiplayer:** Update the server and all clients together (creature force packet layout changed).

## 0.14.3 — New Shift FX

- Reworked player Shift visual and sound effects: a spectral silhouette at departure, a violet aura at arrival and a new rustling sound. The original effects can be restored locally with `UseLegacyShiftEffects`.
- Reworked Offensive Shift: tap the ability key for a normal Shift, or hold it to aim and release to teleport behind a valid target and automatically perform a melee attack with a damage bonus. Releasing without a valid target cancels the cast without consuming Concentration.
- Added a targeting phantom, aim assistance, a charging sound and a pulsing Sorcerer's Mark during Offensive Shift targeting.
- Added attack magnetism to help keep moving targets within melee reach during the automatic attack, with a spectral trail during movement.
- Updated the Offensive Shift description in English and Russian to display the configured ability shortcut.
- Fixed anomaly position validation and updated regression checks for the current ability balance, Trance and awakening systems.

**Multiplayer:** Update the server and all clients together.

## 0.14.0 — Awakening

A major rework of Utility Sorcery. Magic is discovered through exploration rather than dreams.

- Replaced dream-based progression with a mysterious raven encounter and a new awakening ritual.
- Added Clairvoyance, the inner eye that reveals hidden aspects of the world.
- Added two types of sorcery anomalies, with distinct discovery mechanics, atmospheric effects and an absorption ritual. Explore the world to discover abilities, modifiers and Arcane Knowledge.
- Added Push and Pull modifiers for Telekinesis.
- Abilities and modifiers are discovered rather than purchased. The Sorcerer's Mark now has independent capacity and regeneration upgrade prices; additional ability slots cost 50 and 250 Arcane Knowledge.
- Reworked Sorcery Trance with a more compact rune constellation, native-camera transitions, revised descriptions and simplified ability management.
- Added new soundscapes, screen distortions, rune icons and visual effects.
- Improved multiplayer synchronization of spatial anomalies and retry handling for reward delivery.
- Added save migration to schema v7, preserving permanent sorcery progression and the original v6 progression payload.

**Updating from 0.13.4:** Back up your character and world, and finish any active dream before updating. Existing permanent unlocks, slots, Mark upgrades and accumulated currency are retained; unfinished dream runs and their temporary loot are not transferred. Previously awakened characters can experience the new awakening encounter once.

**Multiplayer:** Update the server and all clients together.

## 0.13.4 — Valheim 1.0.30 compatibility

- Fixed dream room catalog initialization and dream entry after Valheim renamed SoftReference.Name to name. Both getter spellings are supported without an external compatibility patcher for Utility Sorcery's own room lookup.

## 0.13.3 — UI fixes

- More UI fixes.

## 0.13.2 — UI fixes

- UI fixes.

## 0.13.1 — No more power scaling

- Removed abilities and modifiers leveling.

## 0.13.0 — UI Beautification Project

- Trance UI changes, more to come.

## 0.12.3 — Progression rebalance

- Changes to new slots and modifiers costs.

## 0.12.2 — Dream music

- Dream music now plays seamlessly.

## 0.12.1 — Dream awakening, Telekinesis and Trance

- All dream enemies, including waves and bosses, have a separate 10% ordinary loot roll with Coins/Food/Utility weights 7:2:1. Drops use current-tier pools and persist with death and pickup receipts, independently of fragment rewards.
- Runic Antler → Trembling Dust → inventory-crafted Weak Dream Potion. Confirmed dream entry grants the permanent Mark, Trance, Shift and one assigned free slot; new weak-potion runs enter without items.
- Permanent purchases use dream fragments: modifier unlocks 1/10/100/1000 per ability; slots 111/999; upgrades cost their target level. Both Mark statistics share its total-level price ladder.
- First dream Eikthyr unlocks Telekinesis. Later Eikthyr runs and other dream bosses grant one native skill level, with durable server choices and character receipts. Ordinary Eikthyr cannot grant magic.
- Generator 16 resets ordinary enemy guarantees/probability every ten floors and does not expand room counts to fit enemies. Legacy floor plans, items, unlocks and spending remain readable; obsolete material/food recipes are disabled. See `docs/DREAMS_AWAKENING_PROGRESSION.md` for migration and verification.

- Trance now keeps the fragment balance and primary actions outside scrolling details. Assign, clear and purchase slots from their own cards; the transparent fragment icon stays on the right with the count to its left.

### Telekinesis throw damage

- Unified ordinary and Quick Throw damage using native weapon/ammo types or capped unit-weight blunt damage. Quick Throw gains 1.2% damage per modifier power; contact speed is a threshold only.
- Confirmed launches spend one durability or consumable unit, including misses. Quick Throw splits one world/inventory unit; ordinary throws keep the whole remaining stack. Preserved native receipts, ownership checks and equipment Recall without autoequip.
- Сервер и клиенты должны обновиться вместе. Release установлен в Test; игровые SP/host/dedicated проверки ещё требуются. Безопасные ограничения отмены/восстановления и таблицы баланса: docs/TELEKINESIS_THROW_DAMAGE_REWORK.md.

## 0.11.0 — Dreams generator 4

- Fixed seed initialization with deterministic SplitMix64 and unbiased bounded choices. New single-theme floors build a 4–6-edge main route before shorter branches and softly discourage consecutive template repeats. Saved generators 1–3 load their exact layouts; historical seedcheck validates stored data without comparing it against generator 4.
- Moved the existing six room definitions and two endcaps to a validated embedded JSON catalog. Dynamically allocate up to 257 safe grid candidates, retaining all previous slots and coordinates. Added RU/EN exhaustion feedback.
- Added opt-in preparation/physics/frame profiling and host-only native geometry comparisons for 6/10/20/40 rooms. Optimized exact 0.325 m candidate sampling and collider ownership checks; production floors remain 6–10 rooms. Unity Physics and dedicated-server acceptance remain manual; see docs/DREAMS_GENERATOR_V4.md.
- Исправлен RNG, добавлены основной маршрут и боковые ветви в рамках одного набора. Каталог вынесен в JSON; области выдаются динамически без переноса старых назначений. Сохранения версий 1–3 продолжают использовать собственные планировки. Добавлены диагностика производительности и точная оптимизация сетки; все участники должны использовать 0.11.0.

## 0.10.0 — Dreams v0.2 (acceptance build)

- Added server-generated 6–10-room floors from six sanitized native Forest Crypt / Sunken Crypt prefabs, enclosed adapters, persisted layouts and bounds, direct vegvisir transitions and separate voluntary waking. Pending transitions retain the previous checkpoint until geometry readiness.
- Empty floors no longer award test Fragments. Native skills, transient character isolation and settlement remain in place. Added layout/graph/seedcheck diagnostics; all peers require 0.10.0. Actual in-game acceptance is pending; see docs/DREAMS_V02.md.
- Добавлены процедурные этажи из 6–10 ванильных помещений, смешивание тематик, переходные секции, сохранение точной планировки и границ, прямой переход через вегвизир и отдельное пробуждение. До подтверждения нового этажа сохраняется предыдущая контрольная точка.
- Пустые этажи больше не выдают тестовые Фрагменты. Все участники должны использовать 0.10.0. Игровая приёмка ещё не выполнялась.

## 0.9.0 — Dreams v0.1 (acceptance build)

- Added potion/bed dream entry, isolated transient character state, per-world runs, server-assigned test floors, suspension/resume, native skill-loss policy and idempotent Fragment settlement. Ordinary character saves project the current activation's ordinary inventory/resources while keeping live native skills and permanent progression.
- Added RU/EN dream HUD/actions and administrator diagnostics through the existing `sorcery dream` router. No potion recipe or procedural generation. All peers must use 0.9.0. In-game acceptance is pending; see `docs/DREAMS_V01.md`.
- Добавлены вход через зелье и кровать, временное состояние воплощения, забеги по мирам, серверные области, тестовые этажи, продолжение, нативный штраф навыков и однократная выдача Фрагментов. В обычное сохранение попадают настоящие предметы и ресурсы, актуальные навыки и постоянная прогрессия.
- Добавлены RU/EN HUD, выбор у выхода и диагностика `sorcery dream`. Рецепта зелья и процедурной генерации нет. Версия 0.9.0 необходима всем участникам. Игровая приёмка ещё не выполнена.

## 0.7.0

- Added an independent character Concentration resource, power levels, fragment upgrades in Trance, migration to save v4 and a separate HUD. Native skills now reduce only Concentration costs and reservations, up to 20%. Vanilla Eitr is unchanged.
- Upgrade prices and caps are explicitly temporary and configurable. Telekinesis keeps its base physics pending approval of power scaling; Air Shift remains level one. Gameplay fragment sources are not added.
- Добавлены собственная Концентрация персонажа, уровни мощности, улучшения за Фрагменты в трансе, миграция сохранений v4 и отдельный HUD. Нативные навыки снижают только расход и резервы Концентрации до 20%; ванильный эйтр не меняется.
- Цены и лимиты явно обозначены как тестовые и настраиваются. Физика Телекинеза остаётся базовой до согласования роста; Воздушный сдвиг ограничен уровнем 1. Игровые источники Фрагментов не добавлены.

## 0.6.21

- A short ability-key press can reclaim your aimed suspended object into ordinary Telekinesis. The server reuses its existing object lease and reserves the holding slot; confirmation releases only that object's maximum-Eitr reserve without refilling current Eitr. A denied reclaim preserves the suspension.
- Короткое нажатие клавиши способности перехватывает собственную подвеску под прицелом в обычный Телекинез. Сервер сохраняет блокировку объекта и занимает слот удержания; после подтверждения освобождается только резерв максимального эйтра этого объекта без пополнения текущего. При отказе подвеска сохраняется.

## 0.6.20

- Added dynamic ability and modifier statistics in Trance, reflecting current skills, configuration and Eitr reservations.
- Added shared Surface Glow effects for held, suspended, thrown and returning Telekinesis objects.
- Includes Suspension and expanded target support from the changes below. All peers must use the same mod version.
- Добавлены динамические характеристики способностей и модификаторов в трансе с учётом навыков, настроек и резервов эйтра.
- Добавлена общая подсветка Surface Glow для удерживаемых, подвешенных, бросаемых и возвращающихся объектов Телекинеза.
- Включены Подвешивание и расширенная поддержка целей из изменений ниже. Всем участникам нужна одинаковая версия мода.

## 0.6.18

- Suspension now supports every target available to ordinary Telekinesis, including dropped items/stacks and fallen logs. Existing pickup, merging and ownership protections remain active.
- Подвеска теперь поддерживает все цели обычного Телекинеза, включая выпавшие предметы/стопки и поваленные брёвна. Сохранены проверки владения и блокировки подбора/слияния.

## 0.6.17

- Added Suspension: multiple carts/ships follow independently, reserve maximum Eitr and leave ordinary Telekinesis available. Includes FIFO release, range warnings, lifecycle cleanup and a new menu icon.
- Added shared ability-key hold priority: suspend held transport, release your aimed suspension, then Quick Throw. Network protocol updated; all peers must use the same mod patch version.
- Добавлена Подвеска: независимое сопровождение нескольких тележек/кораблей с резервом максимального эйтра, FIFO-освобождением, предупреждениями дальности и новой иконкой. Обычный Телекинез остаётся доступным.
- Добавлен общий приоритет удержания клавиши: подвесить удерживаемый транспорт, снять собственную подвеску под прицелом, затем Быстрый бросок. Сетевой протокол обновлён; всем участникам нужна одинаковая версия мода.

## 0.6.16

- Simplified English and Russian modifier descriptions and removed extra Quick Throw assist details from its description.
- Упрощены русские и английские описания модификаторов; из описания Быстрого броска убраны дополнительные подробности помощи при броске.

## 0.6.15

- Added double-click actions in Trance: learn abilities and modifiers, toggle modifiers, and assign or remove abilities from slots.
- Runic Deer now spawn naturally in both Meadows and Black Forest.
- Rebalanced Trembling Neck Tail: 25 health, 8 stamina and 25 Eitr; retains the grilled neck tail's native weight, stack size and regeneration.
- Добавлены действия двойным щелчком в Трансе: изучение способностей и модификаторов, переключение модификаторов, назначение и снятие способностей со слотов.
- Рунные олени теперь появляются естественным образом в Лугах и Чёрном лесу.
- Обновлён баланс Дрожащего хвоста никса: 25 здоровья, 8 выносливости и 25 эйтра; вес, размер стака и регенерация соответствуют жареному хвосту никса.
## 0.6.14

- Added a damage bonus after Offensive Shift: a successful teleport behind a target grants +10–25% damage to the next melee attack, scaling with Shift skill. The buff lasts 3 seconds and is consumed even on a miss.
- Добавлен бонус к урону от Атакующего сдвига: успешное перемещение за спину цели усиливает следующую атаку ближнего боя на 10–25% в зависимости от навыка Сдвига. Баф действует 3 секунды и расходуется даже при промахе.
