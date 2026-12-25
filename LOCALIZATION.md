# Локализация Utility Sorcery

Quick Throw 0.6.2 добавляет `reddequs_modifier_quick_throw_near_miss_description` (RU/EN): placeholder `{0:0.##}` показывает фактический min(NearMissTolerance, NearMissMaxTolerance). Фраза появляется только при включённых Target Assist и Near-Miss. CombatDiagnostics использует технические коды только в журнале; DebugVisuals не содержит текста/HUD.

Текущий стандарт ключей: `reddequs_<category>_<subject>_<purpose>` в lowercase snake_case. Примеры:

- `reddequs_skill_utility_sorcery_name`
- `reddequs_ability_shift_name`
- `reddequs_modifier_air_shift_description`
- `reddequs_item_runic_antler_name`
- `reddequs_creature_runic_bear_description`
- `reddequs_progression_fragment_name`
- `reddequs_ui_mark_restore_warning`

Имя заканчивается на `_name`, описание — на `_description`; сокращение `_desc` не используется. У сообщений и элементов UI последний сегмент описывает их роль: `_help`, `_denied`, `_cost`, `_title`, `_assign` и т. п. Префикс не обозначает язык.

Все токены определены по одному разу в `src/Localization/SorceryLocalizationKeys.cs`, по смысловым группам Skills, Abilities, Modifiers, Items, Creatures, Effects, Equipment, Commands, Messages, Progression и UI. В JSON ключ пишется без `$`; C#-константа уже содержит `$`:

```csharp
SorceryLocalizationKeys.Items.RunicAntlerName
SorceryLocalizationKeys.Modifiers.AirShiftDescription
SorceryLocalizationKeys.UI.TranceTitle
```

Не добавляйте собственные токены в ModConstants, конфиги, классы UI или gameplay. Передавайте константу в AbilityDefinition/ItemConfig/StatusEffect или в `SorceryLocalization.Translate` / `SorceryLocalization.Format`. Имена предметов, способности и переводимые названия не используются как gameplay ID.

## Файлы переводов

Для каждого языка используются шесть UTF-8 JSON-файлов с плоскими строковыми парами. Ключи внутри файла отсортированы; один ключ встречается в языке только один раз.

| Файл | Категории |
|---|---|
| `core.json` | skill, equipment, command, message |
| `abilities.json` | ability, modifier |
| `items.json` | item |
| `creatures.json` | creature |
| `core.json` | progression (alongside the other core categories) |
| `effects.json` | effect (if needed) |
| `ui.json` | ui |

English и Russian содержат одинаковые 125 ключей. Тексты, числовые форматы и аргументы сохранены при унификации. Новые ключи добавляются одновременно в каталог C# и соответствующие файлы обоих языков. Значения переводятся, ключи остаются одинаковыми.

Для нового языка создайте `Translations/{LanguageName}/`, используя точное имя языка Valheim, и скопируйте соответствующие файлы English. Например, `Translations/German/core.json`:

```json
{
  "reddequs_skill_utility_sorcery_description": "Zauberei zur Lösung praktischer Probleme.",
  "reddequs_skill_utility_sorcery_name": "Praktische Zauberei"
}
```

Неполный дополнительный язык допустим: отсутствующие строки берутся из English. Не создавайте вложенные каталоги ниже папки языка и не размещайте ключ в произвольном JSON: Jötunn определяет язык по непосредственному родительскому каталогу, а валидатор проверяет категорию файла.

## Форматирование и загрузка

Импульс добавляет `reddequs_modifier_impulse_name` и `reddequs_modifier_impulse_description` в `abilities.json` обоих языков и каталог `SorceryLocalizationKeys.Modifiers`. Описание подставляет текущие проценты скорости/прямого урона и базовую цену Eitr аргументами `{0}`, `{1}`, `{2}`; мировой множитель расхода применяется при оплате. В текущем каталоге 125 ключей на язык, включая эти два. См. [отчёт Импульса](docs/TELEKINESIS_IMPULSE.md).

Динамическое значение передавайте аргументом в `SorceryLocalization.Format(token, arguments)`. Не собирайте предложение из переведённых фрагментов. Перевод может менять порядок `{0}` и `{1}`, но должен сохранять набор индексов. Литеральные фигурные скобки экранируются как `{{` и `}}`. Для чисел используется CultureInfo.CurrentCulture; язык текста определяется настройкой Valheim.

Загрузка остаётся штатной: один `CustomLocalization` через Jötunn LocalizationManager; поиск `BepInEx/plugins/**/Translations/{Language}/*.json`. Собственного JSON-загрузчика в моде нет. Используются проверенные API установленного Jötunn 2.30.2. Переводы на диске загружаются при запуске игры.

