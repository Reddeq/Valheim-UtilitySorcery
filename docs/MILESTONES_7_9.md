> Исторический отчёт: предметная Метка и её экипировка удалены. Актуальное поведение описано в [Постоянной Метке](PERMANENT_MARK.md). Старые действия из этого отчёта больше не применяются.

# Milestones 7–9 — Sorcery Focus and Sorcerer's Mark

Implemented only the logical Focus equipment slot, the first Focus item, and the generic ability requirement.
No altar, upgrades, second Focus/ability, custom assets, inventory overhaul or custom networking.

## Review of Milestones 1–6

- Local input attaches/detaches its controller when the local Player changes; dedicated servers have no input execution.
- Controller already owns generic affordability, resource reservation/refund, cooldown and successful XP.
  Focus validation fits before those operations and before target resolution.
- Shift remains unchanged and knows nothing about equipment or Mark's prefab.
- Native custom skill persistence and versioned Air Shift player JSON remain unchanged.
- Stable skill, ability, progression and input IDs remain unchanged.
- Real Valheim and Jotunn assemblies were inspected for native equipment switches, ItemData saving,
  load order, maximum Eitr calculation, regeneration, death/drop flow, UI equipment flag and item registration.
- No public vanilla/Jotunn custom-slot or Eitr-calculation extension was found.
  Existing Inventory.m_onChanged is used for inventory reconciliation instead of frame polling.

## Created files

- src/Equipment/SorceryFocusStats.cs — Focus-owned maximum Eitr bonus.
- src/Equipment/SorceryFocusRegistry.cs — ordinal stable prefab classification and current stat provider.
- src/Equipment/SorceryEquipmentService.cs — generic per-player equipment access and native stat recomputation.
- src/Equipment/SorceryFocusSlot.cs — actual equipped ItemData reference, inventory lifecycle and load guard.
- src/Equipment/SorceryEquipmentHooks.cs — narrow native equipment/stat/tooltip/save-load integration.
- src/Items/SorcerersMark.cs — Jotunn item and temporary stationless recipe.
- docs/MILESTONES_7_9.md — this report.

## Changed files

- src/Plugin.cs — composition and cleanup.
- src/Core/ModConstants.cs — stable Mark and localization identifiers.
- src/Core/ModConfig.cs — Equipment.SorcerersMarkEitrBonus, default 20.
- src/Abilities/AbilityController.cs — injected equipment service and generic Focus requirement.
- src/Abilities/AbilityResult.cs — appended RequiresFocus, preserving earlier enum values.
- src/Input/SorceryInput.cs — passes equipment service and shows localized rejection feedback.
- src/Localization/LocalizationLoader.cs — English/Russian item, Focus, bonus and failure strings.
- ReddeqsUtilitySorcery.csproj — actual assembly_guiutils reference for native tooltip localization.
- tests/Program.cs — Focus registry/stat validation.
- README.md and docs/VALIDATION.md — current scope and manual checks.

## Slot mechanism and Harmony

One component belongs to each Player and caches the actual inventory ItemData reference.
An equipped registered Focus has ItemData.m_equipped=true. No vanilla equipment-reference field is assigned:
Utility, trinket, left/right hand, armor and weapon slots stay independent.
The service verifies inventory membership, equipped flag and classification whenever the slot is read.
Inventory change notifications clear removed references and deterministically repair duplicate equipped Focus flags.
Equipping another registered Focus clears the earlier flag; ordinary items fail classification.

The native equipment switches enumerate fixed vanilla slots; Misc cannot be equipped without interception.
Narrow Harmony patches mark only registered Focus items equipable, route Humanoid.EquipItem/UnequipItem,
and answer IsItemEquiped from the logical slot. Native right-click and hotbar ToggleEquipped then work.
The native inventory equipped indicator reads m_equipped, so it also works.
The native tooltip adds localized Focus classification and the live configured bonus.
No new inventory panel or dedicated visual slot is implemented; that optional presentation remains future work.

Player.GetTotalFoodValue is patched because vanilla UpdateFood periodically replaces maximum Eitr.
Player.Load is guarded because inventory is read before saved maximum/current Eitr.
UnequipAllItems and UnequipDeathDropItems are extended because native death/drop decisions enumerate only vanilla slots.
There are no Update patches, input patches, transpilers, custom RPCs or additional dependencies.

## Persistence and inventory edge cases

