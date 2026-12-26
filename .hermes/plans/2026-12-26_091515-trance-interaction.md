# Транс: убрать лишний клик и дать рунам ощутимый отклик

## Цель

Сделать так, чтобы игрок мог одним щелчком перейти к видимой соседней руне, сразу прочитать результат выбора и почувствовать нажатие, не догоняя курсором движущиеся цели.

## Что именно мешает

План для `D:/Projects/Valheim/UtilitySorcery`, локальный `main`, `f98b2cb`. Основание — чтение кода, не наблюдение за игроком. Время ниже рассчитано по кривым, это не замер задержки мыши или FPS. Предполагаю игру мышью; «тактильность» здесь означает зрительный ответ на нажатие, а не вибрацию контроллера.

1. **Самая сильная гипотеза — интерфейс путает выбор с возвратом.** В `src/UI/Trance/TranceAstral2DView.cs:335–339,388–406,465–480` соседние большие руны тускнеют до `0.43`, а наведение отбрасывает всё ниже `0.70`. Поэтому на уже раскрытой ветке щелчок по видимой соседней способности обычно равен щелчку в пустоту → `Back()`. В начале перехода та же цель ещё может срабатывать. Обратная проблема: уходящие дочерние руны короткое время остаются доступны. Простое снижение порога усугубит её.
2. **Команда уже доступна, а прочитать её ещё нельзя.** `src/UI/Trance/TranceInfoPanelView.cs:134–151` запускает `Pulse()` при смене ключа. В `src/UI/Trance/TranceFogWriting.cs:15–18,264–341` до полного проявления проходит 1,77 с, старая страница может растворяться около 1,14 с. Ввод зависит от `entryOpacity`, не от читаемости. Вдобавок движутся область с текстом и кнопками и нижняя строка действий. При неизменном ключе явного сброса прокрутки нет — не чинить его наугад.
3. **Цель уезжает от мыши.** `src/UI/Trance/TranceAstralLayout.cs:39–52,159–165` и `src/UI/Trance/TranceAstral2DView.cs:292–385`: первый и четвёртый дочерние знаки при полностью непрозрачном родителе пересекают порог наведения примерно через 450 и 705 мс. Параллакс следует за курсором, сверху добавлено покачивание. Первый корень достигает порога примерно через 1,76 с после создания вида. Сама камера погружается за 0,9 с (`src/UI/Trance/TrancePlayerFocus.cs:11,25`).
4. **Наведение есть, нажатия нет.** `UpdateHighlights()` показывает наведение, выбор и активный модификатор, но не момент контакта. `TranceWidgets.Button` уже подключает `ButtonSfx` (`src/UI/Trance/TranceWidgets.cs:44–80`), руны обрабатываются вручную. Не начинать со звуков на каждом наведении или тряски камеры.

## Архитектура и границы

Оставить `src/UI/SorceryUI.cs` единственным диспетчером действий и проверок прогрессии; в `TranceAstral2DView` отделить приоритет попадания от прозрачности, а визуальное сжатие от физического радиуса. В `TranceFogWriting` оставить атмосферу на тумане и счётчике, но дать новой странице читаемые чернила в первом кадре; движение созвездия ограничить входом и сменой группы. Внедрять независимо проверяемыми порциями: сначала попадание и чтение, затем скорость и ощущение контакта.

**Не менять:** тексты и переводы, раскладку орбит, длительность погружения камеры и выхода, сетевые вызовы, цены, сохранения, способы покупки, звуки, глобальные настройки, шейдер и bundle. Не добавлять перетаскивание и новые жесты по старым подсказкам. Актуальная строка `Translations/Russian/ui.json:67` соответствует `TranceControls`. ЛКМ выбирает без ожидания второго клика; 2×ЛКМ выполняет существующее действие, окно `0.34` с / `42` экранных пикселя; ПКМ назад, Esc выход. Исключение уже есть: после выбора пустого слота один клик по изученной способности завершает назначение. Не превращать выбор занятого слота в немедленную замену. Не менять `ActivateAstralNode`, `AssignChosenAbility`, `Invoke`, `TranceSlotPages.Resolve` и обработку переназначения клавиш.

## Как выполнять и проверять

Все команды ниже — **для будущего исполнения**, Git Bash из корня. Каждый пункт с отдельным номером — 2–5 минут активной работы без ожидания сборки. Разделы R/G образуют один цикл: сначала только тест, затем красный запуск, минимальная правка, зелёный запуск и проверка diff. Кодовые блоки ниже — полные вставки или замены в указанных границах, а не самостоятельные файлы. Сверить якоря с текущим checkout. Не писать в `.tools`, `Build.local.props` или Unity-проект вручную.

