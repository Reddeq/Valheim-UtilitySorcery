> Актуализация навыков 27.10.2026: прежняя единственная SkillId заменена каталогом SkillIds (shift, telekinesis), а UtilitySorcerySkill — AbilitySkills. Старый общий навык не регистрируется и XP тестовых персонажей не переносится. Исторические ссылки ниже на один навык заменяет [ABILITY_SKILLS.md](ABILITY_SKILLS.md).

# Финальная унификация внутренних идентификаторов

Выполнено 27.10.2026 до первого публичного релиза. Prefab ID ReddeqUS_* и localization keys reddequs_* оставлены без изменений. Игровая механика, баланс, рецепты, характеристики и серверные полномочия не менялись.

## Реализация

- AbilityIds: shift, telekinesis, debug_success, debug_rejected. Единственная Telekinesis использует lowercase; debug-способности по-прежнему регистрируются только при включённом debug-конфиге и не попадают в обычную прогрессию.
- ModifierIds: airShift, activeDefensiveShift, passiveDefensiveShift, offensiveShift. Булевое раннее поле airShiftEnabled отделено от ID и от enabled в AbilityParameterState.
- SorceryRpcIds: 17 настоящих сообщений, по тематическим группам; все регистрации/вызовы/отписки согласованы. Порядок/типы параметров и сериализация пакетов сохранены.
- SorceryZdoKeys: 16 полей. Telekinesis Commit оказался ZDO-маркером идемпотентности, а не RPC: новый committed_lease сохраняет прежнюю защиту от повторного применения.
- SorcerySaveKeys: два Player custom data ключа без версии в имени. Прогрессия содержит version=3, DreamSession/DreamJournal — version=1. Алгоритмы структурных миграций v1/v2 и их функциональные тесты сохранены с новыми именами. Старые save keys не читаются и не мигрируются.
- Навыки shift и telekinesis из SkillIds регистрируются через единый каталог AbilitySkills и одно место вызова SkillManager.AddSkill. Изменение числовой идентичности в прежних тестовых персонажах намеренно разрешено заданием; реальное сохранение native skill требует игры.
- SorceryConfigSections: PascalCase-секции; сокращены проверенные повторяющиеся entry names, обновлены ConfigReloadValidation и dispatch в Plugin. Локальные эффекты оленя выделены в RunicDeerVisual, две локальные секции Метки объединены в SorcerersMarkVisual. Server/admin tags, client-local ограничения, defaults, диапазоны, описания и timing сохранены.
- Удалён неработающий AllowAirShiftDebug: до удаления было ровно два вхождения — объявление и Bind, ни одного потребителя. Действующая debug-команда air и модификатор не изменились.
- SorceryAudioIds/SorceryAssets: отдельные ID audio registry и resource paths. Десять файлов переименованы без изменения содержимого. PNG модификаторов явно сопоставлены с lowerCamelCase ID. Обновлены EmbeddedResource/LogicalName, runtime loaders, генератор и инструкции. Регенерации изображений/аудио нет. В затронутых assets не было .meta; Unity GUID не менялись.

Центральные реестры: src/Core/AbilityIds.cs, SorceryRpcIds.cs, SorceryZdoKeys.cs, SorceryConfigSections.cs, SorceryAssets.cs. ModConstants остался небольшим каталогом общих plugin/input/native ID; навыки выделены в SkillIds. Прежние SorceryPrefabIds и SorceryLocalizationKeys повторно не реорганизовывались.

Затронуты shared ability pipeline, прогрессия/слоты/персистенция/отладка, native skill, resource unlocks, Shift и его четыре модификатора, Telekinesis, существа/дроп/debug, Метка и её визуалы/пассивный индикатор, Dream recovery/комнаты/зелье, audio/VFX, UI ресурсов и hot reload. Боевые алгоритмы и новые игровые функции не добавлялись.

## Все gameplay/protocol/storage переименования

Строки со старым=новому включены для явно оставленных утверждённых ID. Это документ, а не таблица runtime-алиасов.

