# Sorcerer's Mark ability reaction

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

## Behavior

Idle keeps the existing configurable rune colour, glow, configurable shoulder offset, size,
billboarding and bob animation exactly as before. Active reaction blends the
RuneQuad and Glow tint together, boosts glow by 30% by default, and adds a
smooth 2 Hz pulse with at most +/-5% scale. The reaction does not move the rune.
All values are computed from the current idle settings each frame, so colour,
brightness and scale cannot accumulate across casts. The existing shared
unlit material is unchanged; each player's renderers use MaterialPropertyBlock.

Shift starts a one-second reaction only from the existing successful,
owner-validated Shift event. The one second includes a 0.1 s smooth attack and
0.2 s smooth release. It is independent of teleport particles and sound length,
and still starts when either/both of those effects are locally disabled.
Failed casts never reach this event. No teleport/resource/cooldown/modifier,
equipment or progression logic is changed.

## Ability-specific colours

AbilityDefinition now exposes nullable ActivationColor. Its original constructor
and metadata remain available. An additional constructor accepts a Unity Color
before the optional parameter definitions:

```csharp
new AbilityDefinition(id, nameToken, descriptionToken, activationColor, parameters);
```

Explicit ability colours override the configured MarkAbilityActiveColor fallback.
Shift currently uses the fallback, initially #B266FF, so changing this config
also changes Shift's reaction. Future abilities may independently declare
their colours without changes to the rune component or equipment controller.

Overlapping abilities share one reaction timeline per character. The most
recent active ability supplies the colour; switching colours blends over 0.1 s.
After it ends, colour blends back to the newest remaining active ability.
The maximum of the active intensity envelopes keeps the Mark active until
the last reaction ends. Repeating the same ID refreshes its deadline and
starts from its current intensity; it does not create another track or visual.

## API for future sustained abilities

SorcerersMarkVisualController provides internal methods:

- StartInstantAbilityVisual(AbilityDefinition): configured finite duration.
- StartAbilityVisual(AbilityDefinition, float? duration = null): null duration
  holds until explicit completion; finite duration includes release.
- StopAbilityVisual(string abilityId): 0.2 s release on completion/interruption.

The pure AbilityVisualReactionState implements these overlapping timelines.
The controller owns the state; the rune only samples and displays it.
A future ability must call start/stop from its real, validated lifecycle,
including interruption. No fake sustained ability events, new abilities or
unused networking endpoints have been added. Network integration for a future
sustained ability must carry its genuine start/stop through that ability's
validated event; this change only wires the existing Shift event.

Unequip, visual replacement, controller disable/destruction and rune disable
clear all reactions. Death clears them in the existing rune LateUpdate.
Recreated players start idle, and activity is not persisted. Deferred OnDestroy
of a replaced rune cannot clear a reaction on its replacement. Missing visual
objects do not block gameplay; that cosmetic reaction is simply skipped.
Disabling reaction immediately restores Idle on the next visual frame and
clears the timeline; re-enabling does not resurrect an old held reaction.

## Multiplayer

RUS_ShiftEffects_v1 retains its ID and two-position payload. The receiving
component caches its actual Player, validates sender ownership and positional
plausibility as before, then uses that player's focus visual controller.
The ability definition is resolved locally through AbilityRegistry; no arbitrary
remote colour or character reference is accepted, and no animation values
are sent per frame. Native Everybody includes the initiating client exactly once.
No additional RPC or Harmony patch is introduced. Dedicated servers do not
create a rune visual or animate a reaction. Colour and duration config are
client-local, just like the existing rune appearance settings.

## Configuration

Section [MarkAbilityReaction]:

| Setting | Default | Range / meaning |
| --- | --- | --- |
| MarkAbilityReactionEnabled | true | Local display toggle |
| MarkAbilityActiveColor | #B266FF, alpha 1 | Fallback for abilities without ActivationColor |
| MarkAbilityGlowMultiplier | 1.3 | 1–3 |
| MarkAbilityPulseSpeed | 2 | 0.1–10 cycles/s; default period 0.5 s |
| MarkAbilityPulseScale | 0.05 | 0–0.05 |
| MarkInstantAbilityReactionDuration | 1 | 0.3–10 s, including attack/release |

Existing [SorcerersMarkVisual] parameters remain the source of Idle appearance.

## Files

Created:
- src/Equipment/AbilityVisualReactionState.cs
- src/Equipment/MarkAbilityReactionConfig.cs
- tests/MarkReactionChecks.cs
- docs/MARK_ABILITY_REACTION.md

Changed:
- src/Abilities/AbilityDefinition.cs
- src/Equipment/SorcerersMarkVisualAssets.cs
- src/Equipment/SorcerersMarkVisualController.cs
- src/Equipment/SorcerersMarkVisual.cs
- src/Effects/ShiftEffectsSystem.cs
- src/Effects/ShiftEffectsEmitter.cs
- src/Plugin.cs
- tests/Program.cs
- README.md

## Validation

Real Release build succeeded. All 374 checks passed, including 19 new checks
for idle/attack/release timing, exact instant deadline without intermediate
frames, refresh during release, multiple held IDs, stopping the last or an
unknown ID, per-ability colours and fallback, per-player isolation and reset.
Actual Valheim/Unity/BepInEx/Jotunn assemblies were used, without stubs.
Two existing MSB3277 conflicts remain (System.Net.Http and System.IO.Compression).
No new compiler warnings or errors.

No specification deviations in gameplay. The explicit requested reaction is
added despite the original core spec deferring custom effects. Shift cosmetics
continue to publish immediately after successful teleport in the same frame,
as explained in SHIFT_AUDIO.md and SHIFT_VFX.md, rather than before an execution
that could still fail.

## Required Valheim acceptance

1. Install the DLL on participating clients/server and restart. Equip the Mark.
   Verify unchanged Idle offset, bob, size, tint and weak glow, including the
   character selection preview.
2. Cast ground and Air Shift: purple transition over 0.1 s, brighter glow and
   subtle pulse, complete return to the configured Idle within 1 s.
3. Test low Eitr, missing Focus, invalid target and cooldown: no reaction.
4. Repeat Shift before reaction finishes: no duplicates, colour/scale jumps or
   stuck brightness. Disable sound and teleport VFX independently: reaction
   must still work.
5. Unequip during reaction, change focus, die/respawn and reconnect: no stale
   activity. Disable the reaction config during activity: return to Idle.
6. Host and remote client cast independently, then repeat on a dedicated server:
   each observer sees only the corresponding player's Mark react, once.
7. Change idle colour, fallback active colour, pulse/glow and duration; confirm
   restoration uses current Idle config and scale never exceeds +/-5%.
8. Future integration acceptance (not a new ability in this change): drive the
   start/stop API with actual sustained-ability lifecycle, including multiple
   IDs and interruption. Timeline behavior is already covered by pure tests;
   live sustained networking must be tested when such an ability exists.

Appearance, actual RPC delivery and lifecycle interactions in Valheim have
not been live-tested. Next step is game/multiplayer acceptance and visual tuning.
