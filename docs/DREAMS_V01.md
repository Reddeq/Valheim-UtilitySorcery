# Dreams v0.1 — audit and design

Base: progression eaa01f9 (verified against origin/progression on 2026-11-03). Work: dreams.

## Native boundary (installed Valheim assemblies)

Inspected the installed assembly_valheim.dll with Mono.Cecil, rather than assuming lifecycle signatures. Player.Save writes native format 34: max/current health, max stamina, death protection timer, guardian power/cooldown, Inventory.Save (format 110 / ItemData.Save), knowledge, appearance, food names/timers, native Skills.Save, customData, current stamina, max/current eitr, build UI, drop counters and upgrade seeds. Player.Load unequips and loads these fields in stages; it does not clear all customData. It must never be used as a context switch.

PlayerProfile.SavePlayerData only replaces m_playerData after Player.Save returns. Position is separate: Game.SavePlayerProfile calls SavePlayerData then SaveLogoutPoint; the latter delegates to SetLogoutPoint. Both explicit and automatic logout-point writes must project the ordinary position during a dream. Ordinary spawn/death points are not changed.

Skills remain on the single Player throughout. Player.OnDeath calls HardDeath (m_timeSinceDeath > m_hardDeathCooldown), clears skills for GlobalKeys skill-loss override, otherwise calls Skills.OnDeath when HardDeath is true. Skills.OnDeath uses m_DeathLowerFactor * Game.m_skillReductionRate. Dream death will call precisely that policy without tombstone, ragdoll, death point, respawn or destroying Player; reset the shared death-protection timer once. Ordinary OnDeath stays native.

Existing Harmony patches are installed once by SorceryPlayerHooks.PatchAll. ConcentrationService owns a per-Player pool and Save prefix; SorceryPersistence owns the current progression JSON. Extend these owners rather than duplicating formulas or a second character. AbilityController.OnDisable ends held sessions. Suspension and Recall need explicit boundary cleanup as well.

Bed.Interact changes spawn before sleeping. Intercept only the potion/resume path; retain AttachStart with isBed=false and native teleport fade. Never enroll a dreamer in global sleeping. Existing DreamTeleportService verifies area, assigned network room and local colliders before releasing protection.

ZDO zones are horizontal; height alone does not isolate network visibility. Existing 256m spacing is insufficient for the usual active/nearby zone range. Assign persistent non-overlapping horizontal slots on the server, validate occupied coordinates, and use at least 1024m spacing. A room is one server-created persistent Solid root at Y=5000. Run/floor tags scope all cleanup; no global prefab deletion. Persist assignments separately from transient peer IDs. Native item Save/Load preserves custom item data, quality, durability, stack, crafter, variants and upgrades; use serialization round trips rather than shallow ItemData.Clone.

## Chosen state split

DreamCharacterContext retains only ordinary transient state for the current activation: inventory item instances, equipment, foods, effects, HP/stamina/eitr, guardian cooldown and ordinary position. The stable Inventory object keeps its callbacks while its item list changes. Original ordinary item instances are retained for restoration; a separate immutable native inventory round trip is used by the Save projection, including saves triggered from equipment callbacks. Hidden hand items and selected ammo are explicitly detached and restored. Native Eitr, adrenaline and resource timers are isolated as well. Resume captures the current ordinary state again, including changes made in another world. No entry-time full Player blob is restored. Native skills, knowledge, appearance and permanent Sorcery data stay live.

A narrow validated Player.Save transpiler projects the ordinary inventory, food and resource reads. It does not swap Player state during serialization, and has no exception window that can leave the wrong inventory active. Native Skills.Save and customData stay in the original method. Concentration.Save chooses its retained ordinary pool. SetLogoutPoint projects the ordinary coordinates. Unknown save formats/layouts disable dream entry and leave the ordinary save method unchanged. The installed format 34 is explicitly validated.

DreamPersistence stores versioned, checksummed per-world/per-character run payloads separately from ordinary inventory data. Writes validate before atomic replacement with a previous backup. The server journal controls RunId, assignment, floor, revision, completion and reward amount. The character checkpoint carries only temporary embodiment data; revision mismatches fail closed without touching the ordinary character. Missing/corrupt dream data remains available for diagnostics.