### 0.1. База и команды (3 мин)

```bash
git rev-parse --show-toplevel && git status --short --branch && git log -1 --oneline
test -f .tools/dotnet/dotnet.exe && command -v pwsh
trance() {
  .tools/dotnet/dotnet.exe run --project tests/FrameworkChecks.csproj -c Release \
    -p:TestProfilePluginPath= -p:AdditionalTestProfilePluginPaths= \
    -p:UnityAssetProjectPath=disabled-for-ui-check -- "$1"
}
A() { trance --astral-trance; }
P() { trance --trance-ui; }
G() { A && P && git diff --check; }
A && P
```

Ожидание: корень выше, обе команды завершаются `Passed N checks.` с кодом 0. Записать фактические два N и исходные предупреждения, не подавлять MSB3277. Не подтягивать удалённую ветку автоматически. Если в следующем вызове терминала потерялись функции — повторить определения. `tests/Program.cs:16–21,42–45` бросает исключение на первом `FAIL:`. Ошибки компиляции или отсутствующих DLL не являются RED. Остановиться при красной базе. Тестовые сборки не должны деплоиться. Тесты `--trance-ui` **не** включают `--astral-trance`.

**Общее правило для каждого G:** команда `G` → две строки `Passed N checks.`, код 0, `git diff --check` молчит. Сначала проверить `git diff -- <пути из команды commit>`. В этом проекте коммиты только с явным разрешением пользователя на этапе исполнения. Если разрешение дано, использовать приведённые `git commit --only` только для файлов без чужих изменений, ожидать один новый локальный коммит на цикл; иначе оставить изменения в дереве и фиксировать границы по `git diff --stat`. Никаких push/reset. Не добавлять сам план в коммиты.

### 0.2. Базовый сценарий, до правок (3 мин)

Без разрешения не запускать и не перезапускать Valheim. Если доступна сессия пользователя, на одном и том же масштабе UI открыть способность A, дождаться полной остановки, один раз нажать по открытой части соседней способности B, затем по Метке. Записать, сколько кликов до карточки B, видна ли старая надпись поверх новой, требуется ли подводить курсор повторно. Сделать то же сразу после раскрытия. Для проверки чтения выбрать длинную карточку «Ясновидения», прокрутить к нижнему переключателю, нажать его. Если доступа нет, оставить эти наблюдения непроверенными, не придумывать результат. Для сравнения после изменений использовать ту же последовательность.

## 1. Видимая соседняя руна открывается с первого клика

### 1.R. Зафиксировать приоритет целей (4 мин)

В `tests/TranceAstralFunctionChecks.cs` внутри `Run`, после `var view = Type("TranceAstral2DView");`, добавить:

```csharp
check(Calls(Method("TranceAstral2DView", "HoverRune"), "TranceAstral2DLayout", "PickRank"),
    "picking distinguishes background roots from departing children");
```

Выполнить `A` → `FAIL: picking distinguishes background roots from departing children`. Проверка IL нужна только для связи с реальным Unity-циклом. Далее до правки production в `tests/TranceAstralChecks.cs` после инициализации списка `nodes` перед `check(TranceAstralLayout.IsRoot(nodes[0])` вставить поведенческий тест:

```csharp
var pick = typeof(TranceAstral2DLayout).GetMethod("PickRank",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
check(pick != null, "rank visible roots independently of dimming");
int Rank(int index, int parent, float arrival, float alpha, bool choosingSlot = false) =>
    (int)pick.Invoke(null, new object[] { nodes[index], parent < 0 ? null : nodes[parent],
        arrival, alpha, choosingSlot });
check(Rank(1, 0, 1f, .43f) == 1 && Rank(0, 1, 1f, .43f) == 1 &&
    Rank(1, -1, .69f, .69f) == 0 && Rank(1, -1, .7f, .7f) == 2,
    "dim roots can switch groups but entry is not clickable too early");
check(Rank(1, 1, 1f, 1f) == 2 && Rank(2, 1, 1f, .7f) == 2 &&
    Rank(2, 1, 1f, .69f) == 0 && Rank(2, 0, 1f, 1f) == 0 &&
    Rank(3, -1, 1f, 1f) == 0 && Rank(3, 0, 1f, 1f, true) == 2 &&
    Rank(1, 0, 1f, .43f, true) == 0,
    "foreground wins; outgoing children and unrelated assignment roots cannot intercept");
```

