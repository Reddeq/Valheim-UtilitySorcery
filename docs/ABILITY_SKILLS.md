# Независимые навыки способностей

Модификатор [Импульс](TELEKINESIS_IMPULSE.md) относится к Телекинезу, но не зависит от уровня навыка и не начисляет дополнительный XP. Обычный опыт оружия при попадании сохраняется; выбранный в другом слоте Сдвиг не меняет доступность Импульса.

Актуально на 27.10.2026. Каждая самостоятельная способность Utility Sorcery обладает собственным нативным навыком, если явно не предусмотрено иное.

| Способность | Постоянный Skill ID | Название RU / EN |
|---|---|---|
| shift | reddeq.utilitysorcery.skill.shift | Прикладное колдовство: Сдвиг / Utility Sorcery: Shift |
| telekinesis | reddeq.utilitysorcery.skill.telekinesis | Прикладное колдовство: Телекинез / Utility Sorcery: Telekinesis |

Прежний общий навык больше не регистрируется, в том числе скрыто. Тестовый XP не переносится; новые нативные навыки начинаются с 0. Сохранения персонажей автоматически не редактируются и не удаляются. Это намеренное изменение до первого публичного релиза; прежние указания SPEC/AGENTS об одном неизменяемом навыке заменены текущим заданием.

## Регистрация и доступ

SkillIds содержит постоянные ID. AbilitySkills.CreateConfigs связывает ability ID с Jotunn SkillConfig: отдельный UID, локализованные имя/описание, IncreaseStep=1. Единственное место AddSkill обслуживает весь каталог. Перед добавлением Register проверяет SkillManager.GetSkill(identifier), поэтому повторный запуск и повтор после частично завершённой регистрации используют существующие определения.

SkillService копирует соответствие abilityId -> SkillType и отклоняет пустые ID, None и повторяющиеся SkillType. Операции GetLevel, GetNativeProgress, AddExperience требуют явного abilityId. Неизвестный ID возвращает None/0/null/false без обращения к другому навыку и без записи XP. Нет глобального текущего навыка, привязки к UI, собственного счётчика XP или данных уровней в PlayerSorceryData.

AbilityContext получает неизменяемый AbilityId из определения фактически исполняемой способности. SkillLevel и AddExperience используют этот ID. Будущая способность добавляет SkillId, переводы и запись CreateConfigs; отдельная инфраструктура навыков не нужна. Будущее изучение за шкуры сможет вызвать AddExperience(player, abilityId, amount) после авторизованного расходования ресурсов; обмен сейчас не реализован.

Диапазон 0–100, кривая, сохранение, смерть, множители мира и статусные модификаторы остаются в Valheim/Jotunn. XP идёт через Player.RaiseSkill. GetTotalProgress только вычисляет диагностику из нативного состояния и проверенной нативной кривой. Делегаты к закрытым GetSkill/GetNextLevelRequirement создаются однократно обычной рефлексией, без Harmony-патчей и без отражения в игровом цикле.

## Все прежние потребители общего уровня

| Файл / место | Новый источник |
|---|---|
| ShiftAbility.GetCastSettings | context.SkillLevel навыка shift: стоимость |
| ShiftAbility.Validate | context.SkillLevel навыка shift: дальность обычного, воздушного и атакующего Сдвига |
| DefensiveShiftController.UpdateDodge | GetLevel(player, AbilityIds.Shift): стоимость активной защиты |
| DefensiveShiftController.TryPrevent | GetLevel(player, AbilityIds.Shift): диагностика требуемого резерва |
| DefensiveShiftService.ApplyReserve | GetLevel(player, AbilityIds.Shift): фактический пассивный резерв |
| DefensiveShiftHooks.SkillChanged | проверяет SkillType именно shift; пересчитывает максимум после его XP |
| TelekinesisAbility.Validate | context.SkillLevel навыка telekinesis: захват и проверка расхода |
| TelekinesisSession, конструктор | GetLevel(player, AbilityId), где AbilityId всегда telekinesis: сетевой запрос |
| TelekinesisSession.FixedTick, создание физического контроллера | тот же навык сеанса: дистанция удержания |
| TelekinesisSession.FixedTick, рабочий шаг | тот же навык: дальность, расход, сила, влияние массы, ускорение и торможение |
| TelekinesisSession.Scroll | тот же навык: максимальная дистанция после прокрутки |
| TelekinesisSession.Interact | тот же навык: проверка стоимости броска |
| TelekinesisThrowController.Launch | GetLevel(player, AbilityIds.Telekinesis): дальность, стоимость и мощность броска |
| DebugSkillCommand level/progress/xp | явно указанный и проверенный abilityId |

Отдельных формул уровня у Air Shift и Offensive Shift нет: оба получают дальность из ShiftAbility.Validate. Дистанции защитных модификаторов, cooldown и другие не зависящие от уровня настройки сохранены.

## Маршрутизация XP