Valheim ItemData.Save/Load already serializes m_equipped and the item prefab identity inside native inventory data.
Focus uses that existing format; no duplicate item JSON, detached HasMark flag, new save key or migration is necessary.
PlayerSorceryData and its version remain unchanged.
During Player.Load resource recomputation is deferred until native load completes. Equipped-item restoration is idempotent.
The component unsubscribes its inventory callback on destruction without clearing saved flags.

Removal/drop clears the slot immediately through inventory notifications; native DropItem also invokes UnequipItem.
A direct inventory reload reconciles newly loaded ItemData references.
Normal death unequips Focus along with native equipment before moving inventory to the grave.
World modifiers retaining equipped items retain Focus too; modifiers deleting/losing equipment follow native decisions.
These load/death/transfer behaviors have been statically reviewed and require gameplay tests.

## Classification and Eitr

Stable production prefab ID from SPEC: ReddeqUS_SorcerersMark.
Registry maps that ID to a stat provider; localized names and object-name heuristics are not used for classification.
Utils.GetPrefabName resolves the native ItemData.m_dropPrefab identity.
Amber supplies only a temporary vanilla appearance/icon. The item type is neutral Misc, stack/quality cap 1,
no durability or inherited equip/set status effect, and instant native equip interaction.

Maximum Eitr is computed from fresh native food values plus the currently equipped definition's MaxEitrBonus.
There is no add/subtract accumulator and saved maximum is never used as the base for adding the bonus.
Equip/unequip recomputes via cached delegates to actual GetTotalFoodValue and SetMaxEitr without advancing food timers.
Native SetMaxEitr leaves current Eitr unchanged on an increase and clamps it on a decrease.

Statically verified expected outcomes with default bonus:
- 0/0 -> equip -> 0/20.
- 30/80 -> equip -> 30/100.
- 15/20 -> remove without food -> 0/0.
- 50/100 -> remove with food base 80 -> 50/80.
- Re-equip adds capacity only; it does not recover the Eitr spent on Shift.
- Repeated calculations and reload yield exactly one current definition bonus.
- Configuration changes are reflected by the next ordinary native food-stat recomputation.
- Regeneration and current Eitr ZDO writes remain vanilla.

## Ability requirement

Controller checks HasSorceryFocus after selected ability lookup and before cooldown, cost, target search and spending.
It rechecks Focus after ability validation before reserving Eitr.
Missing Focus returns RequiresFocus and the input layer displays $reddequs_message_focus_required.
No teleport, spend, cooldown or XP occurs. SelectedAbilityId is unchanged after unequip.
The check applies to every registered ability, including opted-in debug abilities.
Shift has no Mark-specific branches.

At default world Eitr rate, full Mark capacity affords one skill-0 Shift or two skill-100 Shifts.
Current Eitr is initially unchanged on equip and must regenerate normally.

## Recipe and multiplayer

Registration uses PrefabManager.OnVanillaPrefabsAvailable, the verified current Jotunn event.
CustomItem(ReddeqUS_SorcerersMark, Amber, ItemConfig) is submitted via ItemManager.AddItem.
ItemConfig specifies output Amount=1, Enabled=true, empty CraftingStation/RepairStation,
and RequirementConfig(Resin,1,0,false). Jotunn GetRecipe leaves its station reference null.
Thus native inventory crafting requires 1 Resin and no station; ordinary material discovery rules still apply.
The recipe is intentionally temporary. Its visibility and crafting result still need an in-game check.

Inventory/item equipment belongs to each owning character; there is no global current Focus.
A stat calculation accesses the particular Player's slot. Remote representations do not execute local input.
Valheim already saves character inventory and replicates current Eitr through its owner UpdateStats ZDO write.
The invisible logical Focus adds no model or remote effect needing a new RPC.
Install matching content on server and clients; test host, remote client and dedicated server before release.
Dedicated operation does not require local Player, camera or HUD.

## Validation, limitations and scope

Release build against actual game/BepInEx/Jotunn assemblies succeeded.
79 checks passed, including 12 new registry/stat checks; they do not simulate Unity equipment or multiplayer.
0 errors and no new warnings. The two existing MSB3277 conflicts remain:
System.Net.Http and System.IO.Compression. No warnings are suppressed and no fake APIs/stubs were created.

See docs/VALIDATION.md for the full manual checklist.
No gameplay deviation from SPEC is intended. The suggested SorceryFocusValidator responsibilities are implemented in the registry/service rather than a separate forwarding class. A separate visual inventory slot is deferred as explicitly allowed by this task.
The Resin recipe and Amber appearance are temporary as requested.
Milestones 7–9 stop here. The next agreed milestone should be selected by the user; no altar work was started.