| Старый ID/поле | Новый ID/поле | Определение |
|---|---|---|
| `shift` | `shift` | `AbilityIds.Shift` |
| `debug.rejected` | `debug_rejected` | `AbilityIds.DebugRejected` |
| `debug.success` | `debug_success` | `AbilityIds.DebugSuccess` |
| `Telekinesis` | `telekinesis` | `AbilityIds.Telekinesis` |
| `reddeq.utility_sorcery` | `reddeq.utilitysorcery.skill.shift` и `reddeq.utilitysorcery.skill.telekinesis` | `SkillIds` |
| `activeDefensiveShift` | `activeDefensiveShift` | `ModifierIds.ActiveDefensiveShift` |
| `allowAirShift` | `airShift` | `ModifierIds.AirShift` |
| `offensiveShift` | `offensiveShift` | `ModifierIds.OffensiveShift` |
| `passiveDefensiveShift` | `passiveDefensiveShift` | `ModifierIds.PassiveDefensiveShift` |
| `abilities.shift.allowAirShift` | `abilities.shift.airShiftEnabled` | `PlayerSorceryData JSON boolean` |
| `telekinezis_loop` | `telekinesis_loop` | `SorceryAudioIds.TelekinesisLoop` |
| `RUS_ShiftEffects_v1` | `reddeq.utilitysorcery.rpc.shift.effects.v1` | `SorceryRpcIds.Shift.Effects` |
| `RUS_ShiftSound` | `reddeq.utilitysorcery.rpc.shift.sound.v1` | `SorceryRpcIds.Shift.Sound` |
| `reddeq.utility_sorcery.defensive_shift_fx` | `reddeq.utilitysorcery.rpc.defensive_shift.effects.v1` | `SorceryRpcIds.DefensiveShift.Effects` |
| `RUS_DreamReply_v1` | `reddeq.utilitysorcery.rpc.dream.reply.v1` | `SorceryRpcIds.Dream.Reply` |
| `RUS_DreamRequest_v1` | `reddeq.utilitysorcery.rpc.dream.request.v1` | `SorceryRpcIds.Dream.Request` |
| `reddeq.utilitysorcery.progression.debug.reply` | `reddeq.utilitysorcery.rpc.progression_debug.reply.v1` | `SorceryRpcIds.ProgressionDebug.Reply` |
| `reddeq.utilitysorcery.progression.debug.request` | `reddeq.utilitysorcery.rpc.progression_debug.request.v1` | `SorceryRpcIds.ProgressionDebug.Request` |
| `US_BearDebugReply` | `reddeq.utilitysorcery.rpc.runic_bear.debug_reply.v1` | `SorceryRpcIds.RunicBear.DebugReply` |
| `US_BearDebug` | `reddeq.utilitysorcery.rpc.runic_bear.debug_request.v1` | `SorceryRpcIds.RunicBear.DebugRequest` |
| `US_BearRingAck` | `reddeq.utilitysorcery.rpc.runic_bear.ring_ack.v1` | `SorceryRpcIds.RunicBear.RingAck` |
| `US_BearRingState` | `reddeq.utilitysorcery.rpc.runic_bear.ring_state.v1` | `SorceryRpcIds.RunicBear.RingState` |
| `US_RunicDeer_AttackBegin` | `reddeq.utilitysorcery.rpc.runic_deer.attack_begin.v1` | `SorceryRpcIds.RunicDeer.AttackBegin` |
| `US_RunicDeer_Shift` | `reddeq.utilitysorcery.rpc.runic_deer.shift.v1` | `SorceryRpcIds.RunicDeer.Shift` |
| `US_RunicDeer_DebugReply` | `reddeq.utilitysorcery.rpc.runic_deer.debug_reply.v1` | `SorceryRpcIds.RunicDeer.DebugReply` |
| `US_RunicDeer_DebugCommand` | `reddeq.utilitysorcery.rpc.runic_deer.debug_request.v1` | `SorceryRpcIds.RunicDeer.DebugRequest` |
| `reddeq.us.telekinesis.reply.v1` | `reddeq.utilitysorcery.rpc.telekinesis.reply.v1` | `SorceryRpcIds.Telekinesis.Reply` |
| `reddeq.us.telekinesis.request.v1` | `reddeq.utilitysorcery.rpc.telekinesis.request.v1` | `SorceryRpcIds.Telekinesis.Request` |
| `reddeq.utilitysorcery.dream.v1` | `reddeq.utilitysorcery.save.dream` | `SorcerySaveKeys.Dream` |
| `reddeq.utilitysorcery.progression` | `reddeq.utilitysorcery.save.progression` | `SorcerySaveKeys.Progression` |
| `reddeq.utility_sorcery.defensive_shift_ready` | `reddeq.utilitysorcery.zdo.defensive_shift.cooldown` | `SorceryZdoKeys.DefensiveShift.Cooldown` |
| `reddeq.utility_sorcery.defensive_shift_immunity_until` | `reddeq.utilitysorcery.zdo.defensive_shift.immunity_until` | `SorceryZdoKeys.DefensiveShift.ImmunityUntil` |
| `reddeq.utility_sorcery.passive_shift_indicator` | `reddeq.utilitysorcery.zdo.defensive_shift.passive_indicator` | `SorceryZdoKeys.DefensiveShift.PassiveIndicator` |
| `rus_dream_owner` | `reddeq.utilitysorcery.zdo.dream.owner` | `SorceryZdoKeys.Dream.Owner` |
| `rus_dream_session` | `reddeq.utilitysorcery.zdo.dream.session` | `SorceryZdoKeys.Dream.Session` |
| `rus_dream_size` | `reddeq.utilitysorcery.zdo.dream.size` | `SorceryZdoKeys.Dream.Size` |
| `rus_dream_slot` | `reddeq.utilitysorcery.zdo.dream.slot` | `SorceryZdoKeys.Dream.Slot` |
| `us.runic_bear.ready` | `reddeq.utilitysorcery.zdo.runic_bear.cooldown` | `SorceryZdoKeys.RunicBear.Cooldown` |
| `us.runic_bear.debug` | `reddeq.utilitysorcery.zdo.runic_bear.debug_spawn` | `SorceryZdoKeys.RunicBear.DebugSpawn` |
| `us.runic_bear.ring.serial` | `reddeq.utilitysorcery.zdo.runic_bear.ring_serial` | `SorceryZdoKeys.RunicBear.RingSerial` |
| `us.runic_bear.ring.v1` | `reddeq.utilitysorcery.zdo.runic_bear.ring_state.v1` | `SorceryZdoKeys.RunicBear.RingState` |
| `us.runic_bear.roll.v1` | `reddeq.utilitysorcery.zdo.runic_bear.spawn_roll` | `SorceryZdoKeys.RunicBear.SpawnRoll` |
| `us.runic_deer.debug_spawn` | `reddeq.utilitysorcery.zdo.runic_deer.debug_spawn` | `SorceryZdoKeys.RunicDeer.DebugSpawn` |
| `reddeq.utilitysorcery.focus_visual` | `reddeq.utilitysorcery.zdo.sorcerers_mark.focus_visual` | `SorceryZdoKeys.SorcerersMark.FocusVisual` |
| `reddeq.utilitysorcery.selected_visual` | `reddeq.utilitysorcery.zdo.sorcerers_mark.selected_visual` | `SorceryZdoKeys.SorcerersMark.SelectedVisual` |
| `reddeq.us.telekinesis.commit.v1` | `reddeq.utilitysorcery.zdo.telekinesis.committed_lease` | `SorceryZdoKeys.Telekinesis.CommittedLease` |

