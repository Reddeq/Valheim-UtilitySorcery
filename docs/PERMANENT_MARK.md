> Текущие правила пробуждения, рецептов и цен: [DREAMS_AWAKENING_PROGRESSION.md](DREAMS_AWAKENING_PROGRESSION.md). Прежние способы через пыль и временные цены ниже относятся к истории реализации.

> Обновление 0.7.0: ресурс US, уровни мощности, бонус навыка и развитие Метки описаны в [переходе на Концентрацию](CONCENTRATION_MIGRATION.md). Прежние значения эйтра и бонусы навыков ниже относятся к предыдущей реализации.

# Постоянная Метка колдуна

## Результат и источник истины

Метка больше не предмет и не экипировка. Единственный признак постоянного владения —
существующее FirstAwakeningCompleted в прогрессии персонажа. Первое успешное
употребление Колдовской пыли сохраняет пробуждение, открывает транс и первый слот,
сохраняет существующие слоты и не изучает Сдвиг. Повторное употребление по-прежнему
отклоняется. DebugMode и административные операции со способностями/слотами не
получили побочного эффекта пробуждения.

SorceryAwakeningService централизует проверку пробуждения, бонус, видимость,
публикацию состояния и безопасный пересчет максимального эйтра. Обычный каст,
длительная сессия Телекинеза, его взаимодействия/попадания/серверная авторизация
и защитные Сдвиги используют пробуждение вместо Focus. Остальные проверки
владельца, изучения/назначения, состояния, цели, ресурсов и cooldown сохранены.
Отдельного сообщения о необходимости Focus больше нет.

## Сохранение и переключатель

MarkVisible — nullable-поле существующей схемы v3. Отсутствующее значение/null
означает true, в том числе при чтении DataContractJsonSerializer, который не
исполняет инициализаторы полей. Пробуждение не дублируется отдельным HasMark.

В центральном разделе транса сохранены иллюстрация и уровень Метки, добавлены
состояние пробуждения, текущий бонус максимального эйтра и локализованный RU/EN
checkbox «Показывать Метку колдуна». Он недоступен непробуждённому персонажу.
Обработчик проходит прежнюю проверку открытого транса и локального владельца;
запись — через SorceryPersistence.Update. Изменение применяется немедленно.

Скрытие не уничтожает существующий экземпляр Метки: отключаются только
рендереры руны/свечения и частицы орбит. Компонент продолжает обновлять положение,
выбранную руну, локальные реакции и фактические состояния пассивных эффектов.
Срок перезарядки остается в механике. При повторном показе яркость шарика сразу
соответствует текущей готовности/перезарядке/нехватке максимального эйтра.
Новая видимая копия руны на время каста не создается.

## Максимальный эйтр

Сохранены существующие ключ и значение конфигурации:
Equipment.SorcerersMarkEitrBonus = 20. Название группы оставлено для сохранения
настроек; предметной экипировки за ним больше нет. Значение по-прежнему серверное.

Порядок одного свежего расчета:
native food/other bonuses -> permanent Mark bonus -> existing passive reservation.
Native GetTotalFoodValue начинается с свежих значений, поэтому повторный пересчет
не накапливает бонус или резерв. SetMaxEitr(maximum, false) ограничивает current
Eitr новым максимумом и не восполняет его. До пробуждения бонус равен нулю;
смерть и видимость не отменяют постоянный бонус.

Сохранен узкий Harmony postfix GetTotalFoodValue с Priority.Last, поскольку у
Valheim нет публичного аддитивного hook для максимального эйтра. Делегаты
GetTotalFoodValue/SetMaxEitr проверены по реальной assembly_valheim.
Явный пересчет откладывается до завершения Player.Load; OnSpawned покрывает
получение локального владения и возрождение.

Пример при 20 эйтра от еды и бонусе Метки 20:

| Навык | До резерва | Резерв | Итоговый max |
| --- | --- | --- | --- |
| 0 | 40 | 30 | 10 |
| 50 | 40 | 25 | 15 |
| 100 | 40 | 20 | 20 |

