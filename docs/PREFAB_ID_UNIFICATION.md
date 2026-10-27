# Унификация игровых идентификаторов перед релизом

Исторический отчёт этапа. Текущие внутренние ID и имена конфигурации см. в [итоговой унификации](INTERNAL_IDENTIFIER_UNIFICATION.md) и [соглашениях](NAMING_CONVENTIONS.md). Старые значения ниже не являются действующими алиасами.

Последующее обновление: ключи локализации отдельно унифицированы в `reddequs_*`; прежние примеры ниже описывают состояние на момент этого отчёта. Актуальные правила — [LOCALIZATION.md](../LOCALIZATION.md), таблица — [отчёт унификации локализации](LOCALIZATION_KEY_UNIFICATION.md).

Выполнено 27.10.2026. Все 15 собственных игровых ID собраны в `src/Core/SorceryPrefabIds.cs`. Строки определены по одному разу; старых регистраций и промежуточных алиасов нет. Уточнение пользователя учтено: **RunicAntler**, а не EnchantedAntler. Отображаемые названия предметов, переводы, рецепты, баланс и способы получения не менялись.

## Полная таблица

| Старый ID | Новый ID | Категория |
|---|---|---|
| `US_EnchantedAntler` | `ReddeqUS_RunicAntler` | Items.RunicAntler |
| `US_ShiftRuneHide` | `ReddeqUS_ShiftRuneHide` | Items.ShiftRuneHide |
| `US_RunicClaw` | `ReddeqUS_RunicClaw` | Items.RunicClaw |
| `US_TelekinesisRuneHide` | `ReddeqUS_TelekinesisRuneHide` | Items.TelekinesisRuneHide |
| `US_RunicVenison` | `ReddeqUS_RunicVenison` | Items.RunicVenison |
| `Reddeq_SorcerersPotion` | `ReddeqUS_SorcerersPotion` | Items.SorcerersPotion |
| `SorceryDreamPotion` | `ReddeqUS_DreamPotion` | Items.DreamPotion |
| `Reddeq_SorcerersMark` | `ReddeqUS_SorcerersMark` | Items.SorcerersMark |
| `US_RunicDeer` | `ReddeqUS_RunicDeer` | Creatures.RunicDeer |
| `US_RunicBear` | `ReddeqUS_RunicBear` | Creatures.RunicBear |
| `US_RunicBear_sleeping` | `ReddeqUS_RunicBearSleeping` | Creatures.RunicBearSleeping |
| `US_RunicBearStone` | `ReddeqUS_RunicBearStone` | World.RunicBearStone, локальный шаблон |
| `RUS_DreamRoom_v1` | `ReddeqUS_DreamRoom` | World.DreamRoom, сетевой префаб |
| `Reddeq_SorcerersMark_Visual` | `ReddeqUS_SorcerersMarkVisual` | World.SorcerersMarkVisual, локальный шаблон |
| `SE_SorceryDreaming` | `ReddeqUS_SE_Dreaming` | Effects.Dreaming, StatusEffect |

## Решения и регистрации

Новый каталог имеет группы Items, Creatures, Effects и World. Из ModConstants, EarlyProgressionIds, RunicBearIds и DreamIds удалены определения собственных prefab/status ID. Остальные константы этих классов сохранены. Потребители обращаются прямо к каталогу.

Обновлены:

- Пять CustomItem в EarlyProgressionItems: рог, коготь, две шкуры, оленина; их кастомные ингредиенты, иконки и визуалы.
- CustomItem Зелья колдуна, Сонного зелья и Метки колдуна; проверки употребления/пробуждения и регистрации Sorcery Focus.
- CustomCreature оленя и двух медведей. SpawnConfig оленя и получение префабов добычи используют новые ID. Замена медведя продолжает выбирать тот же объект SleepingCreature; исходный Bjorn_sleeping и BearCave сохранены.
- CustomPrefab сетевой комнаты: CreateEmptyPrefab, проверка регистрации, поиск комнат, создание ZDO и SetPrefab/GetPrefab/stable hash.
- CustomStatusEffect сонливости: effect.name, проверки/поиск/удаление эффекта, включая Bed.Interact.
- Именованные локальные шаблоны камня и визуала Метки. Они не регистрируются как сетевые объекты.
- Ресурсные требования изучения способностей/модификаторов, расход зелий, получение Метки и метаданные визуала в composition root.