## Конфигурация

Секции: Runic Deer → RunicDeer (server) / RunicDeerVisual (local); Dream System → DreamSystem; Sorcerers Mark Visual → SorcerersMarkVisual; VFX → Vfx. Остальные секции уже имели PascalCase и сохранили имена.

| Старое Section.Key | Новое Section.Key |
|---|---|
| `Telekinesis.MaximumHoldXPPerSession` | `Telekinesis.MaximumHoldXpPerSession` |
| `Telekinesis.XPPerSecond` | `Telekinesis.XpPerSecond` |
| `Telekinesis.XPPerThrow` | `Telekinesis.XpPerThrow` |
| `Shift.ShiftBaseDistance` | `Shift.BaseDistance` |
| `Shift.ShiftBaseEitrCost` | `Shift.BaseEitrCost` |
| `Shift.ShiftCooldown` | `Shift.Cooldown` |
| `Shift.ShiftMaxDistance` | `Shift.MaxDistance` |
| `Shift.ShiftMaxSlope` | `Shift.MaxSlope` |
| `Shift.ShiftMinEitrCost` | `Shift.MinEitrCost` |
| `Shift.ShiftProbeDepth` | `Shift.ProbeDepth` |
| `Shift.ShiftSkillGain` | `Shift.SkillGain` |
| `RunicBear.PassiveVFXEnabled` | `RunicBear.PassiveVfxEnabled` |
| `RunicBear.StoneRingSlowVFXEnabled` | `RunicBear.StoneRingSlowVfxEnabled` |
| `Runic Deer.RunicDeerShiftDistance` | `RunicDeer.ShiftDistance` |
| `Runic Deer.RunicDeerEnabled` | `RunicDeer.Enabled` |
| `Runic Deer.RunicDeerGroupSize` | `RunicDeer.GroupSize` |
| `Runic Deer.RunicDeerMaxSpawned` | `RunicDeer.MaxSpawned` |
| `Runic Deer.RunicDeerMeleeCooldown` | `RunicDeer.MeleeCooldown` |
| `Runic Deer.RunicDeerParticleIntensity` | `RunicDeerVisual.ParticleIntensity` |
| `Runic Deer.RunicDeerSoundDistance` | `RunicDeerVisual.SoundDistance` |
| `Runic Deer.RunicDeerSpawnChance` | `RunicDeer.SpawnChance` |
| `Runic Deer.RunicDeerSpawnInterval` | `RunicDeer.SpawnInterval` |
| `Dream System.DreamDebugMode` | `DreamSystem.DebugMode` |
| `Dream System.DreamDungeonBaseHeight` | `DreamSystem.DungeonBaseHeight` |
| `Dream System.DreamDungeonBaseX` | `DreamSystem.DungeonBaseX` |
| `Dream System.DreamDungeonBaseZ` | `DreamSystem.DungeonBaseZ` |
| `Dream System.DreamInstanceCount` | `DreamSystem.InstanceCount` |
| `Dream System.DreamInstanceSpacing` | `DreamSystem.InstanceSpacing` |
| `Dream System.DreamPotionDuration` | `DreamSystem.PotionDuration` |
| `Dream System.DreamPotionRecipeEnabled` | `DreamSystem.PotionRecipeEnabled` |
| `Dream System.DreamRoomSize` | `DreamSystem.RoomSize` |
| `Dream System.DreamSystemEnabled` | `DreamSystem.Enabled` |
| `Dream System.DreamTeleportTimeout` | `DreamSystem.TeleportTimeout` |
| `MarkAbilityReaction.MarkAbilityActiveColor` | `MarkAbilityReaction.ActiveColor` |
| `MarkAbilityReaction.MarkAbilityGlowMultiplier` | `MarkAbilityReaction.GlowMultiplier` |
| `MarkAbilityReaction.MarkAbilityPulseScale` | `MarkAbilityReaction.PulseScale` |
| `MarkAbilityReaction.MarkAbilityPulseSpeed` | `MarkAbilityReaction.PulseSpeed` |
| `MarkAbilityReaction.MarkAbilityReactionEnabled` | `MarkAbilityReaction.Enabled` |
| `MarkAbilityReaction.MarkInstantAbilityReactionDuration` | `MarkAbilityReaction.InstantDuration` |
| `Sorcerers Mark Visual.MarkOffsetX` | `SorcerersMarkVisual.OffsetX` |
| `Sorcerers Mark Visual.MarkOffsetY` | `SorcerersMarkVisual.OffsetY` |
| `Sorcerers Mark Visual.MarkOffsetZ` | `SorcerersMarkVisual.OffsetZ` |
| `Sorcerers Mark Visual.MarkScale` | `SorcerersMarkVisual.Scale` |
| `Debug.AllowAirShiftDebug` | Удалён: не использовался |

