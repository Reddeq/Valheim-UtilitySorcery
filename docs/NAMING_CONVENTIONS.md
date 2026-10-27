# Соглашения об именовании Utility Sorcery

Единственный источник собственных игровых ID — `src/Core/SorceryPrefabIds.cs`:

- `Items`: предметы инвентаря, например `ReddeqUS_RunicAntler`, `ReddeqUS_SorcerersMark`.
- `Creatures`: существа и варианты, например `ReddeqUS_RunicBearSleeping`.
- `World`: сетевые объекты и именованные локальные шаблоны, например `ReddeqUS_DreamRoom`, `ReddeqUS_SorcerersMarkVisual`.
- `Effects`: StatusEffect, например `ReddeqUS_SE_Dreaming`.

Формат префаба: `ReddeqUS_<DescriptiveName>`. Формат StatusEffect: `ReddeqUS_SE_<EffectName>`.
После префикса — английское описательное имя PascalCase. Допустимы только латинские буквы, цифры и `_`; номер версии в обычный ID не включается. C#-константа описывает сущность: `RunicAntler`, `BlinkRuneHide`, `TelekinesisRuneHide`, `RunicVenison`.

Регистрация, рецепты, проверки предметов, добыча, прогрессия, визуалы и ZDO prefab hash используют эти константы напрямую. Новые строковые копии и промежуточные алиасы в других классах не добавляются. Различные ID должны иметь различные Valheim stable hash. Для нового контента обновлять проверки каталога в `tests/PrefabIdChecks.cs`.

Исходные ванильные prefab ID (`Deer`, `Bjorn`, `Bjorn_sleeping`, `BearCave`, материалы и эффекты) сохраняются. Локальные дочерние GameObject без внешнего ID можно называть по их роли (`Geometry`, `Floor`, `MistCloud`). Локальный шаблон не становится сетевым префабом только из-за префикса.

Prefab ID, C#-имя, отображаемое название, ключ локализации, ресурсный путь, RPC и ключ сохранения — разные пространства имён. Изменение prefab ID не требует переименовывать остальные. Отображаемые имена и описания задаются локализацией; имена PNG/WAV и их embedded resource paths сохраняются.

GUID `reddeq.utilitysorcery`, skill ID `reddeq.utility_sorcery`, команды, слот AzuEPI, ability/modifier ID, RPC, ZDO и ключи сохранений меняются только отдельной задачей с анализом совместимости. Предложения по ним: `IDENTIFIER_AUDIT.md`.

До первого публичного релиза старые тестовые prefab ID заменены напрямую, без алиасов и миграторов. Старые тестовые предметы и миры могут работать некорректно. Сохранения автоматически не удаляются. После публичного релиза изменение persistent ID требует отдельной стратегии миграции.

Ключи локализации используют отдельный стандарт `reddequs_<category>_<subject>_<purpose>` (lowercase snake_case), а не prefab-префикс. Все токены определены в `src/Localization/SorceryLocalizationKeys.cs`. Для имён и описаний применяются `_name` и `_description`; см. [LOCALIZATION.md](../LOCALIZATION.md).