Дополнительных собственных зарегистрированных prefab ID при просмотре всех регистраций не найдено. Системы отладочного создания/удаления существ работают через зарегистрированные Creature/Prefab и компоненты; отдельных старых строковых ID там не оказалось. Механика атак, спавна, дропа и восстановления экипировки не переписывалась.

Сохранённые ключи ZDO/persistence не менялись. Значения, хранящие prefab ID (например focus_visual), получают новое имя из реестра. Смешанные версии мода на peers не проверялись; игровые тесты должны использовать одинаковую сборку на всех участниках.

## Файлы

Созданы:

- `src/Core/SorceryPrefabIds.cs`
- `tests/PrefabIdChecks.cs`
- `docs/NAMING_CONVENTIONS.md`
- `docs/IDENTIFIER_AUDIT.md`
- `docs/PREFAB_ID_UNIFICATION.md`

Изменены в рамках этой задачи:

- `src/Core/ModConstants.cs`
- `src/Creatures/RunicBearConfig.cs`
- `src/Creatures/RunicBearContent.cs`
- `src/Creatures/RunicDeerContent.cs`
- `src/Dreams/DreamDungeonBuilder.cs`
- `src/Dreams/DreamIds.cs`
- `src/Dreams/DreamInstanceManager.cs`
- `src/Dreams/DreamManager.cs`
- `src/Dreams/DreamPotion.cs`
- `src/Equipment/SorceryFocusVisualAssets.cs`
- `src/Items/EarlyProgressionItemIcons.cs`
- `src/Items/EarlyProgressionItems.cs`
- `src/Items/EarlyProgressionItemVisuals.cs`
- `src/Items/SorcerersMark.cs`
- `src/Items/SorcerersPotion.cs`
- `src/Items/SorceryMarkService.cs`
- `src/Plugin.cs`
- `src/Progression/EarlyProgressionConfig.cs`
- `src/Progression/ResourceProgressionService.cs`
- `tests/Program.cs`
- `README.md`
- `docs/AZUEPI_INTEGRATION.md`
- `docs/DREAM_SYSTEM_MVP.md`
- `docs/FOCUS_VISUAL.md`
- `docs/ITEM_ICONS.md`
- `docs/MILESTONE_10_MULTIPLAYER.md`
- `docs/MILESTONES_7_9.md`
- `docs/RUNIC_BEAR_TELEKINESIS.md`
- `docs/RUNIC_DEER_EARLY_PROGRESSION.md`
- `docs/SPEC.md`

Предшествующие пользовательские изменения сохранены. csproj, переводы и баланс этой задачей не менялись. Временные скрипты/логи проверки находятся в игнорируемой `.tools/` и не входят в исходники релиза.

## Проверки

- Исходная Release-сборка до изменений: успешно, 0 ошибок, 2 предупреждения.
- Полная Release-пересборка (`dotnet build ... -c Release -t:Rebuild`): успешно, 0 ошибок, те же 2 MSB3277 о версиях System.Net.Http и System.IO.Compression. Новых C# предупреждений нет, предупреждения не подавлялись.
- Использованы локальный .NET SDK 8.0.425 и реальные установленные Valheim/Unity/BepInEx/Jötunn assemblies, без заглушек.
- `tests/FrameworkChecks.csproj`: **1522 проверки успешно**, включая существующие проверки. Новые проверки подтверждают состав каталога, восемь предметов, формат и уникальность ID, отсутствие коллизий Valheim stable hash между этими 15 ID, единый источник строковых значений и отсутствие старых prefab/status литералов во всех `src/**/*.cs`.
- Дополнительная статическая проверка исходников: каждый из восьми предметов имеет ровно один вызов регистрации; три ссылки на собственные ингредиенты в рецептах разрешаются в RunicClaw/RunicAntler. Ванильные ингредиенты сохранены.
- `tools/LocalizationChecks`: English 130 ключей, Russian 130 ключей; 0 ошибок, 0 предупреждений.
- `git diff --check`: ошибок форматирования нет. Git сообщает о существующей политике преобразования LF/CRLF.
- Исходники сверены со снимком рабочего дерева перед правками: изменения C# ограничены переносом ID, заменой ссылок и необходимыми using/диагностической строкой.
- Реальные игровые тесты **не проводились**: подключённого инструментария Valheim нет. Сборка и статические проверки не подтверждают успешную runtime-регистрацию, игровой крафт или сетевую репликацию.