Пять прежних VFX.ShiftVfx* записей теперь находятся в Vfx с теми же именами entries. Остальные unchanged entries в объединённой SorcerersMarkVisual не переименованы. Portable subset defaults: [config_example.cfg](config_example.cfg); он парсится настоящим BepInEx preflight в автоматическом тесте.

## Ассеты

| Старый путь | Новый путь |
|---|---|
| `assets/audio/telekinezis_grab.wav` | `assets/audio/telekinesis_grab.wav` |
| `assets/audio/telekinezis_loop.wav` | `assets/audio/telekinesis_loop.wav` |
| `assets/audio/telekinezis_throw_last.wav` | `assets/audio/telekinesis_throw_last.wav` |
| `assets/audio/telekinezis_throw.wav` | `assets/audio/telekinesis_throw.wav` |
| `assets/textures/sorcerersmark_T1.png` | `assets/textures/sorcerers_mark_t1.png` |
| `assets/textures/telekinezis.png` | `assets/textures/telekinesis.png` |
| `assets/ui/trance/modifiers/shift/activeDefensiveShift.png` | `assets/ui/trance/modifiers/shift/active_defensive_shift.png` |
| `assets/ui/trance/modifiers/shift/allowAirShift.png` | `assets/ui/trance/modifiers/shift/air_shift.png` |
| `assets/ui/trance/modifiers/shift/offensiveShift.png` | `assets/ui/trance/modifiers/shift/offensive_shift.png` |
| `assets/ui/trance/modifiers/shift/passiveDefensiveShift.png` | `assets/ui/trance/modifiers/shift/passive_defensive_shift.png` |