Rewards are authorized by server completion. Balance plus a processed RunId receipt are committed together in the existing progression document, then the ordinary profile is flushed before server acknowledgement. Retrying an unacknowledged completion cannot duplicate a reward. Client requests never specify reward amounts, character identities or instance coordinates.

## Verification scope

Build and pure/IL checks use real installed dependencies. Runtime physics, effects, third-party item integrations, network ownership, disconnect/restart and cloud/local saves require in-game acceptance. The game is not launched automatically. Historical docs/DREAM_SYSTEM_MVP.md describes the old disabled prototype, not this implementation.


## Итог реализации и статус приёмки

Ветка `dreams` создана от актуальной `progression` (`eaa01f9`), совпавшей с `origin/progression` после fetch. Версия сборки — **0.9.0**, чтобы сетевой контроль не смешивал этот протокол с прежней 0.8.0. `main` и `progression` не изменялись; push и merge не выполнялись.

Это сборка для игровой приёмки. Компиляция и автоматические проверки выполнены; запуск Valheim, клиентское прохождение и dedicated-server проверка не выполнялись. Окончательный игровой критерий задания пока не подтверждён.

Проверены реальные зависимости: Jötunn 2.30.2.0, BepInEx 5.4.23.6, Harmony 2.9.0.0. SHA-256 исследованной `assembly_valheim.dll`: `9F959C0396EC4240D47FCBE5D0D062C428CC627244506DB5EA567F9D77B2B769`.

## Архитектура и механизм изоляции

- `DreamRunManager` — новый клиентский жизненный цикл, переходы, сохранение профиля, возобновление и завершение. Прежний `DreamManager` сохраняет только совместимость с legacy-маркером возврата.
- `DreamCharacterContext` — один управляемый Player с отдельными временными предметами, экипировкой, скрытым оружием, выбранными боеприпасами, HP, stamina, Eitr, adrenaline, едой, эффектами, таймерами и cooldown способностей. Реальные предметы остаются отдельными оригинальными экземплярами; копия стартового предмета создаётся через нативные Save/Load.
- `DreamSaveBoundary` — проверяемая проекция нативного `Player.Save`. Заменяет 10 чтений: инвентарь, два чтения еды, шесть чтений ресурсов и cooldown силы Хранителя. Не подменяет Player во время Save и не вызывает Player.Load. Поэтому исключение сериализации не оставляет временную подмену полей.
- `ConcentrationService.BeginDream` — второй независимый pool внутри существующего сервиса. Формулы, регенерация и резервы остаются общими. Обычный Save пишет удерживаемый реальный pool; временный pool попадает в checkpoint забега.
- `DreamRunServer` / `DreamWorldStore` — авторизация RPC, постоянные назначения областей, состояния этажей, ревизии, контрольные точки и серверное завершение.
- `DreamFloorManager` — создание фиксированного помещения, нативные снимки persistent ZDO и ограниченная RunId очистка, включая остатки завершённых забегов после рестарта.
- `DreamRewardService` — счётчик временной награды и квитанции завершения. `DreamRunUI` — строка этажа/Фрагментов и две кнопки у выхода.

При каждом новом входе или продолжении захватывается **текущее** обычное состояние. После игры в мире B продолжение сна мира A не загружает старый Player blob: навыки, настоящий инвентарь и постоянная прогрессия из B остаются актуальными. Снимок обычного состояния живёт только в памяти текущего переключения и не хранится как источник истины всего забега.

Нативное `Humanoid.UnequipAllItems` не очищает `m_hiddenLeftItem`/`m_hiddenRightItem`; эти ссылки обрабатываются отдельно. Нативный `Player.UpdateTeleport` сбрасывает `m_maxAirAltitude`, поэтому переход не заменён прямой установкой transform, способной вызвать урон от высоты предыдущей комнаты.

## Схемы хранения и согласованность

Внутри обычного профиля логически отделены данные:

- `reddeq.utilitysorcery.save.dream_runs` — архив schema 1, привязанный к CharacterId, с отдельной записью на WorldId.
- Запись `DreamRun` schema 1: RunId, владелец, мир, состояние, назначенный слот/размер, FloorIndex, Seed, revision, checkpoint, временные Фрагменты, признак награды этажа, временное состояние персонажа и снимки объектов.
- `DreamCharacterState`: native Inventory format 110 в Base64, ресурсы и таймеры, позиции ячеек скрытого оружия/боеприпасов, еда, позиция, эффекты с временем и скалярными runtime-полями (включая остаток яда/горения).
- `reddeq.utilitysorcery.save.progression`: прежняя progression v5 с необязательным `dreamRewardReceipts`; баланс и RunId квитанция записываются одним обновлением этого документа.
- `reddeq.utilitysorcery.save.dream_deaths`: квитанции уже применённого нативного штрафа смерти. Они сохраняются в том же Player-пакете, что и Skills.Save.

