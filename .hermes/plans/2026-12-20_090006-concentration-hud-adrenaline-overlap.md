# План: полоска концентрации не должна накладываться на ванильную полоску адреналина

## Goal

Переместить HUD концентрации (`src/UI/ConcentrationHud.cs`) на одну ванильную строку **ниже адреналина**, чтобы он не пересекался ни с одной ванильной полоской ни в обычном режиме, ни в режиме строительства/корабля.

## Current context / assumptions (всё проверено read-only, запуск игры не нужен)

**Баг.** `ConcentrationHud.LateUpdate` (строки 57–61) ставит контент концентрации на `staminaContent.y − |eitrContent.y − staminaContent.y|` = `0 − 23 = −23`. Ванильный адреналин сидит на `−22.7` — полоски совпадают.

**Проверенная ванильная геометрия** (бандл `D:/Program Files/Steam/steamapps/common/Valheim/valheim_Data/StreamingAssets/SoftRef/Bundles/d59cfac`, лог `.tools/native-hud-prefab.log`, 3 варианта HUD — layout идентичен):

- `staminapanel`, `eitrpanel`, `adrenalinepanel` — одинаковые контейнеры: anchor bottom-center `(0.5, 0)`, pivot `(0.5, 0)`, pos `(0, 130)`, size `80×32`.
- Видимый ряд внутри каждого контейнера — RectTransform с именем `Stamina`, родитель `GuiBar` (`m_*BarFast.transform.parent`), stretch-anchors, sizeDelta `(−16, −16)` → высота ряда 16 px. Локальные offsets контента:
  - стамина: `y = 0`
  - эйтр: `y = +23` (выше стамины)
  - адреналин: `y = −22.7` (ниже стамины)
- Абсолютные центры рядов (обычный режим): эйтр 169, стамина 146, адреналин 123.3. Концентрация сейчас на 123 → наложение.

**Проверенное runtime-поведение** (декомпиляция `Hud` из `assembly_valheim.dll`, ILSpy 9.1.0.7988):

- `UpdateStamina`/`UpdateAdrenaline` двигают корень панели: обычно `y=130`, при `m_buildHud.activeSelf || m_shipHudRoot.activeSelf` → `y=320`; `UpdateEitr` в build/ship → `y=285`._offsets контента внутри панелей **не меняются** в runtime.
- Видимость рядов — через Animator bool `Visible` (общий контроллер; клип скрытия отключает GameObject `Stamina`, а не двигает его). Поэтому читать `anchoredPosition` живых трансформов каждый кадр безопасно — анимация его не дёргает.
- Поля `Hud.m_adrenalineBarRoot`, `Hud.m_adrenalineBarFast` существуют в текущей версии игры (проверено декомпиляцией).

**Свободно ли место ниже адреналина:** да. Ближайший элемент снизу — `KeyHints` (верхняя граница `y=80`); новый ряд концентрации займёт `y ≈ 92.6…108.6` (центр 100.6). `action_progress` на `y=226` — сверху, не мешает. В build/ship режиме все ряды уезжают вверх вместе с панелями, порядок сохраняется.

**Существующие тесты:** `tests/ConcentrationCleanupChecks.cs` (Mono.Cecil-инспекция скомпилированного мода + прямые вызовы `ConcentrationHud.DisplayedNumber`), запускаются свитчем `--zero-progression` (`tests/Program.cs:83-89`). Сборка/тесты используют репозиторный `.tools/dotnet/dotnet.exe` и настоящие игровые DLL; успешная сборка автоматически деплоится в Test-профиль таргетом `DeployToTestProfile`.

**Решение по дизайну:** концентрация остаётся *ниже* стамины (как задумано в `docs/CONCENTRATION_MIGRATION.md`), но занимает следующую свободную строку после адреналина. Шаг строки берём из ванильной пары стамина→адреналин (22.7), а не эйтр→стамина (23) — так новый ряд зеркалит именно тот промежуток, под которым стоит.