| Источник | Получатель | Момент и прежние ограничения |
|---|---|---|
| AbilityController | context.AbilityId; сейчас shift | Только после Execute.Success, прежний SkillGain |
| TelekinesisSession.End | неизменяемый AbilityId сеанса = telekinesis | Прежние секунды успешного удержания и предел XP; ended устанавливается до начисления |
| TelekinesisThrowController.Launch | AbilityIds.Telekinesis | Только после реального импульса, прежний XPPerThrow |
| DebugSkillCommand xp | указанный abilityId | Только положительное конечное число, прежние ограничения доступности |

Отказ, нехватка эйтра и переключение сами по себе XP не создают. При прерывании удержания выдаётся только уже заработанный за успешные шаги XP согласно прежним правилам. Повторный End ничего не начисляет. После успешного броска сеанс завершается по прежнему пути, а активный flight блокирует повторный запуск. Проверки ресурсов, refund и regen timer, сетевые фазы и физика не менялись. Отладочные no-op способности не имеют нативных навыков или собственного SkillGain. Новая прокачка защитных действий не добавлена.

## Пассивная защита и постоянная Метка

Резерв вычисляется по уровню shift даже при выбранном telekinesis: на уровнях 0/50/100 стандартный резерв равен 30/25/20. Каждый штатный пересчёт характеристик заново читает уровень; XP Сдвига также вызывает немедленный существующий пересчёт. Видимость Метки, состояния слотов и текущая выбранная способность не являются источником уровня.

SorceryAwakeningService, MarkEitrBonus и данные Метки не менялись. Бонус максимального эйтра не зависит от навыков и не заполняет текущий ресурс. Пробуждение, скрытие Метки, транс, VFX/SFX, стоимость изучения, рецепты и слоты сохранены. Предмет Метки, Focus, AzuEPI, восстановление за XP, новые модификаторы и обмен шкур на XP не добавлялись.

## Команды

Существующий EnableCommands и проверки локального владельца сохраняются. Дополнительные learn/air по-прежнему используют прежнюю серверную авторизацию.

    rus_debug level shift
    rus_debug level telekinesis
    rus_debug progress shift
    rus_debug progress telekinesis
    rus_debug xp shift 1
    rus_debug xp telekinesis 1

progress выводит уровень, нативный accumulator и вычисленный totalProgress; progression по-прежнему выводит JSON персонажа. Старый неоднозначный синтаксис без abilityId отклоняется. Неизвестные/неверно регистрозависимые ID, debug-способности, NaN, Infinity, ноль, отрицательное значение и лишние аргументы отклоняются. RU/EN справка обновлена.

## Автоматическая проверка и ограничения

Реальная Release-сборка на установленных игровых DLL: 0 ошибок. Два прежних MSB3277 относятся к System.Net.Http и System.IO.Compression; подавление не добавлено. SDK находится локально в .tools/dotnet; пути игрового окружения остаются в игнорируемом Build.local.props/окружении.

1671 проверка прошла: весь прежний набор и 92 новых проверки. Новые тесты используют настоящие SkillConfig.UID, Skills.Skill.Raise, нативную кривую и Skills.Save, проверяют независимость уровней/XP, 0/50/100 и комбинации 100/0 и 0/100, debug-парсер, соответствие типов и переводы. Skills.Save вызывается на реальном компоненте без Unity-конструктора, только с заполненным нативным managed-полем, и проверяет два отдельных сохранённых набора type/level/accumulator.

Для игровых путей дополнительно проверяются исходные контракты: привязка контекста, success guard, маршрутизация hold/throw, защита от повторного начисления, фильтр пересчёта резерва и отсутствие зависимости Метки от навыков. Это проверки интеграции кода, не выполнение Player/RPC в Unity.

Настоящий SkillManager.Register и его повторная инициализация, полный Load с Jotunn IsSkillValid hook, меню навыков, смерть, статусы, телепорты и сетевые сеансы требуют Valheim. Игра не запускалась. Консольные тесты не подтверждают эти сценарии.

## Игровая приёмка

Использовать тестового персонажа и одинаковую DLL/переводы на всех участниках. Не удалять старые сохранения. При первом пробуждении оба новых навыка остаются 0; изучение/назначение способностей выполняется существующим способом.