Серверный журнал: `BepInEx/config/UtilitySorceryDreams/<worldUID>.runs`. Его нужно переносить вместе с миром. Отдельные legacy `<worldUID>.json` не перезаписываются новым форматом.

Envelope version 1 содержит SHA-256 и Base64 framework JSON. Перед записью выполняются валидация, повторное чтение сериализованного формата и проверка существующего файла. Сервер пишет `.tmp`, Flush(true), атомарно заменяет основной файл и сохраняет `.bak`. Повреждённые/неизвестные данные не заменяются пустым документом. Автоматическое восстановление сомнительной копии поверх корректной записи не производится.

Серверная контрольная точка содержит согласованную пару временного персонажа и состояния этажа. При рестарте мир может содержать более старые ZDO; они очищаются по RunId, затем восстанавливается серверная checkpoint-пара. Более новый клиентский checkpoint не сливается произвольно с более старым серверным этажом. Исключение — ещё не подтверждённый первый вход: при совпадении RunId, владельца, мира, этажа и ревизии уже сохранённая начальная копия предмета используется повторно, без нового копирования из обычного инвентаря. При обрыве связи возможен откат временного прогресса к последней принятой сервером контрольной точке (период отправки — 5 секунд и нативные сохранения); это ограничение, а не подтверждение сохранения каждого последнего кадра.

## Player.Save/Load, навыки и смерть

`PlayerProfile.SavePlayerData` заменяет пакет лишь после успешного Player.Save. Save продолжает нативно писать живые навыки, знания, внешность, customData и остальные поля формата. Для предметов/еды/ресурсов используется удерживаемое обычное состояние. `PlayerProfile.SetLogoutPoint` отдельно получает обычную позицию, включая время возврата.

Порядок нормального Game.Shutdown проверен в DLL: SavePlayerProfile выполняется до ZNetScene.Shutdown и ZNet.Shutdown. При выходе обычный профиль сохраняется через проекцию, а временное состояние — в отдельном архиве. При входе загружается обычный персонаж; продолжение доступно через кровать, без автотелепорта.

Player.Load не служит переключателем контекстов. Native Load читает customData из пакета после префиксов, но не очищает старый словарь целиком. `DreamLoadHooks` применяет уже существующий в SorceryPersistenceHooks шаблон: убирает только старые значения собственных ключей **в памяти**, native Load возвращает ключи нового профиля; при исключении прежние payload возвращаются. Файлы этим hook не удаляются.

Навыки не копируются и не замораживаются. Смерть вызывает только нативную skill-ветку: DeathSkillsReset → Skills.Clear, иначе `m_timeSinceDeath > m_hardDeathCooldown` → Skills.OnDeath. Процент и множитель сложности берутся из игры. Время защиты обнуляется один раз; обычные могила, ragdoll, death point и RequestRespawn не вызываются. Без активного контекста сна Player.OnDeath остаётся нативным.

При успешном пробуждении сервер определяет сумму, клиент атомарно добавляет баланс плюс RunId квитанцию в текущую прогрессию, сохраняет обычный профиль и только после успешного возврата/сохранения подтверждает завершение серверу. Повторный ответ после сбоя видит квитанцию и не выдаёт награду снова. Если файл профиля временно не сохраняется, игрок возвращается в безопасное место, а подтверждение серверу ждёт успешной записи.

## Области и сетевые границы

Назначения постоянны для пары мир/персонаж. Новые слоты используют ограниченную сетку 4×4, высоту из серверного конфига (по умолчанию 5000) и горизонтальный шаг 1024 м. Число доступных назначений задаёт InstanceCount (по умолчанию 2, максимум 16). Занятый чужой геометрией кандидат пропускается; существующее назначение самовольно не переносится. Legacy-комнаты и посторонние ZDO не удаляются.