## Оставшиеся старые имена

В активном коде мода старых prefab/status ID нет. Старые значения присутствуют в таблице выше и списке запрещённых литералов теста как контроль регрессий. Имена с US_/RUS_ в RPC намеренно сохранены: US_RunicDeer_AttackBegin, US_RunicDeer_Shift, US_RunicDeer_DebugCommand, US_RunicDeer_DebugReply; US_BearRingState, US_BearRingAck, US_BearDebug, US_BearDebugReply; RUS_ShiftEffects_v1, RUS_ShiftSound; RUS_DreamRequest_v1, RUS_DreamReply_v1.

`us_enchanted_antler` и соответствующий description token остаются ключами локализации. Имена файлов, ресурсные пути, ability/modifier ID, ключи сохранений/ZDO, интеграционные ID и ванильные имена не относятся к prefab namespace. Подробные предложения, необходимость изменений и риски перечислены в [аудите](IDENTIFIER_AUDIT.md).

## Ручная приёмка в Valheim

Использовать новый тестовый мир/персонажа и одинаковую сборку клиента/сервера. Старые тестовые сохранения не удалять.

1. Проверить отсутствие registration errors в логе. Создать все восемь предметов командами из README; проверить отображение названий/описаний на EN и RU, иконки и отсутствие дублей/старых регистраций в ItemManager/ObjectDB/ZNetScene.
2. Создать Shift Rune Hide из DeerHide + RunicAntler и Telekinesis Rune Hide из BjornHide + RunicClaw. Проверить станцию/количество/расход. Создать оленину из CookedDeerMeat + RunicAntler. Проверить зелье колдуна на котле с прежними ингредиентами и первое/повторное употребление.
3. Проверить изучение Shift, Air Shift, Defensive/Offensive Shift и Telekinesis: нужные шкуры отображаются в Trance UI, расходуются ровно по прежним правилам; отсутствие ресурсов корректно блокирует действие.
4. Экипировать Метку вместе с Utility, проверить визуал и +20 max Eitr при стандартном конфиге без пополнения current Eitr. Снять Метку: current Eitr ограничен новым максимумом, выбранная способность сохранена. Повторить с AzuEPI/без него, перелогиниться и перезагрузить персонажа; проверить восстановление реального предмета.
5. `spawn ReddeqUS_RunicDeer 1`, `spawn ReddeqUS_RunicBear 1`, `spawn ReddeqUS_RunicBearSleeping 1`: проверить поведение, атаки, анимации, эффекты, прежний ванильный дроп и дополнительный рог/коготь. Проверить debug spawn/cleanup. В естественном мире — олень в Чёрном лесу, замена только соответствующего спящего медведя в BearCave; обычные Deer/Bjorn не меняются.
6. Создать/употребить DreamPotion, проверить эффект ReddeqUS_SE_Dreaming, кровать, вход/выход, подготовку комнаты, сохранение и повторный вход после перезапуска. Проверить обнаружение комнат по новому prefab stable hash без дублей.
7. Повторить основные действия на listen server, удалённом клиенте и dedicated server с двумя клиентами: предметы/дроп/существа/комнаты видны одинаково, атаки/визуалы и authority не расходятся. На headless сервере не требуется local player.
8. Проверить загрузочные экраны, выход из мира, создание нового персонажа, повторные регистрации/действия и отсутствие ошибок от уничтоженных Player/визуальных объектов.

## Совместимость и следующий этап

По заданию миграторы, алиасы и старые дубли не добавлены. **Старые тестовые персонажи и миры с прежними предметами/существами/комнатами могут работать некорректно после переименования.** Сохранения и миры не удалялись.

Отклонений от задания нет; RunicAntler отражает последующее уточнение пользователя. Следующий рекомендуемый этап — игровая приёмка этого списка, затем отдельное согласование регистра ability ID и правил новых RPC/ZDO/localization keys. Новые игровые механики не добавлялись.