С одной Меткой без еды max 20 недостаточен для резерва 30/25; на навыке 100
резерв 20 допустим и оставляет max 0. Это прежнее правило пассивной защиты.

## Визуал и независимые эффекты

SorcerersMarkVisualController и SorcerersMarkVisualAssets — переработанные прежние
визуальные компоненты. Сохранены шаблон World.SorcerersMarkVisual, текстуры,
материал, прозрачность, размеры, конфигурация, кость Spine2, компенсация масштаба,
ориентация, bob и реакции на выбор, каст, удержание, бросок и ошибки.

Предпросмотр выбора персонажа читает только прогрессию конкретного
FejdStartup.GetPreviewPlayer, без ZDO и без предоставления игровой авторизации.
При пересоздании модели старая руна деактивируется до отложенного Destroy.
В headless/dedicated режиме графические контроллеры не добавляются.

VFX/SFX способностей живут в прежних независимых системах. ShiftEffectsSystem
проигрывает телепортационные эффекты/звук независимо от поверхности руны.
TelekinesisVFXController больше не завершает поток при отсутствии визуального
Focus: он хранит Player и использует позицию руны, когда доступна, либо
Player.GetCenterPoint. Подсветка, поток, шлейф броска, звуки захвата/удержания/
броска/ошибок/выбора не проверяют MarkVisible. Звук ошибки сохраняется и тогда,
когда красная вспышка скрытой руны не видна.

## Мультиплеер и авторизация

В ZDO персонажа владелец публикует только изменившиеся значения:
- SorcerersMark.Awakened — существующее пробуждение из его прогрессии;
- SorcerersMark.Visible — индивидуальное отображение;
- прежний SorcerersMark.SelectedVisual — выбранная визуальная руна.

Все новые ключи централизованы в SorceryZdoKeys. Удаленное представление только
читает состояние. Отсутствующее Awakened означает false; отсутствующее Visible
означает true, но только после подтвержденного Awakened. Код не принимает RPC,
который позволял бы объявить другого персонажа пробуждённым.

Серверная проверка Телекинеза сохраняет сопоставление sender, peer, character ZDO,
playerID и владельца; проверяется Awakened, а не Visible. Доверительная модель
остается нативной: прогрессия хранится у владельца персонажа. Серверного переноса
всей прогрессии/проверки сохранений эта задача не добавляет.

Движение руны и орбит не отправляется по сети. Удаленное отображение обновляется
при обычной доставке ZDO плюс существующий опрос раз в 0,2 секунды.

## Удаленные системы и зависимости

Удалены предметная регистрация Метки, ее инвентарная иконка, выдача/восстановление
предмета, оплата восстановления опытом, история claims, реестр/статы/слот Focus,
инвентарное восстановление и все перехваты экипировки/unequip/death-drop/tooltip.
Удалены AzuEpiBridge, константы слота/GUID и soft dependency AzuEPI.
BepInEx 5.4.23.5, Jotunn 2.30.2 и поставляемая с BepInEx Harmony сохранены;
новых сторонних зависимостей нет.

Items.SorcerersMark удален, World.SorcerersMarkVisual сохранен.
Нет регистрации ItemDrop/ObjectDB/рецепта/инвентарной иконки Метки.
Существующий icon.png остается только иконкой дистрибутива мода.
Старые тестовые сохранения не мигрируют предмет в постоянное владение.
Миры, персонажи, конфигурация профиля и бинарники зависимостей не очищались.

## Проверки и установка

Release собран с реальными установленными Valheim/BepInEx/Jotunn, без заглушек.
Проверены GetTotalFoodValue, SetMaxEitr, Load, OnSpawned, Humanoid.Start,
GetCenterPoint и Toggle по установленным сборкам.