Комната — один server-created persistent Solid ZDO с неизменяемой геометрией, потолком, освещением и выходом. На следующем этаже сохраняется новая ревизия, удаляется прежняя геометрия, создаётся новый root в той же области. RunId/FloorIndex/Seed/InstanceOrigin поступают из серверного забега. Полноценного worldgen нет.

Root и динамические сетевые объекты помечаются RunId, этажом, ревизией и границами. Принадлежность динамического объекта определяется источником создания через `DreamSpawnScope`, а не близостью к комнате. Очистка забега ограничена его метками, принимает владение на сервер и удаляет ZDO через ZDOMan. Повторная очистка безопасна. Однократный стартовый индекс находит также orphan ZDO от завершённого до аварии забега; регулярный поиск ограничен секторами области и уже помеченными ID. Устаревшая ревизия этажа удаляется, а её объекты не попадают в новую контрольную точку.

Маркированные предметы не принимаются обычным/чужим инвентарём. Штатные переносы, контейнеры, pickup, порталы и Сдвиг проверяют границу; обычные переносы внутри того же сна сохраняются. Выброшенные/брошенные объекты получают те же метки и уничтожаются при выходе за ограниченную область. Телекинез проверяет границы также на сервере. Перед переключением отменяются удержание, Быстрый бросок, Подвеска и Возврат; обычные действия вне сна не получают новых ограничений.

Запросы не содержат произвольной суммы награды или чужого CharacterId. Владелец определяется по peer, character ZDO, owner и playerID. Вход/переход/выход связаны с RunId, ревизией и запросом. Ответы принимаются только от сервера. Как и нативный Valheim, система доверяет владельцу инвентаря/персонажа; это не отдельный античит против изменённого клиента.

## UI, вход и отладка

Зелье использует MeadHealthMinor визуал; рецепта нет, даже если сохранился legacy PotionRecipeEnabled. Эффект сохраняется при неуспешном входе и расходуется только после Active. Перехватывается только вход/продолжение через кровать, без SetSleeping, глобального пропуска времени и изменения spawn point. Тестовый перенос — предмет из выбранной ячейки hotbar, только при создании первого временного состояния нового забега.

Выход комнаты даёт один временный Фрагмент за этаж и открывает «Пробудиться» / «Продолжить сон». Повторное взаимодействие не выдаёт Фрагмент снова. Полноценный UI транса не менялся. Временные колдовские материалы не могут оплатить постоянное пробуждение или обучение; проверка находится в общем ResourceProgressionService.Spend. Пассивный Сдвиг хранит cooldown сна в checkpoint, не в постоянной прогрессии; обычные runtime cooldown тоже переключаются независимо. Нативный XP при этом не замораживается.

Все команды проходят существующий `sorcery` маршрутизатор; config reload и команды существ не заменяются. Администратору нужен `DreamSystem.DebugMode=true`:

| Команда | Назначение |
| --- | --- |
| `sorcery dream potion` | Выдать одно зелье с серверным разрешением |
| `sorcery dream status` | RunId, мир, этаж, состояние, ревизия, checkpoint |
| `sorcery dream list` | Серверное назначение собственной области |
| `sorcery dream create` | Создать тестовый этаж без переключения персонажа |
| `sorcery dream enter` | Тестовый вход без зелья и кровати |
| `sorcery dream wake` / `exit` | Безопасное тестовое пробуждение |
| `sorcery dream death` | Завершить активный сон с нативным штрафом |
| `sorcery dream save` | Сохранить checkpoint и обычный профиль |
| `sorcery dream check` | Проверить сохранённый envelope/схему и native Inventory Save/Load round trip в отдельном инвентаре |
| `sorcery dream recover` | Безопасно приостановить свой сон и вернуться; не требует admin |

Проверка `/check` не заменяет загрузку профиля из файла или игровую приёмку.

## Проверки и развёртывание