## Architecture / proposed approach

Единственное изменение поведения — в `ConcentrationHud.LateUpdate`: вместо `stamina.y − 23` позиция контента вычисляется как `adrenaline.y − (stamina.y − adrenaline.y)` из живых трансформов (существующий паттерн чтения каждый кадр, поэтому build/ship-смещения и будущие ванильные сдвиги отслеживаются автоматически). Вычисление выносится в чистый статический метод `ContentPositionBelow` (аналог уже тестируемого `DisplayedNumber`), чтобы геометрия проверялась численно без запуска Unity. Остальная логика (клон эйтр-строки, ширина, резерв, затухание, число) не трогается. Новых видимых игровых текстов нет.

## Step-by-step tasks

Рабочая директория для всех команд: `D:/Projects/Codex/Valheim/Reddeq-UtilitySorcery`. Дерево на момент составления плана чистое (`git status` пуст, HEAD `4aeb34b`) — перед началом перепроверить `git status --short` и сохранить посторонние изменения, если они появились.

### Task 1 — RED: падающие проверки нового размещения

Файл: `tests/ConcentrationCleanupChecks.cs`. Вставить сразу после строки 45 (`check(ConcentrationHud.DisplayedNumber(2147483648f) == ...`), перед `var physics = ...`:

```csharp
        var hudType = types.Single(t => t.Name == "ConcentrationHud");
        var lateUpdate = hudType.Methods.Single(m => m.Name == "LateUpdate");
        check(lateUpdate.Body.Instructions.Any(i => i.Operand is FieldReference f && f.DeclaringType.Name == "Hud" && f.Name == "m_adrenalineBarFast"),
            "HUD: concentration placement reads the native adrenaline row");
        var below = hudType.Methods.FirstOrDefault(m => m.Name == "ContentPositionBelow");
        check(below != null, "HUD: row placement helper exists");
        var nativeRow = (Vector2)below.Invoke(null, new object[] { new Vector2(0f, 0f), new Vector2(0f, -22.7f) });
        check(Mathf.Abs(nativeRow.y + 45.4f) < 0.01f && nativeRow.y < -22.7f,
            "HUD: concentration sits one native pitch below adrenaline");
        var flat = (Vector2)below.Invoke(null, new object[] { new Vector2(3f, 7f), new Vector2(3f, 7f) });
        check(flat == new Vector2(3f, 7f), "HUD: zero pitch does not drift");
```

Пояснения: `FieldReference` — из уже подключённого `Mono.Cecil`; `Vector2`/`Mathf` — из уже подключённого `UnityEngine`. Рефлексия нужна только чтобы тест компилировался до появления метода; `Check` бросает исключение на первом провале, так что в RED достаточно первой упавшей проверки.

Запустить (ожидается **падение**):

```bash
.tools/dotnet/dotnet.exe run --project tests/FrameworkChecks.csproj -c Release -- --zero-progression
```

Ожидаемый вывод: строка `FAIL: HUD: concentration placement reads the native adrenaline row` (ненулевой exit code). Если вывод другой — остановиться, разобраться, не продолжать.

### Task 2 — GREEN: размещение ниже адреналина

Файл: `src/UI/ConcentrationHud.cs`. Три точечных патча.

**Патч 2.1 — guard (строки 20–21).** Заменить:

```csharp
            if (!hud || !hud.m_rootObject || !hud.m_staminaBar2Root || !hud.m_eitrBarRoot ||
                !hud.m_staminaBar2Fast || !hud.m_eitrBarFast || !hud.m_eitrText) { Hide(); return; }
```

на:

```csharp
            if (!hud || !hud.m_rootObject || !hud.m_staminaBar2Root || !hud.m_eitrBarRoot ||
                !hud.m_staminaBar2Fast || !hud.m_eitrBarFast || !hud.m_eitrText ||
                !hud.m_adrenalineBarRoot || !hud.m_adrenalineBarFast) { Hide(); return; }
```

