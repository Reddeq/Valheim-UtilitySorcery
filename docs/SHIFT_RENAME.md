# Переименование способности в Shift

Во всех поддерживаемых файлах проекта используется Shift: исходники, имена классов/namespace, gameplay ID, modifier ID, поля JSON, prefab ID шкуры, ключи локализации, RPC, config, audio registry/resources, генераторы, команды и документация. Предыдущие незакоммиченные изменения сохранены.

Основные текущие имена:

- AbilityIds.Shift = `shift`.
- ModifierIds.AirShift = `airShift`; отдельное булево поле — `abilities.shift.airShiftEnabled`.
- Предмет — `ReddeqUS_ShiftRuneHide`, иконка — `shift_rune_hide.png`.
- Код способности — `src/Abilities/Shift/`; классы ShiftAbility, ShiftTargetResolver, ShiftTeleport и связанные системы.
- RPC — `reddeq.utilitysorcery.rpc.shift.effects.v1`, `reddeq.utilitysorcery.rpc.shift.sound.v1` и `reddeq.utilitysorcery.rpc.runic_deer.shift.v1`.
- Основная секция config — `[Shift]`; связанные sound/VFX/resource entries и ShiftDistance оленя также согласованы.
- Localization — `reddequs_ability_shift_*`, `reddequs_modifier_air_shift_*`, `reddequs_item_shift_rune_hide_*`.
- Аудио — `assets/audio/shift.wav`; модификаторы — `assets/ui/trance/modifiers/shift/air_shift.png` и остальные файлы этой группы.

Выполнено 33 переименования файлов и обновлено 108 существующих текстовых файлов. Дополнительно создан tests/ShiftNamingChecks.cs с проверкой отсутствия прежнего написания в поддерживаемых путях/текстах и manifest resource names. В tests/Program.cs подключена эта проверка.

Игровые расчёты, последовательность операций, значения баланса, рецепты и сетевые payload не менялись: C# сверены с исходным состоянием с учётом замены имени и добавления вызова нового теста. Изменение имени не превращает телепорт в другую механику.

Два документационных PNG-превью перерендерены из исходных генераторов с подписью Shift Rune Hide. Попиксельное сравнение подтвердило изменения только в области этой подписи (по 348 пикселей); изображения предметов сохранены. Байты всех игровых изображений и звуков не менялись. Архивные текстовые отчёты также приведены к текущей терминологии; история Git не переписывалась.

## Проверки

- Полная Release-пересборка mod + FrameworkChecks на реальных Valheim/BepInEx/Jötunn/Unity assemblies успешна: 0 ошибок. Остались два прежних MSB3277 (System.Net.Http и System.IO.Compression), новых C# предупреждений нет.
- Все **2151 проверки** пройдены; прежнее функциональное покрытие сохранено.
- EN/RU: по 130 ключей, 0 ошибок и предупреждений. Все 20 сценариев localization validator пройдены.
- Изменения ключей/текстов EN/RU согласованы с новым каталогом токенов; ссылки на ресурсы проверены через настоящую собранную DLL.
- DLL и все 12 translation JSON установлены автодеплоем в Test; SHA-256 установленных файлов сверены с результатом сборки.
- git diff --check выполнен без ошибок.

Valheim не запускался. Осталась ручная проверка обычного/Air Shift, Defensive/Offensive Shift, изучения и включения модификаторов, экипировки/визуалов Метки, эффектов/звука, поведения оленя, повторного входа, hot reload и single-player/listen/remote/dedicated сценариев с одинаковой сборкой на всех peers.

Отклонений от запроса нет. Алиасы и миграторы прежних ID/полей/конфига не добавлены; старые тестовые персонажи, миры и cfg могут быть несовместимы. Пользовательские сохранения и настройки не удалялись. Следующий этап — ручная игровая приёмка.

## Файлы

Созданы `tests/ShiftNamingChecks.cs` и этот отчёт; список существующих обновлённых и переименованных файлов приведён ниже. Временные снимки/проверочные скрипты остаются в игнорируемой .tools.

Дополнительно обновлены только подписи в `docs/ITEM_ICONS_PREVIEW.png` и `docs/ITEM_WORLD_MODELS_PREVIEW.png`.