- Финальный полный набор прошёл: **6040 проверок**; отдельный запуск Dreams — **47 проверок**. RU/EN локализация: 203 ключа на язык, 0 ошибок и 0 предупреждений. Проверка diff также прошла. Это автоматические проверки, а не игровой прогон.
- Проверяются реальные схемы DLL, фактический transpiler на их IL, неприкосновенность Skills.Save, codec/checksum/unknown version, отказ перезаписи корректной/повреждённой записи, `.bak`, однократная выплата после round trip, нативная skill-ветка, награда этажа, переход и независимость областей/инвентарей.
- Изменение теста запрета vanilla Eitr ограничено двумя типами сериализации Dreams. Использовать Eitr для оплаты существующих способностей по-прежнему запрещено проверками.
- Release собирается локальным .NET 8 SDK с реальными DLL. Два прежних MSB3277 касаются System.Net.Http и System.IO.Compression; они не подавлены. Новые C# warnings не допускаются.
- DeployToTestProfile копирует только UtilitySorcery.dll и локализацию; Build.local.props, зависимости, настройки и сохранения не изменяются. Игра не запускается.
- В имеющемся Test сохранены `Enabled=false`, `DebugMode=false`, `InstanceCount=2`. Для игровой проверки Dreams нужно самостоятельно включить `[DreamSystem] Enabled=true`; для отладки также DebugMode=true. Автоматически эти пользовательские настройки не менялись.

## Обязательная ручная приёмка и ограничения

Выполнить все восемь сценариев из задания: независимость/прочность меча; временный предмет через autosave и перезаход; мир A → мир B с изменением инвентаря и XP → возврат в A; смерть с проверкой native difficulty/защиты; однократная выплата; несколько этажей с проверкой ZDO; два клиента на dedicated; сбои на каждой границе сохранения/перехода/платежа.

Дополнительно проверить скрытое оружие и выбранную стрелу, яд/горение/регенерацию/еду, полное/пустое значение Концентрации, активные удержание/Подвеску/Возврат/Быстрый бросок, исчезновение кровати/опоры, fallback без StartTemple icon, штатную смерть вне сна, local/cloud профиль, старый legacy recovery marker и команду config reload.

Ограничения v0.1: один фиксированный шаблон без врагов; тестовая награда 1 Фрагмент; слот назначается персонажу постоянно, а не перераспределяется; временной прогресс при обрыве может откатиться к последней серверной checkpoint-паре. Generic сохранение произвольных ссылочных runtime-полей чужих StatusEffect и переназначение старых ZDO connection UID при восстановлении сложных пользовательских механизмов не реализованы. Сторонние дополнительные инвентари и Player.Save patches требуют отдельной игровой проверки; базовый item customData проходит нативный item serializer. Другая модификация может занять те же области или расширить сетевую видимость; серверная проверка ZDO и клиентская проверка коллайдеров блокируют известные конфликты, совместимость со всеми модами не заявляется.

Legacy данные сохраняются для возврата прежних персонажей; они не превращаются молча в новый рогалик-забег. Повреждённые архивы/журналы оставляются для диагностики; автоматического удаления всех пользовательских данных нет.

## Коммиты этапов

1. `a9c2af6` — аудит и схема разделения.
2. `d5297cd` — DreamCharacterContext и временная Концентрация.
3. `5c61f5f` — DreamPersistence и регрессии повреждения.
4. `de998c0` — серверные назначения и снимки этажей.
5. `a045128` — зелье, кровать и клиент/серверный цикл.
6. `19aa261` — смерть, пробуждение и сбои settlement/save.
7. `306c01b` — этажи, Фрагменты и минимальный UI.
8. `a7a13a7` — границы предметов/способностей, эффекты и загрузка.
9. Финальный коммит стабилизации 0.9.0 — итоговый hash и результаты приведены в `TestResults/Dreams-v0.1-report.md` после завершения сборки.

## Принадлежность динамических объектов

В текущей игровой DLL подтверждены синхронные фабрики: существующий Attack.FireProjectileBurst делает Instantiate → IProjectile.Setup; Player.PlacePiece делает Instantiate; Projectile.SpawnOnHit делает Instantiate/DropItem; CharacterDrop.OnDeath вызывает DropItems. Метка наследуется в этих вызовах, если источник — текущее воплощение либо уже помеченный объект. Выброшенные временные предметы также получают метку из своего item customData при SaveToZDO. Вложенная фабрика с чужим источником временно очищает контекст, а finalizer восстанавливает прежний контекст даже при исключении. Возврат обычного состояния также выполняется без контекста создания объектов сна.

Общий hook CreateNewZDO действует только внутри такого подтверждённого вызова. Непомеченные worldgen ZDO остаются чужими даже в том же секторе; обычные вызовы без текущей метки не меняют создаваемые ZDO. Игроки не помечаются, существующие метки не переписываются. Фоновое создание объектов сторонними модами вне этих фабрик и их асинхронные цепочки требуют отдельной интеграции и игровой проверки.