**Патч 2.2 — вычисление позиции (строки 55–61).** Заменить блок:

```csharp
            var staminaContent = hud.m_staminaBar2Fast.transform.parent as RectTransform;
            var eitrContent = hud.m_eitrBarFast.transform.parent as RectTransform;
            if (!staminaContent || !eitrContent) { Hide(); return; }
            // The containers share a position; the visible Eitr row is offset inside its container
            // in the native prefab. Mirror that content offset below Stamina instead of subtracting
            // a row height from two coincident container centres.
            var distance = Mathf.Abs(eitrContent.anchoredPosition.y - staminaContent.anchoredPosition.y);
            content.anchoredPosition = staminaContent.anchoredPosition + Vector2.down * distance;
```

на:

```csharp
            var staminaContent = hud.m_staminaBar2Fast.transform.parent as RectTransform;
            var eitrContent = hud.m_eitrBarFast.transform.parent as RectTransform;
            var adrenalineContent = hud.m_adrenalineBarFast.transform.parent as RectTransform;
            if (!staminaContent || !eitrContent || !adrenalineContent) { Hide(); return; }
            // Native rows: eitr above stamina, adrenaline below it. Take the next row below
            // adrenaline, mirroring the native stamina-to-adrenaline pitch, so the clone never
            // overlaps a vanilla bar in normal or build/ship HUD states.
            content.anchoredPosition = ContentPositionBelow(staminaContent.anchoredPosition, adrenalineContent.anchoredPosition);
```

(`eitrContent` остаётся только в null-guard как проверка целостности префаба — это намеренно, предупреждения о неиспользуемой переменной не будет.)

**Патч 2.3 — чистый хелпер.** Добавить рядом с `DisplayedNumber` (после строки 121, перед `OnDestroy`):

```csharp
        internal static Vector2 ContentPositionBelow(Vector2 staminaContent, Vector2 adrenalineContent)
        {
            var pitch = staminaContent.y - adrenalineContent.y;
            return new Vector2(adrenalineContent.x, adrenalineContent.y - pitch);
        }
```

Запустить те же проверки (ожидается **успех**):

```bash
.tools/dotnet/dotnet.exe run --project tests/FrameworkChecks.csproj -c Release -- --zero-progression
```

Ожидаемый вывод: четыре новые строки `PASS: HUD: ...` и финальная `Passed N checks.` (N больше прежнего на 4), exit code 0.

Затем собрать мод и убедиться, что деплой в Test-профиль прошёл:

```bash
.tools/dotnet/dotnet.exe build ReddeqsUtilitySorcery.csproj -c Release
```

Ожидаемо: 0 ошибок (допустимы два прежних MSB3277 про `System.Net.Http`/`System.IO.Compression`), новых C#-warning нет, в конце строка `DeployToTestProfile: installed ... to D:/Games/Gale/valheim/profiles/Test/BepInEx/plugins/Reddeq-UtilitySorcery/UtilitySorcery.`

Коммит (сообщение в стиле репозитория):

```bash
git add src/UI/ConcentrationHud.cs tests/ConcentrationCleanupChecks.cs
git commit -m "Place Concentration HUD below the native adrenaline row"
```

### Task 3 — упростить тест до прямого вызова (стиль репозитория)

Файл: `tests/ConcentrationCleanupChecks.cs`. Теперь метод существует — заменить рефлексию из Task 1 на прямые вызовы (как у `DisplayedNumber` на строке 44). Заменить блок от `var below = hudType.Methods.FirstOrDefault...` до `check(flat == ...)` включительно на:

```csharp
        var nativeRow = ConcentrationHud.ContentPositionBelow(new Vector2(0f, 0f), new Vector2(0f, -22.7f));
        check(Mathf.Abs(nativeRow.y + 45.4f) < 0.01f && nativeRow.y < -22.7f,
            "HUD: concentration sits one native pitch below adrenaline");
        var flat = ConcentrationHud.ContentPositionBelow(new Vector2(3f, 7f), new Vector2(3f, 7f));
        check(flat == new Vector2(3f, 7f), "HUD: zero pitch does not drift");
```

