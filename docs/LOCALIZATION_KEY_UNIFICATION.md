# Унификация ключей локализации

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

Выполнено 27.10.2026 по отдельному запросу пользователя. Все 130 ключей каждого языка переведены на `reddequs_<category>_<subject>_<purpose>` в lowercase snake_case. Вызовы в коде используют `SorceryLocalizationKeys`, сгруппированные по предметам, способностям, модификаторам, существам, сообщениям, командам, экипировке, UI и сновидениям. Имена/описания используют `_name`/`_description`. У рога в ключах используется RunicAntler/runic_antler.

Старые классы, содержащие только токены (SorceryText и TranceText), удалены. Из смешанных классов удалены только константы локализации; gameplay ID и другие значения сохранены. Проверка обязательных английских токенов при обновлении языка теперь обходит весь каталог, включая существ и модификаторы, а не прежний неполный список классов.

В каждом языке шесть файлов, ключи отсортированы. Имена/описания существ вынесены в creatures.json. Команды и общие сообщения находятся в core.json; предметы — в items.json; UI и ресурсные подписи — в ui.json; dream-сообщения и статус сонливости — в dreams.json. Схема загрузки Jötunn/fallback не менялась.

## Созданы

- `src/Localization/SorceryLocalizationKeys.cs`
- `Translations/English/creatures.json`
- `Translations/Russian/creatures.json`
- `tools/LocalizationChecks/CheckValidator.ps1`
- `docs/LOCALIZATION_KEY_UNIFICATION.md`

## Изменены
- `src/Abilities/AbilityController.cs`
- `src/Abilities/Shift/ShiftAbility.cs`
- `src/Abilities/Shift/DefensiveShiftConfig.cs`
- `src/Abilities/Shift/OffensiveShiftConfig.cs`
- `src/Abilities/Telekinesis/TelekinesisAbility.cs`
- `src/Abilities/Telekinesis/TelekinesisIds.cs`
- `src/Core/ConfigReloadCommand.cs`
- `src/Core/ModConstants.cs`
- `src/Creatures/RunicBearConfig.cs`
- `src/Creatures/RunicBearContent.cs`
- `src/Creatures/RunicBearDebug.cs`
- `src/Creatures/RunicDeerContent.cs`
- `src/Creatures/RunicDeerDebug.cs`
- `src/Debugging/DebugAbility.cs`
- `src/Debugging/DebugSkillCommand.cs`
- `src/Dreams/DreamDebugCommands.cs`
- `src/Dreams/DreamDungeonBuilder.cs`
- `src/Dreams/DreamIds.cs`
- `src/Dreams/DreamManager.cs`
- `src/Dreams/DreamPotion.cs`
- `src/Dreams/DreamServer.cs`
- `src/Equipment/AzuEpiBridge.cs`
- `src/Equipment/SorceryEquipmentHooks.cs`
- `src/Items/EarlyProgressionItems.cs`
- `src/Items/SorcerersMark.cs`
- `src/Items/SorcerersPotion.cs`
- `src/Items/SorceryMarkService.cs`
- `src/Localization/SorceryLocalization.cs`
- `src/Progression/EarlyProgressionConfig.cs`
- `src/Progression/ResourceProgressionService.cs`
- `src/Skills/UtilitySorcerySkill.cs`
- `src/UI/SorceryUI.cs`
- `src/UI/Trance/TranceInfoPanelView.cs`
- `tools/LocalizationChecks/Program.cs`
- `Translations/English/abilities.json`
- `Translations/English/core.json`
- `Translations/English/dreams.json`
- `Translations/English/items.json`
- `Translations/English/ui.json`
- `Translations/Russian/abilities.json`
- `Translations/Russian/core.json`
- `Translations/Russian/dreams.json`
- `Translations/Russian/items.json`
- `Translations/Russian/ui.json`
- `LOCALIZATION.md`
- `docs/SPEC.md`
- `docs/MILESTONES_7_9.md`
- `docs/ITEM_ICONS.md`
- `docs/MARK_ACQUISITION_UI.md`
- `docs/CONFIG_HOT_RELOAD.md`
- `docs/PROGRESSION_FOUNDATION.md`
- `docs/NAMING_CONVENTIONS.md`
- `docs/IDENTIFIER_AUDIT.md`
- `docs/PREFAB_ID_UNIFICATION.md`

## Удалены

- `src/UI/Trance/TranceText.cs`
- `src/Core/SorceryText.cs`