1. SP/listen host: убедиться, что стандартное меню показывает ровно два новых навыка с корректными RU/EN названиями и описаниями; общий навык не зарегистрирован.
2. Через debug XP и стандартную dev-команду игры raiseskill с именем соответствующего навыка установить shift=100, telekinesis=0; проверить обычный/воздушный/атакующий Сдвиг, захват, управление тяжёлым предметом, удержание и бросок. Повторить с shift=0, telekinesis=100. Параметры должны меняться независимо. Не менять JSON ради установки уровней.
3. Снять progress обоих навыков, выполнить успешный и неуспешный Сдвиг: XP только у shift и только после успеха. Проверить недостаток эйтра, закрытую цель, cooldown, отклонённое действие, повторное нажатие и переключение.
4. Захватить и несколько секунд удерживать предмет, отпустить/прервать/бросить: XP только telekinesis, прежний предел за сеанс, throw XP один раз. Повторить при отказе сервера, задержках подтверждения, смене выбранного слота, повторном запросе, уничтожении цели и отключении.
5. Выбрать telekinesis при активной пассивной защите shift: уровни shift 0/50/100 дают резерв 30/25/20 независимо от telekinesis. Повысить shift и проверить немедленный пересчёт; повторить после изменения пищи, смерти и перезагрузки. Активная защита стоит 10/7.5/5; оба защитных действия не получают новый XP.
6. Проверить Метку видимой/скрытой: прежний постоянный бонус, обе способности доступны после пробуждения/изучения/назначения, VFX/SFX сохранены. Повторные пересчёты не заполняют текущий эйтр.
7. Сохранение/logout/login/смена персонажа/рестарт сервера: оба уровня и accumulator независимы и сохраняются; смерть и стандартные модификаторы XP работают нативно.
8. Remote client + dedicated: повторить захват/бросок/XP и защиту, проверить ownership, RPC/ZDO ошибки, отсутствие локального ввода на сервере, disconnect/reconnect и переход между мирами.
9. Повторная инициализация в игровом процессе не создаёт вторые навыки и не вызывает duplicate UID. Проверить загрузку без локального Player и создание/уничтожение его экземпляра.

## Следующий этап

После игровой приёмки — отдельная задача авторизованного обмена материалов изучения на XP конкретной способности в трансе, с отдельно заданными интерфейсом и балансом.
## Файлы этой задачи

Созданы:

- src/Core/SkillIds.cs
- src/Skills/AbilitySkills.cs
- tests/AbilitySkillChecks.cs
- docs/ABILITY_SKILLS.md

Удалён src/Skills/UtilitySorcerySkill.cs.

Изменены исходники:

- src/Core/ModConstants.cs
- src/Skills/SkillService.cs
- src/Plugin.cs
- src/Abilities/AbilityContext.cs
- src/Abilities/AbilityController.cs
- src/Abilities/Shift/ShiftAbility.cs
- src/Abilities/Shift/DefensiveShiftController.cs
- src/Abilities/Shift/DefensiveShiftService.cs
- src/Abilities/Shift/DefensiveShiftHooks.cs
- src/Abilities/Telekinesis/TelekinesisAbility.cs
- src/Abilities/Telekinesis/TelekinesisSession.cs
- src/Abilities/Telekinesis/TelekinesisThrowController.cs
- src/Debugging/DebugAbility.cs
- src/Debugging/DebugSkillCommand.cs
- src/Localization/SorceryLocalizationKeys.cs
- Translations/English/core.json
- Translations/Russian/core.json
- tests/Program.cs
- tests/InternalIdentifierChecks.cs

Обновлена документация: README.md, docs/SPEC.md, docs/DEFENSIVE_SHIFT.md, docs/OFFENSIVE_SHIFT.md, docs/TELEKINESIS_AB.md, docs/PROGRESSION_FOUNDATION.md, docs/NAMING_CONVENTIONS.md, docs/INTERNAL_IDENTIFIER_UNIFICATION.md, docs/IDENTIFIER_AUDIT.md, docs/VALIDATION.md.

Существовавшие до задачи незакоммиченные правки сохранены. Build.local.props, игровые сохранения и конфигурация Test не менялись. Успешная сборка автоматически синхронизирует Unity Assemblies и устанавливает DLL/12 JSON переводов в профиль Test; совпадение SHA-256 проверяется при завершении.


Итоговая проверка установки выполнена: SHA-256 DLL сборки, Unity Assemblies и Test совпал (9203DD224194102C278E169492B2A6FA933CA2D67AEBF883F7034625849216CA). Все 12 JSON переводов совпали с исходниками. Валидатор: English 121 keys, Russian 121 keys, 0 ошибок и 0 предупреждений. git diff --check прошёл со штатными настройками CRLF.

## Иконки навыков

Навыки получают те же спрайты рун, что соответствующие способности в трансе: shift и telekinesis. Plugin использует существующий TranceAssetRegistry.Rune, включая локальные overrides и встроенные SorceryAssets.Textures.ShiftRune/TelekinesisRune. Спрайты назначаются в SkillConfig.Icon до регистрации; новые изображения не создаются. Ресурсы живут до остановки плагина и освобождаются при Shutdown. На headless/dedicated процессах нативные навыки регистрируются без создания UI-текстур.

Изменены src/Skills/AbilitySkills.cs, src/Plugin.cs и этот документ; новых файлов нет. Gameplay, XP и постоянные ID не менялись. Ручная проверка: после следующего запуска открыть стандартное меню навыков и сравнить обе иконки со способностями в трансе.

Цвет рун для стандартного меню навыков запекается однократно в отдельные текстуры: Сдвиг — #A475FF, Телекинез — #55CFFF, из Primary соответствующей способности. Прозрачность сохраняется. Спрайты транса остаются исходными и получают прежнюю UI-тонировку, без двойного окрашивания. Изменены TranceAssetRegistry.cs, Plugin.cs и этот документ; новых файлов нет. Ручная проверка — фиолетовая/голубая руны в окне навыков после следующего запуска.