`A` → `FAIL: rank visible roots independently of dimming` (численные проверки запускаются раньше IL). `nodes[0..3]` — Метка, способность, её модификатор, визуально закрытый слот. Закрытый слот можно осмотреть, но не записать.

### 1.G1. Разделить доступность и яркость (4 мин)

В `src/UI/Trance/TranceAstral2DView.cs`, внутри уже существующего `TranceAstral2DLayout`, перед `GlowingTether` и его комментарием вставить:

```csharp
// Rank zero ignores a seal, one is a background shortcut, two is foreground.
internal static int PickRank(TranceAstralNode node, TranceAstralNode expanded,
    float arrival, float alpha, bool choosingSlot)
{
    if (!TranceAstralLayout.IsRoot(node))
        return alpha >= .7f && TranceAstralLayout.IsChildOf(node, expanded) ? 2 : 0;
    if (arrival < .7f) return 0;
    if (expanded == null || node == expanded) return 2;
    return choosingSlot ? 0 : 1;
}
```

В `Seal` заменить `internal float Scale, Alpha;` на `internal float Scale, Alpha, Arrival;`. Сразу после расчёта `float arrival = TranceAstralLayout.RuneArrival(time - enteredAt, rootOrdinal++);` добавить `seal.Arrival = arrival;`. Для дочерних узлов этот параметр не используется. В `Sync` в **первом** `if (!same)` до уничтожения старых объектов поставить:

```csharp
hovered = -1;
lastClickKey = null;
```

`A` → обе проверки `dim roots…` и `foreground wins…` зелёные, всё ещё `FAIL: picking distinguishes background roots from departing children`. Это промежуточный RED, не коммитить.

### 1.G2. Одно определение цели для подсветки и клика (5 мин)

В `src/UI/SorceryUI.cs:615` вместо `astral.Tick();`:

```csharp
bool overInfo = info.ContainsPointer(UnityEngine.Input.mousePosition);
astral.Tick(!overInfo && !rebindingUse.HasValue, assigningAbility != null);
```

В этой же ветке `Update()` заменить `&& !info.ContainsPointer(UnityEngine.Input.mousePosition)` на `&& !overInfo`. Не переносить ПКМ и не пропускать `UpdateKeyBinding()`. В `src/UI/Trance/TranceAstral2DView.cs` изменить сигнатуру `Tick` на `internal void Tick(bool allowHover, bool choosingSlot)`; вместо `hovered = ready ? HoverRune() : -1;` поставить:

```csharp
pointerOnTransition = false;
hovered = ready && allowHover ? HoverRune(choosingSlot) : -1;
```

После поля `private int hovered = -1, lastCaption = -2;` добавить `private bool pointerOnTransition;`. Целиком заменить `HoverRune()`:

```csharp
private int HoverRune(bool choosingSlot)
{
    if (!Application.isFocused) return -1;
    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
        root, UnityEngine.Input.mousePosition, null, out var mouse)) return -1;
    int parent = RootIndex(expandedGroup);
    var expanded = parent < 0 ? null : nodes[parent];
    float closest = float.MaxValue;
    int best = -1, bestRank = 0;
    for (int i = 0; i < seals.Count; i++)
    {
        var s = seals[i];
        if (!s.Rect.gameObject.activeSelf || s.Alpha <= .01f) continue;
        float radius = Mathf.Max(27f, s.Rect.sizeDelta.x * s.Scale * .5f);
        float distance = (mouse - s.Position).sqrMagnitude;
        if (distance > radius * radius) continue;
        int rank = TranceAstral2DLayout.PickRank(nodes[i], expanded,
            s.Arrival, s.Alpha, choosingSlot);
        if (rank == 0)
        {
            pointerOnTransition = true;
            continue;
        }
        if (rank < bestRank || (rank == bestRank && distance >= closest)) continue;
        bestRank = rank;
        closest = distance;
        best = i;
    }
    return best;
}
```

В `TryClick` заменить `if (node == null) return Back();` на `if (node == null) return !pointerOnTransition && Back();` **после** существующей компенсации двойного клика по сместившейся способности. Так нажатие на ещё не готовую видимую печать не закрывает страницу; настоящая пустота по-прежнему закрывает группу. Радиус берётся из диаметра `CreateSeal`, без внешней ауры и будущего эффекта сжатия. При перекрытии фоновый знак не крадёт попадание у центрального или дочернего, среди равных побеждает ближайший центр. Защита `choosingSlot` не позволяет фоновой способности увести игрока со страницы выбора слота. В режиме «слот → способность» корни должны оставаться доступны.