Переименованные файлы (актуальные пути):

- `assets/audio/shift.wav`
- `assets/icons/items/shift_rune_hide.png`
- `assets/ui/trance/modifiers/shift/active_defensive_shift.png`
- `assets/ui/trance/modifiers/shift/air_shift.png`
- `assets/ui/trance/modifiers/shift/offensive_shift.png`
- `assets/ui/trance/modifiers/shift/passive_defensive_shift.png`
- `docs/SHIFT_AUDIO.md`
- `docs/SHIFT_VFX.md`
- `src/Abilities/Shift/DefensiveDodgeClock.cs`
- `src/Abilities/Shift/DefensiveShiftConfig.cs`
- `src/Abilities/Shift/DefensiveShiftController.cs`
- `src/Abilities/Shift/DefensiveShiftDamagePolicy.cs`
- `src/Abilities/Shift/DefensiveShiftHooks.cs`
- `src/Abilities/Shift/DefensiveShiftRules.cs`
- `src/Abilities/Shift/DefensiveShiftService.cs`
- `src/Abilities/Shift/DefensiveShiftTargetResolver.cs`
- `src/Abilities/Shift/OffensiveShiftConfig.cs`
- `src/Abilities/Shift/OffensiveShiftFacing.cs`
- `src/Abilities/Shift/OffensiveShiftRules.cs`
- `src/Abilities/Shift/OffensiveShiftTargetResolver.cs`
- `src/Abilities/Shift/ShiftAbility.cs`
- `src/Abilities/Shift/ShiftBalance.cs`
- `src/Abilities/Shift/ShiftDestinationValidator.cs`
- `src/Abilities/Shift/ShiftSurfacePolicy.cs`
- `src/Abilities/Shift/ShiftTargetResolver.cs`
- `src/Abilities/Shift/ShiftTargetResult.cs`
- `src/Abilities/Shift/ShiftTeleport.cs`
- `src/Audio/ShiftAudioSystem.cs`
- `src/Audio/ShiftSoundValidation.cs`
- `src/Creatures/RunicDeerShift.cs`
- `src/Effects/ShiftEffectsEmitter.cs`
- `src/Effects/ShiftEffectsSystem.cs`
- `src/Effects/ShiftVfxSystem.cs`

Обновлённые текстовые файлы:

- `AGENTS.md`
- `assets/icons/items/prompts.json`
- `docs/config_example.cfg`
- `docs/CONFIG_HOT_RELOAD.md`
- `docs/DEFENSIVE_SHIFT.md`
- `docs/DREAM_SYSTEM_MVP.md`
- `docs/DYNAMIC_MARK_RUNES.md`
- `docs/PERMANENT_MARK.md`
- `docs/IDENTIFIER_AUDIT.md`
- `docs/INTERNAL_IDENTIFIER_UNIFICATION.md`
- `docs/ITEM_ICONS.md`
- `docs/LOCALIZATION_KEY_UNIFICATION.md`
- `docs/MARK_ABILITY_REACTION.md`
- `docs/MILESTONE_10_MULTIPLAYER.md`
- `docs/MILESTONES_4_6.md`
- `docs/MILESTONES_7_9.md`
- `docs/NAMING_CONVENTIONS.md`
- `docs/OFFENSIVE_SHIFT.md`
- `docs/PASSIVE_INDICATORS.md`
- `docs/PREFAB_ID_UNIFICATION.md`
- `docs/PROGRESSION_FOUNDATION.md`
- `docs/PROGRESSION_PROTOTYPE.md`
- `docs/RUNIC_BEAR_TELEKINESIS.md`
- `docs/RUNIC_DEER_EARLY_PROGRESSION.md`
- `docs/SHIFT_AUDIO.md`
- `docs/SHIFT_VFX.md`
- `docs/SORCERY_VFX_SFX.md`
- `docs/SPEC.md`
- `docs/TELEKINESIS_DE.md`
- `docs/TELEKINETIC_BINDINGS.md`
- `docs/TRANCE_RUNE_UI.md`
- `docs/TRANCE_SIMPLIFIED_UI.md`
- `docs/VALHEIM_MCP_VALIDATION.md`
- `docs/VALIDATION.md`
- `LOCALIZATION.md`
- `README.md`
- `ReddeqsUtilitySorcery.csproj`
- `src/Abilities/Shift/DefensiveDodgeClock.cs`
- `src/Abilities/Shift/DefensiveShiftConfig.cs`
- `src/Abilities/Shift/DefensiveShiftController.cs`
- `src/Abilities/Shift/DefensiveShiftDamagePolicy.cs`
- `src/Abilities/Shift/DefensiveShiftHooks.cs`
- `src/Abilities/Shift/DefensiveShiftRules.cs`
- `src/Abilities/Shift/DefensiveShiftService.cs`
- `src/Abilities/Shift/DefensiveShiftTargetResolver.cs`
- `src/Abilities/Shift/OffensiveShiftConfig.cs`
- `src/Abilities/Shift/OffensiveShiftFacing.cs`
- `src/Abilities/Shift/OffensiveShiftRules.cs`
- `src/Abilities/Shift/OffensiveShiftTargetResolver.cs`
- `src/Abilities/Shift/ShiftAbility.cs`
- `src/Abilities/Shift/ShiftBalance.cs`
- `src/Abilities/Shift/ShiftDestinationValidator.cs`
- `src/Abilities/Shift/ShiftSurfacePolicy.cs`
- `src/Abilities/Shift/ShiftTargetResolver.cs`
- `src/Abilities/Shift/ShiftTargetResult.cs`
- `src/Abilities/Shift/ShiftTeleport.cs`
- `src/Audio/ShiftAudioSystem.cs`
- `src/Audio/ShiftSoundValidation.cs`
- `src/Core/AbilityIds.cs`
- `src/Core/ConfigReloadValidation.cs`
- `src/Core/ModConfig.cs`
- `src/Core/SorceryAssets.cs`
- `src/Core/SorceryConfigSections.cs`
- `src/Core/SorceryPrefabIds.cs`
- `src/Core/SorceryRpcIds.cs`
- `src/Creatures/RunicDeerConfig.cs`
- `src/Creatures/RunicDeerContent.cs`
- `src/Creatures/RunicDeerDamageController.cs`
- `src/Creatures/RunicDeerPresentation.cs`
- `src/Creatures/RunicDeerShift.cs`
- `src/Debugging/DebugSkillCommand.cs`
- `src/Effects/ShiftEffectsEmitter.cs`
- `src/Effects/ShiftEffectsSystem.cs`
- `src/Effects/ShiftVfxSystem.cs`
- `src/Effects/SorceryEffectSystem.cs`
- `src/Equipment/PassiveShiftIndicatorAdapter.cs`
- `src/Equipment/SorceryEquipmentHooks.cs`
- `src/Items/EarlyProgressionItemIcons.cs`
- `src/Items/EarlyProgressionItems.cs`
- `src/Items/EarlyProgressionItemVisuals.cs`
- `src/Localization/SorceryLocalizationKeys.cs`
- `src/Plugin.cs`
- `src/Progression/EarlyProgressionConfig.cs`
- `src/Progression/PlayerSorceryData.cs`
- `src/Progression/ResourceProgressionService.cs`
- `src/Progression/SorceryPersistence.cs`
- `src/Progression/SorceryProgression.cs`
- `src/UI/AbilityUI.cs`
- `tests/AudioChecks.cs`
- `tests/ConfigReloadChecks.cs`
- `tests/DefensiveShiftChecks.cs`
- `tests/EarlyProgressionChecks.cs`
- `tests/EffectsChecks.cs`
- `tests/FrameworkChecks.csproj`
- `tests/InternalIdentifierChecks.cs`
- `tests/MarkClaimChecks.cs`
- `tests/MarkReactionChecks.cs`
- `tests/OffensiveShiftChecks.cs`
- `tests/PrefabIdChecks.cs`
- `tests/Program.cs`
- `tests/ProgressionFoundationChecks.cs`
- `tests/RunicBearChecks.cs`
- `tests/TelekinesisChecks.cs`
- `tools/GenerateTranceAssets.ps1`
- `Translations/English/abilities.json`
- `Translations/English/items.json`
- `Translations/Russian/abilities.json`
- `Translations/Russian/items.json`
