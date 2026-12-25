> Навыки теперь объявлены в src/Core/SkillIds.cs: reddeq.utilitysorcery.skill.shift и reddeq.utilitysorcery.skill.telekinesis. Каждая самостоятельная способность получает отдельный нативный навык через AbilitySkills. Старый общий SkillId не регистрируется; см. ABILITY_SKILLS.md.

# Соглашения об именовании Utility Sorcery

Стандарт перед первым публичным релизом:

| Категория | Формат | Пример |
|---|---|---|
| Prefab ID | `ReddeqUS_PascalCase` | `ReddeqUS_RunicAntler` |
| StatusEffect ID | `ReddeqUS_SE_PascalCase` | `ReddeqUS_SE_OffensiveShift` |
| Ability ID | `lowercase_snake_case` | `telekinesis` |
| Modifier ID | `lowerCamelCase` | `airShift` |
| RPC | `reddeq.utilitysorcery.rpc.<feature>.<action>.v<N>` | `reddeq.utilitysorcery.rpc.shift.effects.v1` |
| ZDO | `reddeq.utilitysorcery.zdo.<feature>.<field>` | `reddeq.utilitysorcery.zdo.runic_bear.cooldown` |
| Player custom data | `reddeq.utilitysorcery.save.<domain>` | `reddeq.utilitysorcery.save.progression` |
| Skill ID | `reddeq.utilitysorcery.skill.<skill>` | `reddeq.utilitysorcery.skill.shift` |
| Localization | `reddequs_<category>_<subject>_<purpose>` | `reddequs_item_runic_antler_name` |
| Config section / entry | `PascalCase` без пробелов | `[RunicDeer] SpawnChance` |
| Audio registry ID | `lowercase_snake_case` | `telekinesis_loop` |
| Asset filename | `lowercase_snake_case.ext` | `active_defensive_shift.png` |

У RPC версия обозначает схему сообщения: N — положительное целое число без ведущих нулей (v1, v2, v3 и далее); при несовместимом изменении менять её осознанно. Версии запроса и ответа могут отличаться. Для простых ZDO-полей версия не нужна; бинарное состояние каменного кольца — `ring_state.v1`. Версии Player JSON хранятся внутри документов: прогрессия v6; ключ сохранения не содержит версию.

## Авторитетные определения

- `src/Core/SorceryPrefabIds.cs`: Items, Creatures, Effects, World. Уже унифицированные значения не менялись.
- `src/Localization/SorceryLocalizationKeys.cs`: все токены локализации. Значения ключей не менялись; правила EN/RU и распределение JSON — в LOCALIZATION.md.
- `src/Core/AbilityIds.cs`: AbilityIds и ModifierIds. DebugSuccess/DebugRejected включаются только через debug-конфиг.
- `src/Core/SorceryRpcIds.cs`: группы Shift, DefensiveShift, RunicDeer, RunicBear, Telekinesis, ProgressionDebug.
- `src/Core/SorceryZdoKeys.cs`: тематические ZDO-группы и SorcerySaveKeys.
- `src/Core/SorceryConfigSections.cs`: секции конфигурации; имена параметров задаются соответствующими config-классами. Bind, hot reload и тесты должны ссылаться на те же определения.
- `src/Core/SorceryAssets.cs`: SorceryAudioIds и SorceryAssets.Audio/Textures/Modifiers. Runtime resource name и audio registry ID — разные сущности.
- src/Core/SkillIds.cs содержит постоянные ID отдельных навыков. ModConstants содержит общие идентификаторы плагина, ввода и ванильных источников.

Регистрации, отправка, отписка, Get/Set и stable hash используют константы. Не дублировать протокольные/сохраняемые строки в потребителях. Не использовать один ключ для разных сообщений в одном пространстве регистрации. Уникальность имён и Valheim stable hash проверяется автоматически.

`airShift` — изучаемый ID; `enabled` в записи параметра — его состояние. Отдельное раннее булево поле JSON называется `abilities.shift.airShiftEnabled`. Оно не является ещё одним Modifier ID. Сохранённые алгоритмы структурных миграций v1/v2 не создают алиасов старых ключей.

Имена PNG модификаторов сопоставляются с lowerCamelCase ID явным методом SorceryAssets.ModifierTextureFile. Генератор assets и loader должны использовать одно имя; переименование не требует перегенерации изображения.

## Конфигурация

RunicDeer содержит серверный спавн/поведение; RunicDeerVisual — локальные ParticleIntensity/SoundDistance. SorcerersMarkVisual объединяет локальное размещение и внешний вид Метки. Vfx, Audio, SorceryEffects, PassiveIndicators, TranceAudio остаются косметическими группами. Исходные server/admin tags и client-local ограничения не меняются при переименовании. Серверные переключатели эффектов RunicBear сохраняют прежнюю серверную принадлежность.

Не повторять имя всей секции в каждом ключе без необходимости: `[Shift] BaseDistance`, `[RunicDeer] SpawnChance`. Имена отдельных подмеханик сохраняют контекст: ActiveDefensiveShiftDistance, StoneRingMinDistance. Значения по умолчанию, диапазоны, описания и timing горячей перезагрузки сохраняются.

## Исключения и совместимость

Не переименовывать ванильные prefab/ZDO/API/кости, GUID плагина и сторонних модов. Команды sorcery и rus_debug сохранены. Внутренние GameObject без внешнего ID именуются по роли. C#-типы/неймспейсы не обязаны повторять регистр gameplay ID. Reference art и служебные Unity-файлы не являются собственными runtime-ассетами.

Совместимость старых тестовых ID/конфигов не поддерживается. Алиасов/дублирующих регистраций нет; сохранения, миры и пользовательский cfg не удаляются. DLL и переводы обновляются вместе на сервере и всех клиентах. После первого публичного релиза изменение persistent ID потребует отдельной стратегии миграции.

Полные таблицы, результаты и игровые сценарии: [INTERNAL_IDENTIFIER_UNIFICATION.md](INTERNAL_IDENTIFIER_UNIFICATION.md).

Предмет SorcerersMark удалён из Items; World.SorcerersMarkVisual сохраняет прежний ID локального шаблона. Поля SorcerersMark.Awakened и Visible относятся к ZDO, не к предметам.
