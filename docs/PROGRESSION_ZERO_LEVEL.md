> **Исторический документ.** С 23.11.2026 уровни мощности способностей и модификаторов не используются. Актуальные параметры: [FIXED_ABILITY_BALANCE_2026_11.md](FIXED_ABILITY_BALANCE_2026_11.md). Нативные навыки и их скидка расхода сохранены.

> Текущие правила пробуждения, рецептов и цен: [DREAMS_AWAKENING_PROGRESSION.md](DREAMS_AWAKENING_PROGRESSION.md). Прежние способы через пыль и временные цены ниже относятся к истории реализации.

# Уровни 0–100 и развитие Телекинеза

Актуальное дополнение: Воздушный сдвиг теперь развивается от 0 до 100 через те же покупки и выбор мощности.
Вертикальная высота — `3 + 0,12L` м; существующие сохранения с изученным уровнем 0 остаются действительными.
Ниже сохранён исторический отчёт 0.8.0; прежнее исключение Air Shift из развития заменено
[вертикальным режимом](VERTICAL_AIR_SHIFT.md).

## Аудит перед изменениями

Рабочая ветка `progression`, исходный коммит `039f430`. `main` не изменяется.
Существующие незакоммиченные правки возврата Подвески сохраняются отдельно.

Модель v4 считает изученный элемент уровнем 1, а владение уже хранит отдельными списками.
Новая схема должна однократно вычесть 1 из изученного уровня и выбранной мощности;
старые данные без уровней получают 0. Баланс и история затрат сохраняются.
Настройки MaximumMarkLevel / MaximumAbilityLevel / MaximumModifierLevel удаляются.
Предел элементов фиксируется на 100; у Воздушного сдвига — 0 без развития.
Счётчики Метки сохраняют тип int с защитой переполнения, общий уровень и цены используют long.

`TelekinesisPhysicsController` управляет **положением** через линейное ускорение:
ошибка положения → желаемая скорость → демпфирование → ограниченное ускорение.
Используются `BaseControlForce` (коэффициент положения), `Damping` (1/с),
`MaximumMovementSpeed` (м/с), `MaximumAcceleration` (м/с²) и отклик на массу.
В этом контроллере нет управления ориентацией, angularVelocity, torque или предела угловой скорости.
Поэтому прибавка +1 к угловой скорости не подменяет управляемость и не вводится без согласования.
Подтверждённые изменения: дальность `15 + 0,2L` м и сила броска `BaseThrowPower + L`.
Текущая сила — прирост скорости импульса в м/с при опорной массе (база 18), а не сила в ньютонах;
массовый коэффициент и суммарная скорость ограничиваются отдельно.

Карта сетевых потребителей: Acquire / Resume / heartbeat, lease, серверные Valid и Impact,
обычный выбор / удержание / scroll / бросок, сопровождение Подвески и её освобождение.
Сервер должен проверять новую мощность 0…100 после проверки peer, владельца и состояния персонажа,
а не принимать произвольную дальность / скорость из запроса. Версия мода обновляется при изменении пакетов.

Удаляемая инфраструктура: EitrCost / EitrSpent / InsufficientEitr, старые reserve-поля,
MarkEitrBonus, конфигурации цены / резерва и skill endpoints, неиспользуемые интерполяционные
обёртки и тесты старого баланса. Проверки vanilla Eitr у магического оружия сохраняются.
Vanilla HUD эйтра используется только как визуальный шаблон Концентрации.

## Итоговая реализация 0.8.0

### Компоненты

- `src/Progression`: схема v5, миграция, валидация, покупки и выбор мощности; счётчики Метки.
- `src/Abilities/AbilityBalance*`: единые формулы и доступ к выбранной мощности владельца.
- `src/Abilities/Telekinesis`: захват, удержание, scroll, бросок, Подвеска, lease, публикация мощности и серверная валидация.
- `src/Abilities/Shift`, `src/Core/ModConfig`, `src/Concentration`: удаление старой экономики и её подписок.
- `src/UI`, `src/Localization`, `Translations/{English,Russian}/ui.json`: характеристики транса, единицы и HUD.
- `src/Effects/ShiftEffectsSystem`: допустимая дальность визуального события соответствует максимуму Сдвига 55 м.
- `tests`: граничные уровни, миграция, покупки, физические расчёты, IL-проверки и удаление устаревших тестов.
- `manifest.json`, проект и `ModConstants`: версия 0.8.0; README и пример cfg актуализированы.

