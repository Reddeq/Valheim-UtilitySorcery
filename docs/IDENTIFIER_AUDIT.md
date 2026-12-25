> Последующее изменение: нативные Skill ID теперь reddeq.utilitysorcery.skill.shift и reddeq.utilitysorcery.skill.telekinesis, каталог src/Core/SkillIds.cs. Старый общий навык удалён из регистрации; [подробности и проверка](ABILITY_SKILLS.md).

# Аудит внутренних идентификаторов после унификации

Обновлено 27.10.2026. Рекомендации предыдущего аудита по ability/modifier ID, RPC, ZDO, Player custom data, skill, config и ассетам выполнены. Полная таблица — [INTERNAL_IDENTIFIER_UNIFICATION.md](INTERNAL_IDENTIFIER_UNIFICATION.md), текущие правила — [NAMING_CONVENTIONS.md](NAMING_CONVENTIONS.md).

## Что выяснилось при проверке контекста

- TelekinesisNetworkIds.Commit фактически был ZDO-маркером завершённого lease, а не RPC. Теперь это SorceryZdoKeys.Telekinesis.CommittedLease. Повторное применение операции блокируется по прежним правилам.
- У Метки существовали две локальные секции визуала; они объединены в SorcerersMarkVisual без конфликтов полей.
- Локальные эффекты оленя отделены в RunicDeerVisual; серверные флаги эффектов медведя сохранили исходные server/admin tags.
- Неиспользуемый AllowAirShiftDebug имел только объявление и Bind, ни одного потребителя; удалён. Действующая debug-команда air и изучаемый airShift сохранены.
- Поле airShiftEnabled отделено от Modifier ID airShift и от общего AbilityParameterState.enabled.
- Старые структурные миграции прогрессии сохраняются с обновлёнными именами: их функциональное покрытие не удалено. Чтения прежних save keys, RPC или алиасов старых ID нет.

## Идентификаторы, оставленные намеренно

| Идентификатор/категория | Причина |
|---|---|
| reddeq.utilitysorcery | BepInEx GUID, основа зависимостей/конфига/Harmony |
| SorcerersMark, Azumatt.AzuExtendedPlayerInventory | Внешний слот и GUID интеграции |
| sorcery, rus_debug | Имена команд не входят в переименование |
| Deer, Bjorn, Bjorn_sleeping, BearCave, bjorn_slam, Stone и прочие vanilla ID | Оригинальные игровые ресурсы/анимации |
| pu_id, ZDOVars.*, attach_bed, SfxVol, GuiVol, имена костей | Vanilla save/API/audio contracts |
| ReddeqUS_* | Уже унифицированные prefab/status ID |
| reddequs_* | Уже унифицированные ключи локализации; исправлен только аргумент команды learn telekinesis в EN/RU справке |
| Telekinesis в именах C#-типов, namespace, UI-текстах | Это отображаемые названия/C#-идентификаторы, а не gameplay ID |
| UtilitySorceryDreams/<world>.json | Действующий журнал мира; внутри есть version=1. Пути пользовательских журналов не менялись |
| Структуры progress v1/v2/v3 и Dream v1 | Явная версия внутри документа; сохранена текущая логика и тесты |
| Версия плагина 0.5.3 | Изменение release version не запрашивалось |

## Ограничения, не маскируемые тестами

- Остались два прежних предупреждения MSB3277 (System.Net.Http, System.IO.Compression). Эта задача их не подавляет.
- runic_deer_shift.wav отсутствовал до задачи и остаётся необязательной записью с прежним fallback. Переименованные ресурсы доступны; заглушки не добавлялись.
- telekinesis_throw.wav — сохранённый альтернативный исходник; фактический звук способности использует telekinesis_throw_last.wav. Содержимое обоих сохранено.
- Система создания сновидений отключена в основной ветке до этой задачи; переименование не включает её автоматически. Проверить полный вход/создание комнаты можно только в разрешённой dream-development сборке; recovery-код остаётся.
- Нативный runtime Shift/Player и реальную регистрацию навыка нельзя подтвердить .NET-консольными тестами. Для сетевых/физических сценариев требуется Valheim; тестовый инструментарий игры не подключён.
- Описания config сохранены дословно, включая историческое упоминание DreamDebugMode в одной строке. Это текст справки, а не действующий ключ; актуальный ключ DreamSystem.DebugMode.

Следующий этап — игровая приёмка, а не новое массовое переименование. Имена остальных категорий соответствуют действующим соглашениям.