Предметы, навык и статусные эффекты сохраняют токены. Собственный UI использует `TryTranslate`; fallback идёт к English, затем штатной локализации. При отсутствии ключа показывается `[key]` и однократная диагностика. Неверный формат использует английский вариант, затем безопасный маркер.

На OnLocalizationAdded открытый транс перерисовывается с сохранением страницы и состояния, обновляется справка команд мода. Проверка обязательных токенов обходит все группы SorceryLocalizationKeys при обновлении локализации, не в кадре. Подписки снимаются при завершении работы. Язык каждого клиента независим, отдельная сетевая синхронизация переводов не вводится; на dedicated server UI не создаётся.

## Проверки

```powershell
dotnet run --project tools/LocalizationChecks/LocalizationChecks.csproj -- .
./tools/LocalizationChecks/CheckValidator.ps1
./build.ps1 -RunChecks
```

Для локального SDK можно передать `-Dotnet ./.tools/dotnet/dotnet.exe` скрипту CheckValidator.ps1.

Валидатор обнаруживает некорректный JSON/UTF-8, нестроковые/пустые значения, дубликаты, старые префиксы, неверный регистр/категорию ключа, неправильный файл, отсутствующий English, невалидные шаблоны и разные аргументы между языками. Дополнительно проверяются обязательный каталог, единственность токенов, отсутствие литералов токенов вне каталога и соответствие английских ключей каталогу. Пропущенные русские строки остаются предупреждением, чтобы можно было проверять fallback; поставляемый Russian должен быть полным.

Сканирование C# находит собственные литеральные токены; динамическое построение собственных ключей не поддерживается соглашением. Для нового ключа используйте константу, а не конкатенацию строк. Ванильные токены и технические ключи не переименовываются.

CheckValidator.ps1 выполняет 20 изолированных сценариев, включая испорченные данные, старые ключи, нарушения каталога, пропущенный русский перевод и перестановку аргументов. Фикстуры сохраняются в игнорируемой `.tools/localization-validator/`. Новых NuGet-зависимостей нет.

build.ps1 запускает валидатор до сборки; обычный dotnet build только компилирует и копирует переводы. В релиз включайте DLL и весь каталог Translations из одного результата сборки. После унификации надо заменить DLL и переводы вместе: прежние ключи rus_*/us_* удалены без алиасов. Пользовательские переводы на прежних ключах требуют обновления по [таблице переименований](docs/LOCALIZATION_KEY_UNIFICATION.md).

Gameplay prefab ID, skill ID, ability/modifier ID, GUID, RPC, ZDO и сохранения этой задачей не менялись. `rus_debug` — команда, а не ключ локализации.

## Ручная приёмка

1. На English и Russian проверить навык, названия/описания восьми предметов, существ, способности/модификаторы, слот Метки и бонус эйтра, сонливость, подсказки, resource requirements, UI транса и справку команд. Не должно быть необработанных токенов или новых обрезок строк.
2. Сменить язык при открытом трансе и после повторного открытия, проверить сохранение текущей страницы и обновление справки команд.
3. На языке без перевода проверить English fallback. Во временной копии удалить русский ключ/повредить шаблон; убедиться в безопасном fallback и однократной диагностике.
4. Проверить употребление зелий, изучение, экипировку/снятие Метки, повторное использование и перезагрузку персонажа/мира. Сохраняемая прогрессия и выбранная способность должны остаться прежними.
5. На listen server и dedicated server проверить двух клиентов с разными языками, подключение/отключение и отсутствие local player при смене сцены. Все peers должны использовать согласованную DLL с новыми токенами.

Результаты сборки, автоматических тестов, список файлов и соответствие старых/новых ключей находятся в [отчёте унификации](docs/LOCALIZATION_KEY_UNIFICATION.md). Реальная игровая приёмка остаётся следующим этапом.

Возврат использует reddequs_modifier_recall_name/description в abilities.json обоих языков и SorceryLocalizationKeys.Modifiers. Описание получает текущий резерв аргументом {0}. См. [отчёт](docs/TELEKINESIS_RECALL.md).

Quick Throw использует `reddequs_modifier_quick_throw_name/description` в RU/EN abilities.json и общем каталоге токенов. Описание получает текущие HoldThreshold, SearchRadius и EitrCost аргументами `{0}`, `{1}`, `{2}` через AbilityUI. См. [отчёт](docs/TELEKINESIS_QUICK_THROW.md).

В 0.6.1 дополнения `quick_throw_lift/assist/prediction/steering_description` добавляются условно по текущим настройкам. При отключении Target Assist описание не обещает доведение; при отключении всех боевых улучшений остаётся прежнее динамическое описание обычного Quick Throw.