(IL-проверку `lateUpdate` и `hudType` оставить; `hudType` используется ею.)

Запустить снова — ожидается тот же успешный `Passed N checks.`:

```bash
.tools/dotnet/dotnet.exe run --project tests/FrameworkChecks.csproj -c Release -- --zero-progression
```

Коммит:

```bash
git add tests/ConcentrationCleanupChecks.cs
git commit -m "Test Concentration row placement directly"
```

### Task 4 — документация (описание стало неточным)

Файл: `docs/CONCENTRATION_MIGRATION.md`, строка 167. Заменить:

```
Он повторяет оформление и сглаживание эйтра, отражает его отступ от стамины вниз и следует смещениям HUD.
```

на:

```
Он повторяет оформление и сглаживание эйтра, располагается на одну ванильную строку ниже адреналина и следует смещениям HUD.
```

Строку 168 («Отступ берётся из вложенного видимого ряда (`Stamina`)…») оставить — она всё ещё верна. Больше ничего в документе не менять. Новых ключей локализации нет, `Translations/` не трогать.

Коммит:

```bash
git add docs/CONCENTRATION_MIGRATION.md
git commit -m "Document Concentration HUD placement below adrenaline"
```

## Tests / validation

- TDD-цикл выполнен в Task 1→2 (RED проверен запуском, GREEN проверен запуском).
- Фокусный прогон: `--zero-progression` (включает `ConcentrationCleanupChecks`). Полный регрессионный прогон для этого изменения не обязателен (AGENTS.md: не гонять тысячи проверок из-за точечной правки); при желании перед финальным коммитом — `.tools/dotnet/dotnet.exe run --project tests/FrameworkChecks.csproj -c Release` без аргументов.
- Сборка деплоится в Test-профиль автоматически; факт деплоя подтвердить строкой `DeployToTestProfile: installed ...` в выводе сборки.
- **Внутриигровая проверка (вручную, пользователем; игру не запускать без запроса):** экипировать предмет с адреналином и набрать адреналин — полоска концентрации должна стоять под адреналином с тем же зазором, что между стаминой и адреналином; войти в режим строительства и на корабль — ряды уезжают вверх, порядок и зазоры сохраняются; при нулевом адреналине концентрация остаётся на своём слоте (между стаминой и концентрацией виден промежуток скрытого адреналина — это ожидаемо, слот фиксированный, как у эйтра).

## Risks, tradeoffs, open questions

- **Фиксированный слот при скрытом адреналине:** когда адреналин = 0, его ряд невидим, но концентрация не «подтягивается» вверх — остаётся зазор. Это намеренно: плавающая позиция дёргалась бы при появлении/исчезновении адреналина; ванильный эйтр ведёт себя так же (держит слот). Если пользователь захочет динамическое уплотнение — отдельная задача.
- **Шаг 22.7, а не 23:** ряд зеркалит пару стамина→адреналин. Расхождение с эйтр-шагом в 0.3 px — ванильное, не «чинить».
- **Guard на адреналин:** если в какой-то будущей/прошлой версии игры поля адреналина исчезнут, HUD концентрации скроется целиком (консервативно, в стиле существующих guard'ов). Мод таргетирует текущую сборку Deep North, где поля проверены.
- **Анимация:** клипы общего контроллера стамины/адреналина отключают GameObject, а не двигают RectTransform (проверено по `stamina_hidden` в `.tools/check-native-hud-layout.py` и декомпиляции `UpdateAdrenaline`), поэтому чтение живого offset не даст джиттера. Если в будущем ваниль начнёт анимировать позицию адреналина — пересмотреть.
- Открытых вопросов нет: место ниже адреналина свободно (проверено по детям `hudroot`), видимые тексты не добавляются.
