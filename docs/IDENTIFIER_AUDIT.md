# Аудит остальных идентификаторов

Последующее обновление: ключи локализации отдельно унифицированы в `reddequs_*`; прежние примеры ниже описывают состояние на момент этого отчёта. Актуальные правила — [LOCALIZATION.md](../LOCALIZATION.md), таблица — [отчёт унификации локализации](LOCALIZATION_KEY_UNIFICATION.md).

Аудит после унификации prefab ID, 27.10.2026. Перечисленные ниже значения **не изменены**. Предложения — материал для отдельной задачи, а не утверждённая схема миграции. Префикс `ReddeqUS_` здесь автоматически не применяется.

| Текущий идентификатор | Назначение | Предлагаемое соглашение | Нужно ли переименовывать | Риски и компоненты |
|---|---|---|---|---|
| `reddeq.utilitysorcery` | BepInEx GUID | Сохранить навсегда | Нет | Зависимости, конфиг, Harmony, отладочные RPC |
| `reddeq.utility_sorcery` | Jötunn skill ID | Сохранить навсегда | Нет | От строки зависит числовой skill ID и сохранённый опыт |
| `sorcery`, `rus_debug` | Консольные команды | Сохранить текущие имена; документировать отдельно | Нет | Пользовательские команды и инструкции |
| `SorcerersMark` | Зарегистрированный слот AzuEPI | Сохранить интеграционный ключ | Нет | Сторонняя интеграция и восстановление экипировки |
| `blink`, `Telekinesis` | ID способностей | Для будущих ID — lowercase/snake_case; существующий `Telekinesis` рассмотреть отдельно | Не обязательно; разный регистр зафиксирован | Registry использует ordinal comparison; JSON, слоты, UI, эффекты и сеть зависят от точного значения. В тестовых данных также встречается `telekinesis`: проверить намеренность отдельно |
| `allowAirBlink`, `activeDefensiveShift`, `passiveDefensiveShift`, `offensiveShift` | Модификаторы/параметры | Сохранить lowerCamelCase | Нет | JSON прогрессии, resource requirements, конфиг, UI и параметры способностей |
| `$rus_*`, `$us_*` | Локализация | Новые JSON-ключи `us_<subject>_<property>`, обращения с `$`; старые оставить | Косметически, низкий приоритет | EN/RU, SorceryText, Core/Progression/Dream IDs, Trance UI; обязательна проверка обеих локалей |
| `$rus_dream_potion_desc`, `$rus_dream_drowsy`, `$us_telekinesis_name`, `$rus_blink` | Разные суффиксы локализации | В новых ключах `_name`/`_description`; старые отдельно | Не требуется для работоспособности | Описания/подсказки/информационная панель; нельзя менять только один язык |
| `RUS_BlinkEffects_v1`, `RUS_BlinkSound` | Эффекты и старый принимаемый путь Blink audio | Для новых RPC рассмотреть `<pluginGuid>.<feature>.<action>.vN`; прежние сохранить | Только отдельное изменение протокола | ZNetView RPC; отправители/получатели и клиенты разных версий; legacy BlinkSound поддерживается намеренно |
| `US_RunicDeer_AttackBegin`, `US_RunicDeer_Blink`, `US_RunicDeer_DebugCommand`, `US_RunicDeer_DebugReply` | RPC оленя и его debug-команд | Та же схема новых RPC | Низкий приоритет | Это сетевые ключи, а не оставшиеся старые prefab ID; меняются согласованно на всех peers |
| `US_BearRingState`, `US_BearRingAck`, `US_BearDebug`, `US_BearDebugReply` | RPC каменного кольца/отладки медведя | Та же схема новых RPC | Низкий приоритет | Подтверждение телеграфа, урон и debug-команды; смешанные версии |
| `RUS_DreamRequest_v1`, `RUS_DreamReply_v1` | RPC сновидений | Та же схема новых RPC | Низкий приоритет | Вход, выход, ответы сервера, сетевые пакеты |
| `reddeq.us.telekinesis.request.v1`, `reddeq.us.telekinesis.reply.v1`, `reddeq.us.telekinesis.commit.v1` | RPC телекинеза | Использовать полный plugin GUID для новых RPC | Не обязательно | Authority, ownership transfer, lease; версии протокола |
| `reddeq.utilitysorcery.progression.debug.request`, `reddeq.utilitysorcery.progression.debug.reply` | RPC отладки прогрессии | Новым протоколам добавлять `.vN` | Не сейчас | Уже строятся из GUID; авторизация отладки |
| `reddeq.utility_sorcery.defensive_shift_fx` | RPC Defensive Shift | Унифицировать только при следующей версии протокола | Не сейчас | Отличается корень `utility_sorcery`; локальные/удалённые VFX |
| `reddeq.utilitysorcery.selected_visual`, `reddeq.utilitysorcery.focus_visual` | Реплицируемое состояние визуалов | Новые ZDO keys: `<pluginGuid>.<feature>.<field>` | Нет | Ключи сохранены; значения focus prefab автоматически используют новый ID |
| `reddeq.utility_sorcery.passive_shift_indicator`, `reddeq.utility_sorcery.defensive_shift_ready`, `reddeq.utility_sorcery.defensive_shift_immunity_until` | Индикатор/кулдаун/иммунитет | Та же схема новых ZDO keys | Только с отдельным анализом | ZDO stable hash, серверное время, UI, состояние между владельцами |
| `us.runic_deer.debug_spawn` | Метка debug-оленя | Та же схема новых ZDO keys | Нет необходимости сейчас | Debug cleanup должен находить существующие объекты |
| `us.runic_bear.roll.v1`, `us.runic_bear.debug`, `us.runic_bear.ring.v1`, `us.runic_bear.ready`, `us.runic_bear.ring.serial` | Выбор замены медведя, debug, кольцо и кулдаун | Та же схема новых ZDO keys, версии только у схем данных | Не автоматически | Повторный бросок спавна, состояния боевой атаки и удаления debug-существ |
| `rus_dream_slot`, `rus_dream_size`, `rus_dream_session`, `rus_dream_owner` | ZDO комнаты | Та же схема новых ZDO keys | Низкий приоритет | DreamInstanceManager, builder, server, восстановление комнат |
| `reddeq.utilitysorcery.progression`, `reddeq.utilitysorcery.dream.v1` | Данные персонажа | Корень GUID + назначение; версия структуры явная | Нет | JSON, Player custom data, persistence hooks; сохранённая прогрессия не дублируется |
| `AntlerName`, `FoodName`, `RuneHideStation`, `DreamIds.Data`, `RunicBearIds.State` | Общие C#-имена в локальном контексте | Для нового кода — `RunicAntlerName`, `RunicVenisonName`, `BlinkRuneHideStation`, `PlayerDataKey`, `RingStateKey` | Опциональный локальный cleanup | Чисто C# rename обычно безопасен; строковые config/save keys при этом не менять |
| `ModConstants`, `EarlyProgressionIds`, `RunicBearIds`, `DreamIds` | Смешанные категории констант | Prefab ID уже выделены; остальное группировать только при реальной необходимости | Большой рефакторинг не нужен | Избежать новых слоёв и несвязанных перемещений; vanilla IDs остаются отдельно |
| `telekinezis.png`, `telekinezis_*.wav`, `sorcerersmark_T1.png`, `shift.png`, `runic_antler.png` | Файлы и embedded resources | Для новых ассетов английский snake_case; ресурсный путь отражает файл | Старые пути переименовывать необязательно | csproj LogicalName, runtime load, промпты/генераторы, Unity meta/GUID, материалы |
| `ability_error`, `ability_switch`, `telekinesis_grab`, `telekinezis_loop`, `runic_bear_cast_start` | Внутренние audio registry IDs | Новые имена — английский snake_case с единым написанием `telekinesis` | Только опциональная правка `telekinezis_loop` | Audio registration/lookup; не путать registry ID с WAV-путём |
| `assets`, `Translations/English`, `Translations/Russian`, `src/UI/Trance` | Каталоги | Сохранить существующее разделение ассетов, локализации и C# | Нет | Build globs, загрузка переводов и Unity workflow |

Системные кости персонажа, `attach_bed`, ванильный `pu_id`, API-поля/методы, имена ванильных ресурсов и GUID сторонних модов не являются кандидатами на переименование.

Рекомендуемый следующий этап: выполнить игровую приёмку новых prefab ID, затем отдельной задачей согласовать регистр ability ID `Telekinesis` и единый стандарт **новых** RPC/ZDO/localization keys. Массовая миграция старых ключей ради косметики сейчас не нужна.