Изменённые LogicalName для встроенных файлов:

| Старый LogicalName | Новый LogicalName |
|---|---|
| `ReddeqsUtilitySorcery.Assets.telekinezis_grab.wav` | `ReddeqsUtilitySorcery.Assets.telekinesis_grab.wav` |
| `ReddeqsUtilitySorcery.Assets.telekinezis_loop.wav` | `ReddeqsUtilitySorcery.Assets.telekinesis_loop.wav` |
| `ReddeqsUtilitySorcery.Assets.telekinezis_throw_last.wav` | `ReddeqsUtilitySorcery.Assets.telekinesis_throw_last.wav` |
| `ReddeqsUtilitySorcery.Assets.sorcerersmark_T1.png` | `ReddeqsUtilitySorcery.Assets.sorcerers_mark_t1.png` |
| `ReddeqsUtilitySorcery.Assets.telekinezis.png` | `ReddeqsUtilitySorcery.Assets.telekinesis.png` |
| `ReddeqsUtilitySorcery.Trance.modifiers.shift.activeDefensiveShift.png` | `ReddeqsUtilitySorcery.Trance.modifiers.shift.active_defensive_shift.png` |
| `ReddeqsUtilitySorcery.Trance.modifiers.shift.allowAirShift.png` | `ReddeqsUtilitySorcery.Trance.modifiers.shift.air_shift.png` |
| `ReddeqsUtilitySorcery.Trance.modifiers.shift.offensiveShift.png` | `ReddeqsUtilitySorcery.Trance.modifiers.shift.offensive_shift.png` |
| `ReddeqsUtilitySorcery.Trance.modifiers.shift.passiveDefensiveShift.png` | `ReddeqsUtilitySorcery.Trance.modifiers.shift.passive_defensive_shift.png` |

telekinesis_throw.wav сохраняется как альтернативный исходник, не использовавшийся в runtime и раньше; активная запись — telekinesis_throw_last.wav. Registry ID telekinezis_loop → telekinesis_loop указан в основной таблице. Остальные правильные audio registry ID и пути не переименовывались ради косметики.

## Проверки