В `tests/TranceAstralChecks.cs` заменить рефлексию от `var pick =` до конца объявления локальной `Rank` прямым вызовом, две проверки ниже оставить:

```csharp
int Rank(int index, int parent, float arrival, float alpha, bool choosingSlot = false) =>
    TranceAstral2DLayout.PickRank(nodes[index], parent < 0 ? null : nodes[parent],
        arrival, alpha, choosingSlot);
```

`G` → зелёный результат по общему правилу. Проверить один переход A → B, клик на видимую часть орбиты, клик в пустоту и наведение над панелью. При разрешении:

```bash
git commit --only -m "Make visible trance roots selectable without an intermediate back click" -- src/UI/SorceryUI.cs src/UI/Trance/TranceAstral2DView.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 2. Сразу показать, что выбрано

### 2.R. Карточка не начинается с пустой страницы (2 мин)

В `tests/TranceAstralChecks.cs:213–217` заменить старую проверку `ghost text has a bounded slow reveal`: именно требование медленного проявления пересматриваем, не удаляем проверки камеры и `SetEntryOpacity`.

```csharp
check(TranceFogWriting.Revealed(0f) >= .95f &&
    TranceFogWriting.Revealed(.06f) > TranceFogWriting.Revealed(0f) &&
    TranceFogWriting.Revealed(.12f) == 1f,
    "new trance card is legible on the first frame and fully settled by 120 ms");
```

`A` → `FAIL: new trance card is legible on the first frame and fully settled by 120 ms`. В `tests/TranceAstralFunctionChecks.cs` после проверки `old page dissolves independently…` добавить:

```csharp
check(Calls(Method("TranceFogWriting", "Pulse"), "TranceFogWriting", "Revealed") &&
    Calls(Method("TranceFogWriting", "CaptureOutgoing"), "TranceFogWriting", "FadeOutgoing") &&
    Calls(Method("TranceFogWriting", "Update"), "TranceFogWriting", "FadeOutgoing"),
    "both pages start at their intended opacity without an opaque ghost frame");
```

### 2.G. Быстрые чернила, остаточный след только у старой страницы (5 мин)

В `src/UI/Trance/TranceFogWriting.cs:15–18` заменить старый комментарий и обе константы проявления на `private const float RevealSeconds = .12f;`. Вместо `Revealed` поставить:

```csharp
internal static float Revealed(float elapsed) =>
    Mathf.SmoothStep(.96f, 1f, Mathf.Clamp01(elapsed / RevealSeconds));

internal static float GhostAlpha(float elapsed) =>
    .10f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .08f)));

private void FadeOutgoing(float elapsed)
{
    float remaining = GhostAlpha(elapsed);
    if (outgoingDetailsGroup) outgoingDetailsGroup.alpha = remaining;
    if (outgoingActionsGroup) outgoingActionsGroup.alpha = remaining;
    if (remaining <= .001f) ClearOutgoing();
}
```

`Pulse()` меняет `reveal = 0f;` на `reveal = Revealed(0f);` **до** `ApplyReveal()`. В конце `CaptureOutgoing()` после сброса `outgoingMaterial` к `1f` добавить `FadeOutgoing(0f);` вне условия `if (outgoingMaterial)`. В `Update()` целиком заменить старый `if (outgoingAt >= 0f) { … }` до `float next =`:

```csharp
if (outgoingAt >= 0f) FadeOutgoing(Time.unscaledTime - outgoingAt);
```

В `ApplyReveal` убрать устаревшие две строки комментария про 1.65 с. Сохранить `panelGroup.alpha = entryOpacity`, проверку `.98f`, неинтерактивность старой страницы, `ClearOutgoing`, вызовы `mist` и `material.SetFloat`. Выход затухает через группу и для текста, и для нетекстовых элементов, не только через шейдер. Значение `.96f` — параметр `_Reveal`, а не обещание 96% непрозрачности каждого пикселя (`unity/Reddeq-UtilitySorceryAssets/Assets/TranceFog/TranceFogUI.shader:163–167`). Первая видимость всего дока всё ещё зависит от погружения. В `tests/TranceAstralChecks.cs` вслед за новым тестом добавить контроль границы:

```csharp
check(TranceFogWriting.GhostAlpha(0f) <= .10f &&
    TranceFogWriting.GhostAlpha(.04f) > 0f && TranceFogWriting.GhostAlpha(.08f) == 0f,
    "previous text leaves only a brief noninteractive trace");