### Формулы

`L` — выбранная мощность 0…100; `D = 1 − 0,002 × clamp(Skill, 0, 100)`.
Владение определяется списками изученных элементов. Новый изученный элемент имеет уровень и мощность 0.
Покупка увеличивает только изученный уровень. Воздушный сдвиг остаётся на 0 без покупки уровней.

| Элемент | Окончательная формула |
|---|---|
| Метка | Уровень `1 + C + R`; ёмкость `20 + C`; регенерация `1 + 0,05R` |
| Сдвиг | Дальность `5 + 0,5L` м; стоимость `(5 + L)D` |
| Пассивная защита | Резерв `(10 + L)D`; cooldown `max(0, 30 − 0,2L)` с |
| Активная защита | Стоимость `(5 + L)D`; дополнительная неуязвимость `0,01L` с сверх прежней базы 0,35 с |
| Атакующий сдвиг | Бонус `1 + L`%; доплата `1 + L`; полная цена `(5 + Lshift + 1 + L)D`; дальность основной способности |
| Телекинез | Удержание `(1 + 0,1L)D /с`; бросок `(5 + L)D`; дальность `15 + 0,2L` м |
| Управление Телекинезом | Предельная скорость `MaximumMovementSpeed + 0,05L` м/с; предельное ускорение `MaximumAcceleration + 0,1L` м/с² до прежнего массового коэффициента |
| Обычный бросок | Прирост скорости `BaseThrowPower + L` м/с при опорной массе; база 18 |
| Возврат | Резерв `(10 + L)D`; скорость `10 + L` м/с |
| Импульс | Стоимость `(5 + L)D`; бонус скорости и прямого урона `5 + L`% |
| Быстрый бросок | Собственная стоимость `(5 + L)D`; скорость и её предел `30 + L` м/с |
| Подвеска | Резерв `20D` за объект; `1 + floor(L / 10)` объектов, дополнительно ограниченных ёмкостью |

У Метки нет конфигурационного или игрового потолка. Отдельные счётчики используют int,
общий уровень и цены — long. Перед изменением проверяются границы счётчика, цены и истории затрат;
при отказе валюта и прогресс не меняются. Float-характеристики при этих границах остаются конечными;
на очень больших значениях действует обычная точность float.
Временные цены: `BaseUpgradeCost + UpgradeCostStep × LearnedLevel` для элементов;
для Метки индекс равен `MarkLevel − 1`. По умолчанию база 10 и шаг 5.

### Миграция сохранений

Ключ основного JSON сохранён. v4→v5 однократно вычитает 1 из уровня и выбранной мощности
каждого изученного элемента. Например, 11/5 становится 10/4, а 1/1 — 0/0.
Владение, активации, слоты, выбранная способность, пробуждение, видимость Метки, cooldown,
счётчики Метки, Фрагменты и история затрат сохраняются. Нативные навыки и XP не перезаписываются.
v1/v2/v3 проходят существующую цепочку и получают изученные элементы уровня 0.

Перед записью проверяется исходная и преобразованная схема, затем round-trip настоящего codec.
Точный исходный JSON v4 сохраняется в `reddeq.utilitysorcery.save.progression_backup_vfour`;
старый `progression_backup` также сохраняется. Существующие копии не заменяются.
Повреждённая или будущая схема блокирует запись. Загрузка другого персонажа очищает и восстанавливает
собственные backup-ключи вместе с основным состоянием.

Особый случай: прежний тестовый конфиг позволял уровни выше 101. Их невозможно перенести
в диапазон 0…100 без потери покупок. Такое сохранение отклоняется с диагностикой и сохраняется
нетронутым; автоматического обрезания уровня или удаления истории затрат нет.

### Физика и сеть