- Полная Release-пересборка реальных mod + FrameworkChecks: успешно, 0 ошибок, 2 прежних MSB3277 (System.Net.Http и System.IO.Compression). Новых C# предупреждений нет, предупреждения не подавлялись.
- FrameworkChecks: **2147 проверок успешно**. Существующее функциональное покрытие сохранено; ожидания менялись вместе с соответствующими gameplay/schema ID. Новый InternalIdentifierChecks проверяет формат/уникальность/stable hash ID, actual Telekinesis metadata/registry, все четыре Shift modifier definitions по source, прогрессию ON/OFF/slots/current JSON roundtrip, ровно одно место регистрации каждой способности/навыка/RPC, отсутствие старых активных строк, реальные embedded resources, имена ассетов, настоящие config constructors/defaults/ranges/admin tags и hot reload timing.
- Shift constructor не запускался в console suite после проверки его зависимости от native Player/Harmony. Метаданные Shift проверяются по source; физика и телепортация требуют игры. Ни фальшивых Valheim/Jötunn/Unity классов, ни production wrappers для обхода этого ограничения нет. Tests используют существующую установленную Jötunn.dll.
- Документированный build.ps1 -RunChecks также прошёл. Test csproj теперь применяет VALHEIM_INSTALL/BEPINEX_PATH с тем же приоритетом над legacy local props, что основной проект; machine paths в tracked files не добавлены.
- LocalizationChecks: EN/RU по 130 ключей, 0 ошибок/предупреждений. Все 20 сценариев валидатора проходят. Из значений перевода изменён только аргумент learn telekinesis в EN/RU help; ключи не менялись.
- SHA-256 всех 32 исходных PNG/WAV совпадает после переименования. SorceryPrefabIds и SorceryLocalizationKeys текстуально совпадают с исходным состоянием.
- Для всех изменённых config-классов сверены исходные числовые defaults/ranges и буквальные описания/значения, кроме переименованных definitions и удалённого dead option; совпадают. Server/client принадлежность дополнительно проверена на настоящих config tags.
- Строки Write/Read, RPC Register/Invoke/Unregister сравнены с исходным деревом после символической подстановки имён; типы/порядок/payload/lifecycle сохранены.
- Итоговая DLL и все 12 translation JSON автоматически установлены в настроенный Test profile. Сверены SHA-256 результата сборки и установленных файлов. Пользовательский cfg, сохранения, миры и dependency binaries не менялись; Valheim не запускался и не перезапускался.
- git diff --check: ошибок форматирования нет. Локальные scripts/logs/snapshots остаются в игнорируемой .tools, бинарники не добавляются в репозиторий.

## Приёмка в Valheim — не выполнена

Подключённого инструментария игры нет. Все нижеследующие сценарии остаются ручными; успешные сборка и console tests не подтверждают runtime networking/physics/skill persistence.

1. Прогрессия: новый персонаж, первое зелье, разблокировка транса, Shift/Telekinesis, все четыре модификатора, ON/OFF, назначение/переключение слотов, повторное использование и logout/login. Проверить два отдельных native skill (shift и telekinesis), независимый XP и восстановление обоих в новом сохранении.
2. Способности: обычный/воздушный Shift с surface-first поведением, узкие реальные проёмы, дальность и невалидные поверхности; активная/пассивная защита, Offensive Shift, захват/удержание/бросок Telekinesis и повторная обработка commit.
3. Существа: естественный Runic Deer в BlackForest, cave replacement Runic Bear, обычные Deer/Bjorn без изменений, атаки/анимации/эффекты, рог/коготь, debug spawn/remove и разрешения администратора.
4. Визуалы/звук: переключение рун Метки, passive orb/кулдаун/перезагрузка, частицы, все звуки/loop, trance ambience, PNG модификаторов и предметов. Отключение локальных эффектов не должно менять механику.
5. Сеть: single-player, listen server, remote client и dedicated server с одинаковой DLL; два клиента, reconnect, смена владельца/пересоздание объектов, sender authorization, unknown RPC, смерть/выход/отсутствующий local player. Проверить, что committed_lease не позволяет повторное применение.
6. Config: временный новый cfg (пользовательский не удалять), defaults/диапазоны, server sync, клиентские секции, горячая перезагрузка включая новый [RunicDeerVisual], MarkAbilityReaction и DreamSystem timing. Старая тестовая конфигурация автоматически не мигрируется.
7. Dream recovery: текущая ветка запрещает создание новых комнат; проверить допустимые recovery-сценарии, сохранение session/world version и повторный вход. Полную dream-generation приёмку выполнять только в сборке, где эта функция отдельно разрешена.

## Что оставлено и известные ограничения