```

`G` → обе группы проходят. При разрешении:

```bash
git commit --only -m "Show selected trance text immediately and fade the previous card quickly" -- src/UI/Trance/TranceFogWriting.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

### 2b.R. Контролы не дрейфуют (2 мин)

В `tests/TranceAstralFunctionChecks.cs` перед `var nativeDive =` вставить:

```csharp
check(Method("TranceFogWriting", "Update").Body.Instructions.Count(i =>
    i.Operand is MethodReference call && call.DeclaringType.Name == "RectTransform" &&
    call.Name == "set_anchoredPosition") == 1,
    "only the decorative balance moves, not the scroll viewport or action buttons");
check(Method("TranceInfoPanelView", "ActionButton").Body.Instructions.Any(i =>
    i.Operand is float seconds && Math.Abs(seconds - .045f) < .0001f),
    "trance button tint responds within 45 ms");
```

`A` → `FAIL: only the decorative balance moves, not the scroll viewport or action buttons`. Проверка количества — узкая страховка для Unity, не замена проверке положения мышью.

### 2b.G. Закрепить активную область и ускорить цвет кнопок (4 мин)

`src/UI/Trance/TranceFogWriting.cs`: заменить строки 9–12 одним комментарием `// Active controls stay anchored; only the balance drifts over the mist.`. Вместо полей `detailsViewport, actions, balance` и `detailsOrigin, actionsOrigin, balanceOrigin` оставить:

```csharp
private RectTransform balance;
private Vector2 balanceOrigin;
```

В `Attach` заменить сигнатуру и начало до `detailsGroup =` (саму эту строку и далее оставить):

```csharp
internal void Attach(RectTransform details, RectTransform actionArea,
    RectTransform balanceArea, Text notice, Effects.TranceMistVfx mistEffect)
{
    balance = balanceArea;
```

В `SetRestPositions()` удалить только два присваивания `detailsOrigin` и `actionsOrigin`; сохранить однократное запоминание `balanceOrigin`. В `Update()` заменить участок от `// Slow but perceptible motion` до `if (balance)` **не включительно** строкой `float time = Time.unscaledTime;`. `TranceInfoPanelView.End()` остаётся владельцем положения viewport и действий, `ScrollRect` — содержимого. В `src/UI/Trance/TranceInfoPanelView.cs:107` убрать первый аргумент `scroll.viewport, ` из вызова `fogWriting.Attach`. В `ActionButton` заменить `colors.fadeDuration = .17f;` на `colors.fadeDuration = .045f;`. Не удалять `ButtonSfx`, не менять `Begin` и `scroll.StopMovement()`.

`G` → зелёный. При разрешении:

```bash
git commit --only -m "Keep trance controls stationary and shorten button feedback" -- src/UI/Trance/TranceFogWriting.cs src/UI/Trance/TranceInfoPanelView.cs tests/TranceAstralFunctionChecks.cs
```

## 3. Ускорить раскрытие без ускорения камеры

### 3.R. Ограничить ожидание последней руны (3 мин)

В `tests/TranceAstralChecks.cs:203–207` заменить проверку `children unfold with staggered animation` на следующую. Старое сравнение в `.3f` не сохранять: к этому моменту обе цели уже должны прибыть. Существующую отдельную проверку `runes emerge after the world is concealed` сохранить.

```csharp
check(TranceAstralLayout.ChildArrival(0f, 0) == 0f &&
    TranceAstralLayout.ChildArrival(.10f, 0) > TranceAstralLayout.ChildArrival(.10f, 3) &&
    TranceAstralLayout.ChildArrival(.17f, 7) >= .7f &&
    TranceAstralLayout.ChildArrival(.23f, 30) == 1f,
    "child stagger is visible but bounded even on large branches");
check(TranceAstralLayout.RuneArrival(TrancePlayerFocus.DiveSeconds, 0) == 0f &&
    TranceAstralLayout.RuneArrival(1.34f, 3) >= .7f &&
    TranceAstralLayout.RuneArrival(1.6f, 4) == 1f,
    "roots arrive promptly after the original camera dive");
```

`A` → `FAIL: child stagger is visible but bounded even on large branches`. В `tests/TranceAstralFunctionChecks.cs` перед `var nativeDive =` дополнить:

```csharp
check(!Calls(Method("TranceAstral2DView", "UpdateVisuals"), "Input", "get_mousePosition") &&
    !Calls(Method("TranceAstral2DView", "UpdateVisuals"), "Mathf", "Sin"),
    "settled hit targets do not chase the cursor or bob with time");
```

### 3.G1. Сократить только время полёта (2 мин)

`src/UI/Trance/TranceAstralLayout.cs`: заменить декларации `RuneFlightSeconds` и `RuneStaggerSeconds` на:

```csharp
internal const float RuneFlightSeconds = .48f;
internal const float RuneStaggerSeconds = .020f;
```

`RuneLaunchDelay = .96f` оставить. Заменить `ChildFlightSeconds` и весь `ChildArrival`:

```csharp
internal const float ChildFlightSeconds = .18f;
internal static float ChildArrival(float elapsed, int ordinal)
{
    float start = Mathf.Clamp(ordinal, 0, 4) * .012f;
    return Mathf.SmoothStep(0f, 1f,
        Mathf.Clamp01((elapsed - start) / ChildFlightSeconds));
}
```

`A` → новые временные проверки проходят, `FAIL: settled hit targets do not chase the cursor or bob with time`. Длительность выхода камеры и stagger входа не связывать с `Time.timeScale`.

### 3.G2. Оставить движение в тумане и нитях, а не в самой мишени (4 мин)

В `src/UI/Trance/TranceAstral2DView.cs` в `Seal` добавить `internal bool Settling;`. В `UpdateVisuals` вместо `float follow = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);` поставить:

```csharp
const float retractSeconds = .15f;
float follow = 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime);
```

В том же методе `retractTime > .42f` → `retractTime > retractSeconds`, `retractTime / .42f` → `retractTime / retractSeconds`; не трогать `.42f` выбранной ауры. Удалить блок от `Vector2 mouse;` до `int rootOrdinal = 0;` не включительно **только в UpdateVisuals**. Удалить обе строки `target += parallax ...` и `target.y += ...`. Вместо `if (arrival < 1f)` после `seal.Arrival = arrival;` поставить:

```csharp
// An early click hands motion to the follow path; never jump back to the burst.
if (selected || arrival >= 1f) seal.Settling = true;
if (!seal.Settling)
```

В ветке корней до начала `Settling` выбранного узла теперь быть не может. Заменить двухстрочный расчёт `seal.Scale = Mathf.Max(.001f, arrival) * ...;` на `seal.Scale = Mathf.Max(.001f, arrival);`. Вместо расчёта `var destination` с параллаксом и следующего `destination.y += ...`:

```csharp
var destination = parent.Position + new Vector2(offset.x, offset.y) * (178f * unit);
```

Сохранить `RootHome`, коэффициенты раскладки, `ChildOffset`, движение нитей и туман. `G` → зелёный. При разрешении:

```bash
git commit --only -m "Bound trance unfolding time and settle pointer targets" -- src/UI/Trance/TranceAstralLayout.cs src/UI/Trance/TranceAstral2DView.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 4. Дать печати короткий физический отклик

### 4.R. Нажатие отдельно от состояния «выбрано» (3 мин)

`tests/TranceAstralChecks.cs` после проверки `Double-click: bounded unscaled time…`:

```csharp
var pulse = typeof(TranceAstral2DLayout).GetMethod("Contact",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
check(pulse != null, "rune contact starts immediately and releases once");
float Contact(float t) => (float)pulse.Invoke(null, new object[] { t });
check(Contact(-1f) == 0f && Contact(0f) == 1f &&
    Contact(.06f) > 0f && Contact(.06f) < 1f &&
    Contact(.12f) == 0f && Contact(2f) == 0f,
    "rune contact leaves no persistent scale or glow");
```

`tests/TranceAstralFunctionChecks.cs` после теста `PickRank`:

```csharp
var highlights = Method("TranceAstral2DView", "UpdateHighlights");
check(Calls(highlights, "TranceAstral2DLayout", "Contact") &&
    Calls(highlights, "LocalPresentationSettings", "get_Reduced") &&
    Calls(Method("TranceAstral2DView", "TryClick"), "TranceAstral2DView", "Press") &&
    !Calls(Method("TranceAstral2DView", "HoverRune"), "TranceAstral2DLayout", "Contact"),
    "contact is visual only, respects reduced effects and never shrinks the hit area");
```

`A` → `FAIL: rune contact starts immediately and releases once`.

### 4.G1. Отметить контакт в момент ЛКМ, не дожидаясь отпускания (3 мин)

В `src/UI/Trance/TranceAstral2DView.cs` внутри `TranceAstral2DLayout` перед `PickRank` и его комментарием:

```csharp
internal static float Contact(float elapsed) => elapsed < 0f ? 0f :
    1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .12f));