Все **1574** автоматические проверки прошли. Включены сохранение видимости,
отсутствующее поле, отдельные персонажи, повторное пробуждение, debug без
пробуждения, скрытие без потери бонуса/назначений/cooldown, резерв на навыках
0/50/100 и отсутствие предметного/слотового кода и AzuEPI dependency в сборке.
Удалены тесты предметных claims, инвентарного восстановления и стоимости
повторного получения. Native XP остается в системе навыков.

Локализация: English/Russian по **119 ключей**, 0 ошибок, 0 предупреждений.
Сборка: **0 ошибок**, два прежних MSB3277
(System.Net.Http и System.IO.Compression), без подавления.

DeployToTestProfile автоматически установил DLL и 12 актуальных JSON переводов.
Хэши DLL и всех переводов в Test-профиле сверены с результатом сборки.
Конфигурация, сохранения и зависимости профиля сохранены.

Valheim не запускался и не перезапускался. Автоматические проверки не подтверждают
внешний вид, исполнение Harmony/native Unity lifecycle и реальную сетевую приемку.

## Ручная приемка — следующий этап

1. Новый персонаж без пробуждения: нет руны/бонуса/обычного каста. DebugMode
   открывает транс по прежним правилам, но сам не создает постоянную Метку.
2. Первое успешное использование Колдовской пыли: транс и первый слот, постоянная руна,
   +20 max Eitr, без автоматического изучения Shift. Повторное использование пыли отклоняется.
3. Изучить/назначить способности: использовать без предмета/слота экипировки.
   Нехватка эйтра, cooldown, неверная цель, запрещенный ввод и состояние по-прежнему
   отклоняют каст.
4. Скрыть/показать Метку в открытом трансе: мгновенно исчезают/появляются руна,
   glow и орбиты. Нет видимых копий, слота или предмета. Бонус не меняется.
5. При скрытой Метке проверить обычный/воздушный/активный/пассивный/атакующий
   Shift, VFX/SFX Телекинеза, подсветку, поток, захват, удержание, бросок,
   звуки ошибок и выбора. Защитный пассив продолжает предотвращать урон.
6. Спрятать готовый пассив, вызвать защиту, показать на cooldown: сразу тусклая
   орбита. Повторить с нехваткой и восстановлением max Eitr, со сменой выбранной
   способности и на навыках 0/50/100.
7. Несколько пересчетов еды/конфига/навыка: нет накопления бонуса/резерва и
   пополнения current Eitr. Проверить уменьшение max и корректный clamp.
8. Смерть/возрождение, смена брони, logout/login, смена персонажа и предпросмотр:
   сохранены пробуждение и видимость, нет дубликатов или чужого состояния.
9. Host + удаленный клиент + dedicated server: чужие видимые/скрытые Метки,
   первое пробуждение в сессии, позднее подключение, смена видимости и
   выгрузка персонажей. В headless процессе нет графических компонентов.
10. Проверить без установленного AzuEPI, отсутствие регистрации предмета,
    отсутствие ошибок очистки и нормальную работу существующих слотов/модификаторов.

Рекомендуемый следующий этап — игровой прогон этой матрицы. Новые уровни Метки
и новые игровые бонусы в этой задаче не реализованы. Отступлений от текущего
задания нет; старые требования SPEC об оборудовании явно заменены постоянной
Меткой, а исторические отчеты помечены как неактуальные.

## Файлы

Созданы (включая новые имена двух переработанных визуальных компонентов):

- `docs/PERMANENT_MARK.md`
- `src/Equipment/SorcerersMarkVisualAssets.cs`
- `src/Equipment/SorcerersMarkVisualController.cs`
- `src/Progression/SorceryAwakeningService.cs`
- `src/Progression/SorceryPlayerHooks.cs`
- `tests/PermanentMarkChecks.cs`

Удалены (визуальные Assets/Controller перенесены в новые имена, а не убраны):