GUID плагина, GUID внешних модов/слот AzuEPI, команды, vanilla prefabs/анимации/ZDOVars/кости/mixer names, готовые prefab/localization IDs не менялись. Имена C#-типов Telekinesis, отображаемые названия и старые строки в исторических документах/negative tests не являются старыми gameplay ID. Журнал UtilitySorceryDreams/<world>.json сохраняет путь и внутреннюю version=1.

Сохраняются прежние два MSB3277, необязательное отсутствующее runic_deer_shift.wav и исходный запрет новых dreams. Описания config сохранены дословно, поэтому одно старое упоминание DreamDebugMode осталось справочным текстом; действующий ключ — DreamSystem.DebugMode. Подробности и исключения: [IDENTIFIER_AUDIT.md](IDENTIFIER_AUDIT.md). Остальных обнаруженных ошибок после исправлений сборки/тестов нет; игровые сценарии остаются непроверенными.

Алиасы/миграторы старых тестовых ID/ключей/конфигов не добавлены. **Прежние тестовые персонажи, миры и cfg могут работать некорректно**, включая старую числовую идентичность skill. Сохранения не удалялись. Установить согласованную DLL/переводы на все peers; пользовательский config сохранить отдельно при проверке новых defaults.

Отклонений от текущего задания нет. Commit правильно классифицирован по фактическому использованию, а мёртвый debug-параметр удалён после проверки отсутствия потребителей. Следующий этап — игровая приёмка этого milestone. Новая функциональность, миграторы и публикация релиза не выполнялись.

## Файлы

Созданы:

- `docs/INTERNAL_IDENTIFIER_UNIFICATION.md`
- `docs/config_example.cfg`
- `src/Core/AbilityIds.cs`
- `src/Core/SorceryAssets.cs`
- `src/Core/SorceryConfigSections.cs`
- `src/Core/SorceryRpcIds.cs`
- `src/Core/SorceryZdoKeys.cs`
- `tests/InternalIdentifierChecks.cs`

Изменены:

- `AGENTS.md`
- `README.md`
- `ReddeqsUtilitySorcery.csproj`
- `Translations/English/core.json`
- `Translations/Russian/core.json`
- `assets/icons/items/prompts.json`
- `docs/PERMANENT_MARK.md`
- `docs/SHIFT_AUDIO.md`
- `docs/SHIFT_VFX.md`
- `docs/CONFIG_HOT_RELOAD.md`
- `docs/DREAM_SYSTEM_MVP.md`
- `docs/DYNAMIC_MARK_RUNES.md`
- `docs/PERMANENT_MARK.md`
- `docs/IDENTIFIER_AUDIT.md`
- `docs/LOCALIZATION_KEY_UNIFICATION.md`
- `docs/MARK_ABILITY_REACTION.md`
- `docs/MILESTONES_4_6.md`
- `docs/MILESTONE_10_MULTIPLAYER.md`
- `docs/NAMING_CONVENTIONS.md`
- `docs/PASSIVE_INDICATORS.md`
- `docs/PREFAB_ID_UNIFICATION.md`
- `docs/PROGRESSION_PROTOTYPE.md`
- `docs/RUNIC_DEER_EARLY_PROGRESSION.md`
- `docs/SORCERY_VFX_SFX.md`
- `docs/SPEC.md`
- `docs/TELEKINESIS_AB.md`
- `docs/TELEKINESIS_C.md`
- `docs/TELEKINESIS_DE.md`
- `docs/TRANCE_RUNE_UI.md`
- `docs/TRANCE_SIMPLIFIED_UI.md`
- `docs/VALHEIM_MCP_VALIDATION.md`
- `docs/VALIDATION.md`
- `src/Abilities/Shift/ShiftAbility.cs`
- `src/Abilities/Shift/DefensiveShiftConfig.cs`
- `src/Abilities/Shift/DefensiveShiftController.cs`
- `src/Abilities/Shift/DefensiveShiftHooks.cs`
- `src/Abilities/Shift/DefensiveShiftService.cs`
- `src/Abilities/Shift/OffensiveShiftConfig.cs`
- `src/Abilities/Telekinesis/TelekinesisAbility.cs`
- `src/Abilities/Telekinesis/TelekinesisConfig.cs`
- `src/Abilities/Telekinesis/TelekinesisImpactHandler.cs`
- `src/Abilities/Telekinesis/TelekinesisNetworkIds.cs`
- `src/Abilities/Telekinesis/TelekinesisNetworkManager.cs`
- `src/Abilities/Telekinesis/TelekinesisServer.cs`
- `src/Abilities/Telekinesis/TelekinesisSession.cs`
- `src/Audio/AbilitySFXController.cs`
- `src/Audio/ShiftAudioSystem.cs`
- `src/Audio/TranceAudioController.cs`
- `src/Core/ConfigReloadValidation.cs`
- `src/Core/ModConfig.cs`
- `src/Core/ModConstants.cs`
- `src/Creatures/RunicBearCombat.cs`
- `src/Creatures/RunicBearConfig.cs`
- `src/Creatures/RunicBearContent.cs`
- `src/Creatures/RunicBearDebug.cs`
- `src/Creatures/RunicBearPresentation.cs`
- `src/Creatures/RunicDeerShift.cs`
- `src/Creatures/RunicDeerConfig.cs`
- `src/Creatures/RunicDeerContent.cs`
- `src/Creatures/RunicDeerDamageController.cs`
- `src/Creatures/RunicDeerDebug.cs`
- `src/Creatures/RunicDeerPresentation.cs`
- `src/Debugging/DebugAbility.cs`
- `src/Debugging/DebugSkillCommand.cs`
- `src/Dreams/DreamConfig.cs`
- `src/Dreams/DreamDungeonBuilder.cs`
- `src/Dreams/DreamIds.cs`
- `src/Dreams/DreamInstanceManager.cs`
- `src/Dreams/DreamManager.cs`
- `src/Dreams/DreamServer.cs`
- `src/Dreams/DreamTeleportService.cs`
- `src/Effects/ShiftEffectsEmitter.cs`
- `src/Effects/ShiftEffectsSystem.cs`
- `src/Effects/SorceryEffectRegistry.cs`
- `src/Effects/SorceryEffectSystem.cs`
- `src/Equipment/MarkAbilityReactionConfig.cs`
- `src/Equipment/MarkRuneManager.cs`
- `src/Equipment/PassiveIndicatorConfig.cs`
- `src/Equipment/PassiveShiftIndicatorAdapter.cs`
- `src/Equipment/SorcerersMarkVisualConfig.cs`
- `src/Equipment/SorcerersMarkVisualController.cs`
- `src/Items/EarlyProgressionItemVisuals.cs`
- `src/Items/SorcerersMarkIcon.cs`
- `src/Plugin.cs`
- `src/Progression/EarlyProgressionConfig.cs`
- `src/Progression/PlayerSorceryData.cs`
- `src/Progression/ProgressionDebugNetwork.cs`
- `src/Progression/ResourceProgressionService.cs`
- `src/Progression/SorceryPersistence.cs`
- `src/Progression/SorceryPersistenceHooks.cs`
- `src/Progression/SorceryProgression.cs`
- `src/UI/AbilityUI.cs`
- `src/UI/Trance/TranceAssetRegistry.cs`
- `tests/AudioChecks.cs`
- `tests/ConfigReloadChecks.cs`
- `tests/DefensiveShiftChecks.cs`
- `tests/EarlyProgressionChecks.cs`
- `tests/FrameworkChecks.csproj`
- `tests/MarkClaimChecks.cs`
- `tests/OffensiveShiftChecks.cs`
- `tests/PrefabIdChecks.cs`
- `tests/Program.cs`
- `tests/ProgressionFoundationChecks.cs`
- `tests/TelekinesisChecks.cs`
- `tests/TranceAudioChecks.cs`
- `tools/GenerateTranceAssets.ps1`

Удалены:

- `src/Abilities/Telekinesis/TelekinesisIds.cs`

Десять переименований assets перечислены отдельно выше. Удалены также ставшие пустыми внутренние классы RunicDeerIds, DefensiveShiftIds и EarlyProgressionIds; их файлы с оставшейся функциональностью сохранены.