## Проверки и ограничения

- Полная Release-пересборка с реальными Valheim/Unity/BepInEx/Jötunn assemblies: 0 ошибок, 2 прежних MSB3277 (System.Net.Http и System.IO.Compression). Новых C# предупреждений нет; предупреждения не подавлялись.
- FrameworkChecks: **1520 проверок успешно**. Было 1522: две проверки исчезли из-за удаления двух чисто токеновых классов и добавления одного каталога (исходники каждого файла проверяются дважды тестом prefab ID). Gameplay-проверки не удалялись.
- LocalizationChecks: English 130, Russian 130; 0 ошибок, 0 предупреждений. Проверены старые префиксы, формат ключа и файл категории, дубликаты, единый каталог токенов, наличие English и форматные аргументы.
- CheckValidator.ps1: **20 сценариев успешно**. Проверяются корректные данные, JSON/дубликаты/пустые/вложенные значения, регистр, устаревшие ключи в JSON/C#, неверная категория файла, отсутствующий English, шаблоны/аргументы, частичный Russian fallback, перестановка аргументов, дубли/отсутствие каталога и литералы вне каталога.
- Все 260 EN/RU значений сравнены с рабочим деревом перед задачей: посимвольно совпадают. Переводы, плейсхолдеры и числовые форматы не переписывались.
- Все остальные строковые литералы C# сравнены с исходным рабочим деревом: не изменены. Это включает prefab/skill/ability/modifier ID, GUID, RPC, ZDO/save keys, ресурсы и незавершённые пользовательские UI-правки.
- Build output: по 130 ключей в шести JSON на язык. Старые сгенерированные копии ui (1).json перенесены из bin в игнорируемую .tools/localization-output-backup без потери содержимого.
- git diff --check: ошибок форматирования нет.
- Реальные игровые тесты не проводились. Следующая приёмка: English/Russian имена/описания/подсказки/транс/справка команд; смена языка при открытом UI; English fallback и испорченный шаблон; повторное использование/перезагрузка персонажа; listen server/remote client/dedicated server без local player. Подробности — в LOCALIZATION.md.

Сохранения не затрагиваются. DLL и все переводы необходимо обновлять вместе. Пользовательские переводы на rus_*/us_* требуют переименования ключей по таблице ниже; старые алиасы не добавлены. Команда rus_debug и ZDO rus_dream_slot/rus_dream_size/rus_dream_session/rus_dream_owner сохранены, поскольку это другие пространства имён.

Отклонений от текущего запроса нет. Прежнее ограничение на автоматическую смену ключей относилось к задаче prefab ID; текущий запрос отдельно разрешает унификацию локализации. Следующий рекомендуемый этап — ручная языковая приёмка в Valheim; переименование RPC/сохранений не требуется для этой задачи.

## Соответствие старых и новых ключей

В таблице ключи без `$`; C#-токены содержат `$`. Таблица предназначена для переноса дополнительных переводов и не является runtime-слоем совместимости.