```

В `Seal` добавить `internal float PressedAt = float.NegativeInfinity;`. После `private float lastClickTime = -10f;` добавить `private int lastClickIndex = -1;`. Перед `TryClick` добавить:

```csharp
private void Press(int index)
{
    if (index >= 0 && index < seals.Count) seals[index].PressedAt = Time.unscaledTime;
}
```

В `TryClick` в ветке `IsDoubleClick` перед `doubleClick = true;` вставить `Press(node == null ? lastClickIndex : hovered);`. Перед `lastClickKey = currentKey;` обычного клика добавить:

```csharp
lastClickIndex = hovered;
Press(hovered);
```

В `Sync` при `!same` вместе с обнулением `lastClickKey` добавить `lastClickIndex = -1;`. Не сбрасывать `PressedAt` в `RefreshSeal` — `Invoke → Render → Sync` происходит в тот же кадр. Пустота и ПКМ не вызывают `Press`. Не создавать корутины, объекты или новые материалы. `A` → тест кривой проходит, `FAIL: contact is visual only, respects reduced effects and never shrinks the hit area`.

### 4.G2. Сжать на 6% и отпустить за 120 мс (4 мин)

В `src/UI/Trance/TranceAstral2DView.cs` удалить ровно два присваивания `seal.Rect.localScale = Vector3.one * seal.Scale;` в `UpdateVisuals` (начальный масштаб в `CreateSeal` оставить). Над циклом в `UpdateHighlights` добавить:

```csharp
float now = Time.unscaledTime;
bool reduced = ReddeqsUtilitySorcery.Core.LocalPresentationSettings.Reduced;
```

Внутри этого цикла заменить блок от `var hue = Color.Lerp(s.Hue, ...` до строки перед `s.Rim.color =`:

```csharp
float contact = TranceAstral2DLayout.Contact(now - s.PressedAt);
float visualScale = reduced ? 1f : 1f - .06f * contact;
s.Rect.localScale = Vector3.one * (s.Scale * visualScale);
float lift = (hover ? .28f : .06f) + (reduced ? .08f : .18f) * contact;
var hue = Color.Lerp(s.Hue, Color.white, lift);
float alpha = s.Alpha;
float aura = hover ? .7f : chosen ? .42f :
    activeModifier ? .35f + .06f * Mathf.Sin(now * 2.1f + i) : .16f;
if (!reduced) aura = Mathf.Lerp(aura, .86f, contact);
s.Aura.color = new Color(hue.r, hue.g, hue.b, alpha * aura);
```

В `tests/TranceAstralChecks.cs` заменить три строки объявления `pulse`, проверки на null и локальной функции (вместе с переносами до следующего `check(Contact(-1f)...`) на `float Contact(float t) => TranceAstral2DLayout.Contact(t);`. Тест границ оставить. `G` → зелёный. Физический радиус, `Position`, `Scale` и проверка двойного клика не зависят от визуального масштаба. Подтверждается контакт, **не** успешная покупка: замок, цвет состояния и результат сервиса остаются авторитетными. При разрешении:

```bash
git commit --only -m "Give trance seals a short press response without changing hit geometry" -- src/UI/Trance/TranceAstral2DView.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## Проверка и приёмка

### 5.1. Сборка и развёртывание (3 мин)

```bash
G && pwsh -NoProfile -File ./build-test.ps1 -Configuration Release
git status --short --branch
```

Ожидание: обе фокусные группы проходят, нет новых предупреждений; затем `SUCCESS: Test profile updated.` и путь к `UtilitySorcery.dll`. Это отдельная сборка: `build-test.ps1:43–62` сам тесты не запускает, ограничивает установку профилем Test и сверяет SHA-256. При отсутствии успешного сравнения не заявлять установку. Не менять дополнительные профили. В diff допустимы только `src/UI/SorceryUI.cs`, `src/UI/Trance/TranceAstral2DView.cs`, `src/UI/Trance/TranceAstralLayout.cs`, `src/UI/Trance/TranceFogWriting.cs`, `src/UI/Trance/TranceInfoPanelView.cs`, `tests/TranceAstralChecks.cs`, `tests/TranceAstralFunctionChecks.cs` и отдельно сам план. При коммитах вместо пустого рабочего diff проверить `git diff --check f98b2cb..HEAD` только если стартовали действительно на `f98b2cb`.

### 5.2. Проверка мышью, навигация (по 3–5 мин на размер)

Только в разрешённой игровой сессии, сначала 1920×1080, затем 1280×720 и 3440×1440, если доступны. В каждом случае:

- Вход: мир скрывается до появления корней, курсор свободен. Нажать на первую уже подсвеченную руну до завершения входа, сразу ПКМ: нет скачка к точке старта. Курсор на краю печати после остановки 3 с — подсветка не «дышит» вкл/выкл.
- 10 раз перейти A → B → Метка, каждый раз кликая по **открытой части** соседней руны с паузой больше 0,34 с. Норма: каждый переход одним щелчком, без пустой страницы и без действия. Быстро A → B → A: исчезающие дочерние узлы A не выбираются на B. В перекрытии нажать по центру дочернего знака — открыт он, не фон. На пустом месте ЛКМ и ПКМ сохраняют обычный возврат.
- Сменить две длинные карточки. С первого кадра читается новая, нет двух равноконтрастных заголовков. Держать мышь на нижней кнопке и на переключателе в области прокрутки 5 с — цель не смещается. Прокрутка той же карточки не скачет вверх при обновлении, новая карточка начинается сверху. Нажатие над панелью не подсвечивает и не выбирает руну за ней.

### 5.3. Проверка действий и обратной связи (по 3 мин на группу)

Использовать тестового персонажа и согласованные обратимые действия, не менять обычные сохранения и не тратить фрагменты ради проверки.

- ЛКМ по изученному модификатору только открывает описание; 2×ЛКМ переключает ровно один раз. Быстро два разных знака — нет активации чужого. Дважды нажать в исходной точке улетающей способности: при втором клике по пустоте срабатывает прежняя компенсация. Метка, замок и пустое место не стали покупкой. Сжатие видно в первом отображённом кадре принятого ЛКМ, при удержании не зацикливается. Не путать подтверждение контакта с успешной записью.
- Способность → 2×ЛКМ → слот: одиночный выбор слота не заменяет содержимое, двойной подтверждает. Пустой слот → 2×ЛКМ → изученная способность: одного щелчка по способности достаточно. Нажать закрытый слот, проверить отсутствие назначения. Отменить оба режима штатной кнопкой. Проверить снятие только выбранного дубликата. В режиме привязки клавиши ЛКМ не меняет прогрессию. Esc закрывает, повторный вход чистый.
- В режиме уменьшенных эффектов — только лёгкое изменение оттенка, без дополнительного сжатия и вспышки. Проверить обычный и доступный резервный рендер текста, если есть соответствующие тестовые среды; не удалять поставленный bundle для искусственного отказа. Сверить с 0.2: количество лишних щелчков, читаемость, субъективный отклик. Если игры, нужного режима или разрешения нет, явно перечислить непроверенные сценарии.

## Риски и решения

- **Не путать ощущение задержки с падением FPS.** Здесь нет замеров стоимости `Render`, `Snapshot`, очистки панели или работы тумана. Если щелчок всё ещё пропускает кадры, отдельно снять профиль `TryClick → Invoke → Render → ShowInfo`. Пул объектов, очереди ввода и кеш прогрессии в этот проход не входят.
- **Прямой переход и двойной клик.** На компактном экране фоновая руна может скрываться под активным знаком. Доступна только её неперекрытая часть. Не отдавать старой цели второй клик, если под мышью уже другая доступная цель. Если это мешает назначению на конкретной раскладке, записать разрешение, пару узлов и положение курсора, не расширять молча допуск двойного клика.
- **Атмосфера.** Камера, облака, нити, ауры и дрейф баланса остаются. В сравнении до/после сначала оценить доступность, потом силу сжатия. Если эффект слишком резкий, первое число для настройки — `.06f`, а не время ожидания ввода. Целевые времена — предложения для пробы, не установленные предпочтения игрока.
- **Отдельный вопрос после пробы:** нужен ли тихий звук контакта и для печатей? По умолчанию нет: панели уже озвучены, спам при наведении не нужен. Также отдельно согласовать, если захочется окончательно убрать перелёт выбранной руны в центр или менять жест назначения. Для выполнения этого плана ни звук, ни смена жестов не нужны.