Контроллер удержания не вращает объект. Его параметры при опорной массе:
коэффициент положения 12 с⁻², демпфирование 7 с⁻¹, командная скорость до `10 + 0,05L` м/с,
управляющее ускорение до `25 + 0,1L` м/с² при стандартных базовых настройках.
На мощности 100 пределы равны 15 м/с и 35 м/с². Гравитация компенсируется отдельно.
Неявное демпфирование и отклик массы сохранены; лишний параметр skill multiplier удалён.
Утверждённые прибавки берутся от выбранной мощности основной способности, включая сопровождение
Подвески. UI и серверная проверка перемещения используют те же расчёты. Нативный навык, коэффициент
положения и демпфирование не меняют эти прибавки; параметры броска от них не зависят.
Дополнение управления проверено отдельно: 130 проверок Телекинеза и 786 проверок UI;
локализации RU/EN — по 197 ключей, без ошибок и предупреждений. Новые игровые проверки:
на мощности 0/50/100 сравнить пределы 10/12,5/15 м/с и 25/30/35 м/с² при стандартных настройках,
повторить с тяжёлым объектом и Подвеской. Фактическая скорость зависит от расстояния до точки,
массы и внешних столкновений: формулы задают управляющие пределы.

Обычный бросок добавляет `(BaseThrowPower + L) × MassResponse` к скорости по направлению прицела.
`MassResponse = (reference / max(reference, effectiveMass))^ThrowMassInfluence` сохранён.
Импульс каждого Rigidbody равен приросту скорости, умноженному на его физическую массу.
Предельная итоговая скорость — `ThrowVelocityLimit + L` (база 30), поэтому разрешённый прирост
не срезается прежним потолком. Унаследованная скорость учитывается решением ограничения скорости
вдоль направления броска; она не заменяется целиком. Быстрый бросок сохраняет собственную формулу.
Низкий native `Rigidbody.maxLinearVelocity` временно повышается до разрешённого предела полёта;
после завершения возвращается, если настройка всё ещё принадлежит этому компоненту.

Клиент и сервер используют общий расчёт дальности для захвата, удержания, scroll, броска,
Подвески, возврата из Подвески и освобождения за пределами дальности. Сохранены геометрические допуски,
проверки пути и защищённых зон, ownership, peer identity, здоровье, пробуждение, порядок запросов,
таймауты, лимиты скорости, pending impact и защита от повторов.
Из RPC не принимаются произвольные дальность и скорость. Сервер читает выбранную и изученную
мощность из owner-published ZDO персонажа и проверяет `0 ≤ power ≤ learned ≤ 100`.
Для Подвески опубликованный лимит сверяется с выбранной мощностью и доступной ёмкостью.
Lease передаёт проверенную мощность; все reader/writer обновлены совместно.
Встроенная проверка Jotunn `EveryoneMustHaveMod` / `VersionStrictness.Patch` вместе с версией 0.8.0
отклоняет несовместимые версии. Модель доверия остаётся штатной моделью Valheim с данными владельца;
это не защита от редактирования локального персонажа.

### Очистка эйтра и интерфейс

Удалены настройки стоимости/резерва/бонуса Метки, неиспользуемые skill endpoints,
пустые совместимые обёртки, старые enum aliases и подписки. Рабочие имена —
`ConcentrationCost`, `ConcentrationSpent`, `InsufficientConcentration`, `ReservedConcentration`.
Удалены неиспользуемый множитель мировой оплаты и Eitr-токены локализации.
Не изменены ванильная еда, посохи, классификация магического оружия через `m_attackEitr`
и использование родного HUD эйтра как визуального шаблона.

Транс показывает мощность 0, текущие и следующие характеристики, фактическую скидку,
дальность/импульс/пределы скорости Телекинеза и лимит Подвески.
На уровне 100 покупка недоступна и не списывает Фрагменты; Метка продолжает улучшаться.
HUD использует `FloorToInt` только для цифры. Резерв, геометрия полоски, шрифт и скрытие сохраняются.

### Игровая приёмка

Проверка первоначального перехода на уровни 0–100 от 03.11.2026, до добавления прогрессии управления:

- `build.ps1 -Configuration Release -RunChecks`: успешно, **5748 проверок**.
- Локализации: English/Russian по 195 ключей, 0 ошибок и 0 предупреждений.
- Release: 0 ошибок; два прежних MSB3277 (`System.Net.Http`, `System.IO.Compression`), новых C# предупреждений нет.
- Отдельная временная копия только индексируемых файлов: мод и тестовый проект компилируются
  с реальными зависимостями, без зависимости от незакоммиченной функции возврата Подвески.
- `DeployToTestProfile` установил DLL версии 0.8.0.0 и переводы. SHA-256 DLL сборки и профиля совпадает:
  `839171CD5FF04E0E4E896467ACC5F1554976B91710888E03CCD135B8730DDC79`.
- RU/EN `ui.json` в профиле совпадают с исходниками; `Build.local.props` сохранён.
- Ветка `progression`; `main` остаётся `20209e3dccf29a348cbc1f4cce23bef28e0d01f3`.
  Исходные пользовательские изменения сохранены вне новых коммитов. Новые коммиты локальные.

Автоматические расчёты и анализ IL не заменяют реальный Unity physics и мультиплеер.
Игра агентом не запускалась и не перезапускалась.

1. Загрузить прежнего персонажа: проверить уровни 1→0 и 11/5→10/4, Фрагменты, историю покупок,
   слоты, активации, XP и скрытую Метку; перезайти дважды и проверить однократность миграции.
2. Изучить новую способность/модификатор: 0/0; купить 0→1, выбрать 0 и 1; на 100 проверить отказ покупки.
3. Сравнить UI и расход при навыках 0/50/100, при точной цене и нехватке Концентрации.
   Проверить независимость обычного/быстрого броска и однократную скидку атакующего Сдвига.
4. На мощностях 0/10/50/100 проверить дальность 15/17/25/35 м: выбор, захват, scroll, удержание,
   бросок, подвеску и возврат. Повторить на host и dedicated server с двумя клиентами.
5. Проверить обычный бросок лёгкой стопки, оружия, бревна, пустой/гружёной телеги и корабля;
   у тяжёлых объектов рост импульса сохраняет прежний массовый отклик. Проверить быстрый бросок
   до расчётных 130 м/с, попадания/промахи, ограничения урона и восстановление настроек Rigidbody.
6. С достаточной ёмкостью проверить Подвеску 0/9→1, 10/19→2, 20→3, 50→6, 100→11;
   затем нехватку ёмкости, FIFO, защищённые зоны, выход из дальности и отключение владельца.
7. Проверить дробные значения HUD 4,99→4, 5→5, 5,99→5, 19,99→19, 20→20,
   резерв, скрытие после простоя и одинаковый шрифт с родными полосками.
8. Проверить ванильные посохи и еду; настройки Configuration Manager не содержат старой экономики.

Рост линейной скорости и ускорения управления согласован и реализован. Игровые источники Фрагментов,
развитие Воздушного сдвига и перераспределение покупок в эту задачу не входят.

## Полный список файлов изменений 0.8.0

Статус `D` означает удалённую устаревшую обёртку; список исключает исходные пользовательские правки.