| Старый ключ | Новый ключ |
|---|---|
| `rus_abilities` | `reddequs_ui_trance_abilities` |
| `rus_active_slot` | `reddequs_ui_slot_active` |
| `rus_air_shift` | `reddequs_modifier_air_shift_name` |
| `rus_air_shift_description` | `reddequs_modifier_air_shift_description` |
| `rus_back` | `reddequs_ui_common_back` |
| `rus_shift` | `reddequs_ability_shift_name` |
| `rus_shift_description` | `reddequs_ability_shift_description` |
| `rus_close` | `reddequs_ui_common_close` |
| `rus_confirm_mark` | `reddequs_ui_mark_restore_confirm` |
| `rus_dream_active` | `reddequs_dream_session_entered` |
| `rus_dream_busy` | `reddequs_dream_session_busy` |
| `rus_dream_denied` | `reddequs_dream_debug_denied` |
| `rus_dream_drowsy` | `reddequs_effect_dreaming_name` |
| `rus_dream_exit` | `reddequs_dream_exit_action` |
| `rus_dream_failed` | `reddequs_dream_entry_failed` |
| `rus_dream_invalid` | `reddequs_dream_entry_invalid` |
| `rus_dream_potion` | `reddequs_item_dream_potion_name` |
| `rus_dream_potion_desc` | `reddequs_item_dream_potion_description` |
| `rus_dream_returned` | `reddequs_dream_session_returned` |
| `rus_empty` | `reddequs_ui_common_empty` |
| `rus_first_mark_free` | `reddequs_ui_mark_first_free` |
| `rus_focus_eitr_bonus` | `reddequs_equipment_focus_eitr_bonus` |
| `rus_get_mark` | `reddequs_ui_mark_acquire` |
| `rus_inventory_full` | `reddequs_ui_mark_inventory_full` |
| `rus_learn_free` | `reddequs_ui_ability_learn_free` |
| `rus_learned` | `reddequs_ui_ability_learned` |
| `rus_mark_cost` | `reddequs_ui_mark_cost` |
| `rus_mark_received` | `reddequs_ui_mark_received` |
| `rus_off` | `reddequs_ui_common_off` |
| `rus_on` | `reddequs_ui_common_on` |
| `rus_open_mark_tier` | `reddequs_ui_mark_unlocked_tier` |
| `rus_progression_unavailable` | `reddequs_ui_progression_unavailable` |
| `rus_settings` | `reddequs_ui_ability_settings` |
| `rus_slot` | `reddequs_ui_common_slot` |
| `rus_slots` | `reddequs_ui_trance_slots` |
| `rus_sorcerers_mark` | `reddequs_item_sorcerers_mark_name` |
| `rus_sorcerers_mark_description` | `reddequs_item_sorcerers_mark_description` |
| `rus_sorcerers_potion` | `reddequs_item_sorcerers_potion_name` |
| `rus_sorcerers_potion_description` | `reddequs_item_sorcerers_potion_description` |
| `rus_sorcery_focus` | `reddequs_equipment_sorcery_focus_name` |
| `rus_sorcery_requires_focus` | `reddequs_message_focus_required` |
| `rus_trance` | `reddequs_ui_trance_title` |
| `rus_unlearned` | `reddequs_ui_ability_unlearned` |
| `rus_utility_sorcery` | `reddequs_skill_utility_sorcery_name` |
| `rus_utility_sorcery_description` | `reddequs_skill_utility_sorcery_description` |
| `us_active_defensive_shift` | `reddequs_modifier_active_defensive_shift_name` |
| `us_active_defensive_shift_description` | `reddequs_modifier_active_defensive_shift_description` |
| `us_awakened` | `reddequs_message_progression_awakened` |
| `us_bear_command_denied` | `reddequs_command_runic_bear_denied` |
| `us_bear_command_help` | `reddequs_command_runic_bear_help` |
| `us_bear_command_result` | `reddequs_command_runic_bear_result` |
| `us_shift_rune_hide` | `reddequs_item_shift_rune_hide_name` |
| `us_shift_rune_hide_description` | `reddequs_item_shift_rune_hide_description` |
| `us_config_reload_failure` | `reddequs_command_config_reload_failure` |
| `us_config_reload_help` | `reddequs_command_config_reload_help` |
| `us_config_reload_success` | `reddequs_command_config_reload_success` |
| `us_debug_dream_help` | `reddequs_command_debug_dream_help` |
| `us_debug_skill_help` | `reddequs_command_debug_skill_help` |
| `us_deer_command_denied` | `reddequs_command_runic_deer_denied` |
| `us_deer_command_help` | `reddequs_command_runic_deer_help` |
| `us_deer_command_result` | `reddequs_command_runic_deer_result` |
| `us_enchanted_antler` | `reddequs_item_runic_antler_name` |
| `us_enchanted_antler_description` | `reddequs_item_runic_antler_description` |
| `us_mark_already_owned` | `reddequs_ui_mark_already_owned` |
| `us_mark_heading` | `reddequs_ui_mark_heading` |
| `us_mark_restore_warning` | `reddequs_ui_mark_restore_warning` |
| `us_offensive_shift` | `reddequs_modifier_offensive_shift_name` |
| `us_offensive_shift_description` | `reddequs_modifier_offensive_shift_description` |
| `us_passive_defensive_shift` | `reddequs_modifier_passive_defensive_shift_name` |
| `us_passive_defensive_shift_description` | `reddequs_modifier_passive_defensive_shift_description` |
| `us_progression_add_slot` | `reddequs_ui_progression_add_slot` |
| `us_progression_debug` | `reddequs_ui_progression_debug` |
| `us_progression_grant_ability` | `reddequs_ui_progression_grant_ability` |
| `us_progression_grant_modifier` | `reddequs_ui_progression_grant_modifier` |
| `us_progression_locked` | `reddequs_ui_progression_locked` |
| `us_progression_operation_unavailable` | `reddequs_ui_progression_operation_unavailable` |
| `us_progression_remove_slot` | `reddequs_ui_progression_remove_slot` |
| `us_progression_revoke_ability` | `reddequs_ui_progression_revoke_ability` |
| `us_progression_revoke_modifier` | `reddequs_ui_progression_revoke_modifier` |
| `us_resource_learn` | `reddequs_ui_progression_resource_cost` |
| `us_resource_missing` | `reddequs_message_progression_resources_missing` |
| `us_runic_bear` | `reddequs_creature_runic_bear_name` |
| `us_runic_bear_description` | `reddequs_creature_runic_bear_description` |
| `us_runic_claw` | `reddequs_item_runic_claw_name` |
| `us_runic_claw_description` | `reddequs_item_runic_claw_description` |
| `us_runic_deer` | `reddequs_creature_runic_deer_name` |
| `us_runic_deer_description` | `reddequs_creature_runic_deer_description` |
| `us_runic_venison` | `reddequs_item_runic_venison_name` |
| `us_runic_venison_description` | `reddequs_item_runic_venison_description` |
| `us_telekinesis_description` | `reddequs_ability_telekinesis_description` |
| `us_telekinesis_name` | `reddequs_ability_telekinesis_name` |
| `us_telekinesis_rune_hide` | `reddequs_item_telekinesis_rune_hide_name` |
| `us_telekinesis_rune_hide_description` | `reddequs_item_telekinesis_rune_hide_description` |
| `us_trance_assign` | `reddequs_ui_trance_assign` |
| `us_trance_assign_hint` | `reddequs_ui_trance_assign_hint` |
| `us_trance_assigned` | `reddequs_ui_trance_assigned` |
| `us_trance_cancel` | `reddequs_ui_trance_cancel` |
| `us_trance_choose_slot` | `reddequs_ui_trance_choose_slot` |
| `us_trance_current_slot` | `reddequs_ui_trance_current_slot` |
| `us_trance_disable` | `reddequs_ui_trance_disable` |
| `us_trance_enable` | `reddequs_ui_trance_enable` |
| `us_trance_enabled` | `reddequs_ui_trance_enabled` |
| `us_trance_in_slot` | `reddequs_ui_trance_in_slot` |
| `us_trance_inactive` | `reddequs_ui_trance_inactive` |
| `us_trance_introduction` | `reddequs_ui_trance_introduction` |
| `us_trance_learn` | `reddequs_ui_trance_learn` |
| `us_trance_learned` | `reddequs_ui_trance_learn_success` |
| `us_trance_locked` | `reddequs_ui_trance_locked` |
| `us_trance_modifiers` | `reddequs_ui_trance_modifiers` |
| `us_trance_no_slots` | `reddequs_ui_trance_no_slots` |
| `us_trance_no_unlock` | `reddequs_ui_trance_no_unlock` |
| `us_trance_overview` | `reddequs_ui_trance_overview` |
| `us_trance_pending` | `reddequs_ui_trance_pending` |
| `us_trance_remove_slot` | `reddequs_ui_trance_remove_slot` |
| `us_trance_removed` | `reddequs_ui_trance_removed` |
| `us_trance_replace_hint` | `reddequs_ui_trance_replace_hint` |
| `us_trance_requirements_met` | `reddequs_ui_trance_requirements_met` |
| `us_trance_requirements_missing` | `reddequs_ui_trance_requirements_missing` |
| `us_trance_requires_ability` | `reddequs_ui_trance_requires_ability` |
| `us_trance_resource_count` | `reddequs_ui_trance_resource_count` |
| `us_trance_slot_count` | `reddequs_ui_trance_slot_count` |
| `us_trance_slot_title` | `reddequs_ui_trance_slot_title` |
| `us_trance_unassign` | `reddequs_ui_trance_unassign` |
| `us_trance_unlock_cost` | `reddequs_ui_trance_unlock_cost` |
| `us_ui_ability_status` | `reddequs_ui_ability_status` |
| `us_ui_active_slot_assignment` | `reddequs_ui_active_slot_assignment` |
| `us_ui_mark_tier` | `reddequs_ui_mark_tier` |
| `us_ui_parameter_state` | `reddequs_ui_parameter_state` |
| `us_ui_slot_assignment` | `reddequs_ui_slot_assignment` |
| `us_ui_xp_cost` | `reddequs_ui_xp_cost` |