- `docs/AZUEPI_INTEGRATION.md`
- `docs/FOCUS_VISUAL.md`
- `docs/MARK_ACQUISITION_UI.md`
- `src/Equipment/AzuEpiBridge.cs`
- `src/Equipment/FocusInventoryRecovery.cs`
- `src/Equipment/InventoryRecoveryLayout.cs`
- `src/Equipment/SorceryEquipmentHooks.cs`
- `src/Equipment/SorceryEquipmentService.cs`
- `src/Equipment/SorceryFocusRegistry.cs`
- `src/Equipment/SorceryFocusSlot.cs`
- `src/Equipment/SorceryFocusStats.cs`
- `src/Equipment/SorceryFocusVisualAssets.cs`
- `src/Equipment/SorceryFocusVisualController.cs`
- `src/Equipment/SorceryFocusVisualDefinition.cs`
- `src/Items/SorcerersMark.cs`
- `src/Items/SorcerersMarkIcon.cs`
- `src/Items/SorcerersMarkIconPixels.cs`
- `src/Items/SorceryMarkService.cs`
- `src/Progression/SorceryMarkClaims.cs`
- `tests/InventoryRecoveryChecks.cs`
- `tests/MarkClaimChecks.cs`

Изменены:

- `README.md`
- `Translations/English/core.json`
- `Translations/English/items.json`
- `Translations/English/ui.json`
- `Translations/Russian/core.json`
- `Translations/Russian/items.json`
- `Translations/Russian/ui.json`
- `docs/CONFIG_HOT_RELOAD.md`
- `docs/DYNAMIC_MARK_RUNES.md`
- `docs/INTERNAL_IDENTIFIER_UNIFICATION.md`
- `docs/LOCALIZATION_KEY_UNIFICATION.md`
- `docs/MARK_ABILITY_REACTION.md`
- `docs/MILESTONES_7_9.md`
- `docs/MILESTONE_10_MULTIPLAYER.md`
- `docs/NAMING_CONVENTIONS.md`
- `docs/PASSIVE_INDICATORS.md`
- `docs/PREFAB_ID_UNIFICATION.md`
- `docs/PROGRESSION_FOUNDATION.md`
- `docs/PROGRESSION_PROTOTYPE.md`
- `docs/SHIFT_RENAME.md`
- `docs/SORCERY_VFX_SFX.md`
- `docs/SPEC.md`
- `src/Abilities/AbilityController.cs`
- `src/Abilities/AbilityResult.cs`
- `src/Abilities/Shift/DefensiveShiftController.cs`
- `src/Abilities/Shift/DefensiveShiftService.cs`
- `src/Abilities/Telekinesis/TelekinesisImpactHandler.cs`
- `src/Abilities/Telekinesis/TelekinesisNetworkManager.cs`
- `src/Abilities/Telekinesis/TelekinesisServer.cs`
- `src/Core/ModConfig.cs`
- `src/Core/ModConstants.cs`
- `src/Core/SorceryPrefabIds.cs`
- `src/Core/SorceryZdoKeys.cs`
- `src/Effects/AbilityVFXController.cs`
- `src/Effects/ShiftEffectsSystem.cs`
- `src/Effects/TelekinesisVFXController.cs`
- `src/Equipment/PassiveEffectIndicator.cs`
- `src/Equipment/PassiveEffectOrbitController.cs`
- `src/Equipment/SorcerersMarkVisual.cs`
- `src/Input/SorceryInput.cs`
- `src/Localization/SorceryLocalizationKeys.cs`
- `src/Plugin.cs`
- `src/Progression/PlayerSorceryData.cs`
- `src/Progression/SorceryDataCodec.cs`
- `src/Progression/SorceryPersistence.cs`
- `src/Progression/SorceryProgression.cs`
- `src/Skills/SkillProgressMath.cs`
- `src/Skills/SkillService.cs`
- `src/UI/SorceryUI.cs`
- `src/UI/Trance/TranceInfoPanelView.cs`
- `tests/FrameworkChecks.csproj`
- `tests/PrefabIdChecks.cs`
- `tests/Program.cs`
- `tests/ProgressionFoundationChecks.cs`