```text
M	README.md
M	ReddeqsUtilitySorcery.csproj
M	Translations/English/ui.json
M	Translations/Russian/ui.json
M	docs/CONCENTRATION_MIGRATION.md
A	docs/PROGRESSION_ZERO_LEVEL.md
M	docs/config_example.cfg
M	manifest.json
M	src/Abilities/AbilityBalance.cs
M	src/Abilities/AbilityBalanceRuntime.cs
M	src/Abilities/AbilityCastSettings.cs
M	src/Abilities/AbilityController.cs
M	src/Abilities/AbilityResult.cs
M	src/Abilities/Shift/DefensiveShiftConfig.cs
M	src/Abilities/Shift/DefensiveShiftRules.cs
M	src/Abilities/Shift/DefensiveShiftService.cs
M	src/Abilities/Shift/OffensiveShiftConfig.cs
D	src/Abilities/Shift/ShiftBalance.cs
M	src/Abilities/Telekinesis/ImpulseConfig.cs
M	src/Abilities/Telekinesis/ImpulsePayment.cs
M	src/Abilities/Telekinesis/ImpulseRules.cs
M	src/Abilities/Telekinesis/ImpulseService.cs
M	src/Abilities/Telekinesis/QuickThrowConfig.cs
M	src/Abilities/Telekinesis/QuickThrowService.cs
M	src/Abilities/Telekinesis/QuickThrowSession.cs
M	src/Abilities/Telekinesis/QuickThrowTargeting.cs
M	src/Abilities/Telekinesis/RecallConfig.cs
M	src/Abilities/Telekinesis/RecallService.cs
M	src/Abilities/Telekinesis/SuspensionConfig.cs
M	src/Abilities/Telekinesis/SuspensionService.cs
M	src/Abilities/Telekinesis/TelekinesisAbility.cs
M	src/Abilities/Telekinesis/TelekinesisBalance.cs
M	src/Abilities/Telekinesis/TelekinesisConfig.cs
M	src/Abilities/Telekinesis/TelekinesisImpactHandler.cs
M	src/Abilities/Telekinesis/TelekinesisLease.cs
M	src/Abilities/Telekinesis/TelekinesisNetworkManager.cs
M	src/Abilities/Telekinesis/TelekinesisPhysicsController.cs
M	src/Abilities/Telekinesis/TelekinesisPhysicsMath.cs
A	src/Abilities/Telekinesis/TelekinesisPowerState.cs
M	src/Abilities/Telekinesis/TelekinesisServer.cs
M	src/Abilities/Telekinesis/TelekinesisSession.cs
M	src/Abilities/Telekinesis/TelekinesisThrowController.cs
M	src/Concentration/ConcentrationService.cs
M	src/Core/ConfigReloadValidation.cs
M	src/Core/ModConfig.cs
M	src/Core/ModConstants.cs
M	src/Core/SorceryZdoKeys.cs
M	src/Effects/ShiftEffectsSystem.cs
M	src/Equipment/PassiveIndicatorConfig.cs
M	src/Input/SorceryInput.cs
M	src/Localization/SorceryLocalizationKeys.cs
M	src/Plugin.cs
M	src/Progression/LevelProgressionRules.cs
M	src/Progression/LevelProgressionService.cs
M	src/Progression/PlayerSorceryData.cs
M	src/Progression/SorceryAwakeningService.cs
M	src/Progression/SorceryPersistence.cs
M	src/Progression/SorceryPersistenceHooks.cs
M	src/Progression/SorceryPlayerHooks.cs
M	src/Progression/SorceryProgression.cs
M	src/UI/AbilityStatsFormatting.cs
M	src/UI/AbilityStatsProvider.cs
M	src/UI/ConcentrationHud.cs
M	src/UI/SorceryUI.cs
M	tests/AbilitySkillChecks.cs
M	tests/AbilityStatsChecks.cs
M	tests/ConcentrationBalanceChecks.cs
A	tests/ConcentrationCleanupChecks.cs
M	tests/ConcentrationIntegrationChecks.cs
M	tests/ConcentrationProgressionChecks.cs
M	tests/ConcentrationPurchaseChecks.cs
M	tests/ConfigReloadChecks.cs
M	tests/DefensiveShiftChecks.cs
M	tests/ImpulseChecks.cs
M	tests/InternalIdentifierChecks.cs
M	tests/OffensiveShiftChecks.cs
M	tests/PassiveIndicatorChecks.cs
M	tests/PermanentMarkChecks.cs
M	tests/Program.cs
M	tests/QuickThrowChecks.cs
M	tests/QuickThrowCombatChecks.cs
M	tests/RecallChecks.cs
M	tests/RecallHandVfxChecks.cs
M	tests/ShockwaveChecks.cs
M	tests/SuspensionChecks.cs
M	tests/TelekinesisChecks.cs
M	tests/TelekinesisModifierBalanceChecks.cs
A	tests/TelekinesisProgressionChecks.cs
M	tests/TelekinesisSfxChecks.cs
M	tests/TelekinesisThrowChecks.cs
A	tests/ZeroLevelProgressionChecks.cs
```
