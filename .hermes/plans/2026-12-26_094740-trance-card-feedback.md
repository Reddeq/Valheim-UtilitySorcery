# Транс: отклик кнопок и настроек, выбор из слота и читаемые карточки

## Цель

Сделать интерактивные элементы карточек узнаваемыми при наведении и ощутимыми при нажатии, сохранив выбор способности двумя одиночными щелчками, световой отклик рун и быстрое появление текста.

## Как это должно ощущаться

### Кнопки и настройки карточек

**Наведение — за надписью проступает мягкая бирюзовая полоса тумана. Нажатие ЛКМ — эта же полоса сразу становится плотнее и глубже по цвету.** В покое фон прозрачный. Строка не прыгает, буквы остаются тёмными, нет рамки, масштабирования, вспышки всего экрана или нового звука. Подсветка означает «можно нажать», усиление — «нажал», а не «операция успешно записана».

- На кнопках действий, «Закрыть», «Отмена», смене режима детектора, покупке, включении модификатора и кнопках внутри прокрутки подсвечивать именно площадь кнопки.
- В настройках «Ясновидения» и видимости Метки реагирует вся строка, включая участок между флажком и надписью. Подложка одна. Не менять цвет и состояние самого флажка при наведении или зажатии.
- В переназначении клавиши подсвечивать только правое поле с текущей клавишей, не статическую надпись слева. Для полосы прокрутки менять только тон бегунка.
- Описания, числа, заголовки, разделители, счётчик, статус и отключённые элементы не подсвечивать. При удержании виден один устойчивый отклик; отпускание возвращает состояние по положению мыши либо показывает уже обновлённую карточку. Не ждать действия на отпускании, чтобы показать нажатие, и не выполнять само действие на нажатии.

### Назначение способности

**Один клик по пустому слоту → из его центра вниз расходятся руны изученных способностей → один клик по нужной → в слоте загорается её знак.** Метка и соседние слоты остаются на месте. Справа видна карточка уже заполненного слота с имеющимся сообщением об успехе. Веер начинает раскрываться в обработчике первого ЛКМ: не ждать окончания окна двойного клика, не показывать сначала «Пусто» и не раскрывать модификаторы. Можно сразу проверить результат или заняться следующим слотом.

«Раздвигается» трактуем как раскрытие веера из одной точки, а не растягивание круглой иконки. Сам слот остаётся видимым якорем. На примере среднего слота, вид спереди:

```text
                  Метка                         Метка
             /      |      \               /      |      \
           [1]     [○]     [3]            [1]     [Б]     [3]
                 ↙  ↓  ↘          →                ✧
               (А) (Б) (В)
```

Буквы и стрелки — только схема в плане, **не** новые элементы UI. Рядом с каждой руной не писать названия: использовать уже существующую подпись при наведении. Все варианты расходятся одновременно, без пружины, доворота, увеличения и сжатия. При нажатии светлеют глиф, ободок и ореол самой руны; не весь экран.

### Решения по границам

| Событие | Результат |
|---|---|
| ЛКМ по открытому пустому слоту при наличии вариантов | Сразу открыть веер, без записи и промежуточной карточки. Зарегистрированные изученные способности идут в порядке регистрации, в том числе уже назначенные в другие слоты. Единственный вариант тоже требует явного выбора. |
| Повторный клик в исходной точке (в том числе привычный двойной клик) | Не гасит и не перезапускает веер, ничего не назначает. В то же время целенаправленный клик по уже разделившейся миниатюре разрешён и до истечения 340 мс. |
| Нет изученных зарегистрированных способностей | Не открывать пустой веер, оставить существующую карточку «Пусто» с недоступной кнопкой. Никакой записи даже при повторном клике. |
| Кнопка назначения в карточке пустого слота, например после отмены | Альтернативный вход в тот же веер. Кнопка не нужна для обычного пути. |
| Клик по варианту | Одна попытка записи. Успех: убрать веер, оставить выбранным этот слот и подсветить его уже с новым глифом. Отказ: не показывать успех, при валидном слоте оставить веер и существующий статус ошибки. |
| Фоновая руна, соседний слот, промежуток между вариантами, клик до разделения целей | Пока открыт веер, не выбирать и не закрывать ничего. Не пропускать событие в обычную навигацию. |
| ПКМ или существующая «Отмена» | Свернуть только веер, вернуться к карточке исходного слота без записи. Следующая ПКМ — штатный возврат. Esc и закрытие — штатный выход. |
| Занятый или закрытый слот | ЛКМ показывает его прежнюю карточку, 2×ЛКМ по занятому по-прежнему очищает только его, закрытый не назначается. |
| Уже выбран путь «способность → слот» (`assigningAbility != null`) | Не открывать веер поверх обратного назначения. Сохранить существующий выбор и двойное подтверждение назначения/замены, даже если цель пуста. |

**Единый план вместо предыдущих редакций.** За основу взят `.hermes/plans/2026-12-26_094315-trance-single-click-slot-fan.md`, его отдельно выполнять не надо. Новое требование — раздел 6; разделы 1–5 сохраняют ранее согласованные изменения. Не менять фоновую навигацию, дрейф, полёт обычных рун, параллакс, размеры кнопок, звук или общие пороги ввода. У видимости Метки сделать единой целью уже существующую строку, включая промежуток между галочкой и надписью. Не добавлять масштабирование при нажатии, тряску, шейдеры или видимые игровые тексты. Не редактировать переводы, прогрессию, формат сохранения, конфиги и камеру.

## Контекст для исполнителя

- База: `D:/Projects/Valheim/UtilitySorcery`, локальный `main`, `f98b2cb`. Предыдущие планы — неотслеживаемые файлы; не менять и не включать их в коммиты. Проверено чтением кода, не игровой сессией.
- `src/UI/Trance/TranceInfoPanelView.cs:115–132,178–214` — через `ActionButton` проходят нижние действия, кнопки внутри текста, кнопка закрытия и поля клавиш. Сейчас `targetGraphic` указывает на уже тёмные чернила `TranceFogWriting.AccentInk`, а смена оттенка растянута на 0,17 с. В `PerceptionToggle:215–233` тонируется `hit.color = Color.clear`, в `VisibilityToggle:235–256` — прозрачный `box`. Умножение цвета на нулевую альфу не даёт видимого фона. `Toggle.graphic` — отдельная галочка; не использовать её для наведения.
- `src/UI/Trance/TranceWidgets.cs:33–80` — `Text` участвует в попаданиях, но не всякий текст является командой. `Button` уже создаёт корневой `Image`, выставляет `interactable`, `Navigation.Mode.None`, ставит `ButtonSfx` до callback. Не переписывать фабрику, `TranceFogWriting.Register`, `SorceryUI.Invoke` и `UpdateKeyBinding` ради подсветки. `Begin` может деактивировать или увести в неинтерактивный слой элементы в том же кадре после клика.
- Проверено чтением установленной `UnityEngine.UI.dll` (`ValheimManagedPath` из `Build.local.props`): у `Selectable` есть `Transition.ColorTint`, `targetGraphic`, `colors`, состояния Disabled → Pressed → Selected → Highlighted → Normal в порядке приоритета. ЛКМ меняет `Pressed` уже в `OnPointerDown`; `StartColorTween` учитывает альфу и работает независимо от масштаба времени. `Toggle.PlayEffect` меняет `graphic`, а не `targetGraphic`. Это проверка API, не рендера в игре.
- `assets/ui/trance/effects/glow.png` — существующий белый ореол 256×256 с прозрачным краем и альфой 104/255 в центре (проверено по пикселям). Его уже получает `TranceAssetRegistry.Get` для счётчика. Растянуть на размер строки, без генерации текстуры. При отсутствии ресурса использовать слабую однотонную заливку на том же `Image`, а не непрозрачный прямоугольник. `buttons/action.png` не использовать.
- `src/UI/SorceryUI.cs:152–175,198–301,359–373,436–463,585–642`: `assigningSlot` уже хранит целевой ID. Сейчас оба входа в выбор вызывают `astral.Back()`, затем `TranceAstral2DView.TryClick` переключает группу **до** того, как `SelectAstralNode` распознаёт назначение. После записи снова вызывается `Back()`. Это объясняет неоднозначность интерфейса; код не доказывает, что запись теряется. `Invoke` уже ограничивает число действий за кадр и вызывает `Render` после действия. Сейчас `Update` при первом щелчке сразу вызывает `SelectAstralNode`, а при втором — `ActivateAstralNode`. Использовать первый путь для открытия; из второго убрать только взведение назначения по пустой печати. Сам детектор двойного клика менять не надо.
- `src/UI/Trance/TranceAstralLayout.cs:54–99` собирает узлы в порядке `AbilityRegistry.OrderedIds`. `SlotNumber` — номер для человека, `Slot` — сохранённый ID или отрицательная заглушка. `AssignedAbility` — оформление, не идентификатор слота. `src/Plugin.cs:116–146` регистрирует три обычных и до двух отладочных способностей. `src/Progression/SorceryProgression.cs:9,197–203` допускает три слота и дубли способностей. `Assign` умеет заменять занятое содержимое, поэтому пути из пустого слота нужна повторная проверка перед записью.
- `src/Progression/ProgressionService.cs:89–92` оставляет проверку владельца, регистрации и права записи за сервисом; `src/Progression/SorceryPersistence.cs:136–166` коммитит копию и синхронно уведомляет `Changed`. Не писать в `Snapshot` и не вводить вторую систему сохранения. Итоговый вид берётся из свежего `Render → Sync → RefreshSeal`, не из оптимистической подстановки спрайта.
- `src/UI/Trance/TranceAstral2DView.cs:125–165,183–235,237–253,388–510` — существующий Canvas, спрайты, ручная проверка попаданий, подписи и двойной клик. `src/UI/Trance/TranceInfoPanelView.cs:134–151` вызывает `Pulse()` на смене ключа; `src/UI/Trance/TranceFogWriting.cs:15–18,264–341` сейчас даёт 0,12 с паузы и 1,65 с проявления. Ускорять именно переключение карточек, не менять первоначальное погружение.
- Существующие токены `TranceChooseAbility`, `TranceSlotTitle`, `TranceAssigned`, `TranceCancel`, `ProgressionUnavailable` достаточны (`src/Localization/SorceryLocalizationKeys.cs`, `Translations/Russian/ui.json:28,36–40,64`). Не показывать `target.id` вместо номера позиции.

## Архитектура

В `TranceInfoPanelView` использовать штатный `Selectable.ColorTint` для фонового `Image` каждой команды и переключателя, не привязывать подсветку к тексту или галочке; бегунку дать свои состояния на его `handle`. Для назначения `SorceryUI.SelectAstralNode` перед обычным `Select` открывает веер только для свободного сохранённого слота без обратного назначения, а `ProgressionService.AssignSlot` записывает выбор только после клика по варианту. `TranceAstral2DView` рисует копии печатей у `assigningSlot` и перехватывает выбор до навигации; правила и геометрия веера остаются в `TranceSlotFan`, свет рун — в их существующих `Image`, быстрые чернила — в `TranceFogWriting`.

## Порядок выполнения и проверки

Каждый подпункт — 2–5 минут активной работы без ожидания сборки. R — написать тест и увидеть именно указанный RED; G — минимальная реализация и повтор. Кодовые блоки ниже — вставки или полные замены между указанными якорями. Проверки в `tests/TranceAstralChecks.cs` вставлять в `Run`, а не в `DischargeShapes`. Для проверок IL в `tests/TranceAstralFunctionChecks.cs` использовать существующие `Method` и `Calls` внутри `Run`, вставлять перед комментарием `// Unity reference versions`. Новые методы нельзя передавать в `Method` на RED до проверки их наличия: там `.Single()`. Тесты `tests/TranceInfoPanelChecks.cs` используют `SingleOrDefault`.

### 0. База (3 мин)

В Git Bash из корня:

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
G
```

Ожидание: правильный корень, локальный SDK и `pwsh`, две сводки `Passed N checks.`, код 0, пустой `git diff --check`. Записать реальные N и исходные предупреждения. Не считать ошибки зависимостей/компиляции ожидаемым RED. При другой базе перечитать целевые методы, не делать `git pull` автоматически. Если функции не сохранились между запусками терминала — повторить определения. Переключатели независимы (`tests/Program.cs:40–45`); `Check` бросает `FAIL: …` на первом провале. Между R и G не деплоить. `G` далее всегда означает именно эту команду и эти критерии.

**Коммиты только при явно полученном разрешении на этапе исполнения.** После каждого зелёного цикла выполнить `git diff --stat` и `git diff --check`, просмотреть diff затронутых файлов. Приведённые команды коммита — для чистых от чужих правок файлов. Без разрешения пропустить `git add`/`git commit`, сохранить те же контрольные точки по diff. План, локальные настройки и артефакты не включать. Не запускать Valheim без отдельной просьбы.

## 1. Карточка читается при выборе, а не через 1,77 с

### 1.R. Зафиксировать новый и прежний режимы (3 мин)

В `tests/TranceAstralChecks.cs` **сохранить** проверку `ghost text has a bounded slow reveal` для первоначального входа. За ней вставить:

```csharp
var pageCurve = typeof(TranceFogWriting).GetMethod("PageInk",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
check(pageCurve != null, "navigation has a distinct immediate ink curve");
float Ink(float t, bool old) => (float)pageCurve.Invoke(null, new object[] { t, old });
check(Ink(0f, false) >= .95f && Ink(.06f, false) > Ink(0f, false) &&
    Ink(.12f, false) == 1f && Ink(0f, true) <= .10f &&
    Ink(.04f, true) > 0f && Ink(.08f, true) == 0f,
    "new text is readable immediately and old text fades within 80 ms");
```

В `tests/TranceAstralFunctionChecks.cs`:

```csharp
check(Calls(Method("TranceFogWriting", "Pulse"), "TranceFogWriting", "PageInk") &&
    Calls(Method("TranceFogWriting", "CaptureOutgoing"), "TranceFogWriting", "FadeOutgoing") &&
    Calls(Method("TranceFogWriting", "Update"), "TranceFogWriting", "FadeOutgoing"),
    "neither the incoming nor the outgoing page flashes the wrong opacity");
```

`A` → `FAIL: navigation has a distinct immediate ink curve`.

### 1.G1. Развести первое появление и выбор (3 мин)

В `src/UI/Trance/TranceFogWriting.cs` после `private bool disposed, entryStarted;` добавить `private bool changingPage;`. Старые `Revealed`, `RevealDelay`, `RevealSeconds` оставить. Заменить `Pulse()` целиком:

```csharp
internal static float PageInk(float elapsed, bool outgoing) => outgoing
    ? .10f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .08f)))
    : Mathf.SmoothStep(.96f, 1f, Mathf.Clamp01(elapsed / .12f));

internal void Pulse(bool page = true)
{
    changingPage = page && entryStarted;
    started = Time.unscaledTime;
    reveal = changingPage ? PageInk(0f, false) : 0f;
    ApplyReveal();
}
```

В `SetEntryOpacity`, сразу после `entryStarted = true;`, заменить `Pulse();` на `Pulse(false);`. В `Update()` заменить `float next = Revealed(Time.unscaledTime - started);` на:

```csharp
float elapsed = Time.unscaledTime - started;
float next = changingPage ? PageInk(elapsed, false) : Revealed(elapsed);
```

`TranceInfoPanelView.Begin` продолжает вызывать `Pulse()` только при смене ключа. `A` → числовые тесты проходят, ещё красный `FAIL: neither the incoming nor the outgoing page flashes the wrong opacity`.

### 1.G2. Не перекрывать новый текст прежней карточкой (3 мин)

В `src/UI/Trance/TranceFogWriting.cs` непосредственно перед `ClearOutgoing` добавить:

```csharp
private void FadeOutgoing(float elapsed)
{
    float opacity = PageInk(elapsed, true);
    if (outgoingDetailsGroup) outgoingDetailsGroup.alpha = opacity;
    if (outgoingActionsGroup) outgoingActionsGroup.alpha = opacity;
    if (opacity <= .001f) ClearOutgoing();
}
```

В самом конце `CaptureOutgoing()` после `outgoingMaterial.SetFloat(revealId, 1f);` добавить `FadeOutgoing(0f);` **вне** `if (outgoingMaterial)`. В `Update()` заменить весь старый блок `if (outgoingAt >= 0f) { … }` до расчёта `elapsed` на `if (outgoingAt >= 0f) FadeOutgoing(Time.unscaledTime - outgoingAt);`. Оставить выходной материал с `_Reveal = 1`, а альфу старой страницы менять через группу в обоих путях. Сохранить неинтерактивность старого слоя, `entryOpacity`, проверку `.98f`, `Drift` и все параметры движения. Из `ApplyReveal` убрать только устаревшие две строки комментария про ожидание 1,65 с. В тесте заменить от `var pageCurve =` до конца объявления `Ink` на `float Ink(float t, bool old) => TranceFogWriting.PageInk(t, old);`, саму проверку границ оставить.

`G` → зелёный. При разрешении:

```bash
git commit --only -m "Make trance page changes readable on the first frame" -- src/UI/Trance/TranceFogWriting.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 2. Вспышка самой руны, без сжатия

### 2.R. Красный тест на один затухающий световой импульс (3 мин)

В `tests/TranceAstralChecks.cs` после проверки `Double-click: bounded unscaled time…`:

```csharp
var flashMethod = typeof(TranceAstral2DLayout).GetMethod("Flash",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
check(flashMethod != null, "runes have a local light impulse");
float Flash(float t, bool reduced = false) =>
    (float)flashMethod.Invoke(null, new object[] { t, reduced });
check(Flash(-1f) == 0f && Flash(0f) == 1f && Flash(.08f) > 0f &&
    Flash(.08f) < 1f && Flash(.16f) == 0f && Flash(1f) == 0f &&
    Flash(0f, true) > 0f && Flash(0f, true) <= .25f,
    "one immediate light impulse decays without a rebound and respects reduced effects");
```

В `tests/TranceAstralFunctionChecks.cs`:

```csharp
var lights = Method("TranceAstral2DView", "UpdateHighlights");
check(Calls(lights, "TranceAstral2DLayout", "Flash") &&
    Calls(lights, "LocalPresentationSettings", "get_Reduced") &&
    Calls(Method("TranceAstral2DView", "TryClick"), "TranceAstral2DView", "Light") &&
    !Calls(lights, "Transform", "set_localScale") &&
    !Calls(lights, "RectTransform", "set_anchoredPosition"),
    "rune click changes light only, not scale or position");
```

`A` → `FAIL: runes have a local light impulse`.

### 2.G1. Запомнить время реального попадания (4 мин)

В `src/UI/Trance/TranceAstral2DView.cs` внутри `TranceAstral2DLayout` перед комментарием `// The selected hotbar slot`:

```csharp
internal static float Flash(float elapsed, bool reduced) => elapsed < 0f ? 0f :
    (reduced ? .20f : 1f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .16f)));
```

В `Seal` добавить `internal float LitAt = float.NegativeInfinity;`. Рядом с `lastClickTime` добавить `private int lastClickIndex = -1;`. В первом `if (!same)` внутри `Sync` до уничтожения старых печатей:

```csharp
lastClickKey = null;
lastClickIndex = hovered = -1;
```

Перед `TryClick` вставить:

```csharp
private void Light(int index)
{
    if (index >= 0 && index < seals.Count) seals[index].LitAt = Time.unscaledTime;
}
```

В `TryClick` перед `doubleClick = true;` поставить `Light(node == null ? lastClickIndex : hovered);`, чтобы сработала и штатная компенсация уехавшей способности. Перед `lastClickKey = currentKey;` обычного клика, **после** выхода по пустоте, поставить:

```csharp
lastClickIndex = hovered;
Light(hovered);
```

Не сбрасывать `LitAt` в `RefreshSeal` или на обычном `Sync`. `A` → числовая проверка зелёная, `FAIL: rune click changes light only, not scale or position`.

### 2.G2. Подсветить существующий ободок и знак (3 мин)

В `src/UI/Trance/TranceAstral2DView.cs`, в `UpdateHighlights` перед циклом добавить:

```csharp
float now = Time.unscaledTime;
bool reduced = ReddeqsUtilitySorcery.Core.LocalPresentationSettings.Reduced;
```

Заменить участок от `var hue = Color.Lerp(s.Hue, …` до **перед** `s.Rim.color =`:

```csharp
float light = TranceAstral2DLayout.Flash(now - s.LitAt, reduced);
var hue = Color.Lerp(s.Hue, Color.white, (hover ? .28f : .06f) + .36f * light);
float alpha = s.Alpha;
float aura = hover ? .7f : chosen ? .42f :
    activeModifier ? .35f + .06f * Mathf.Sin(now * 2.1f + i) : .16f;
s.Aura.color = new Color(hue.r, hue.g, hue.b,
    alpha * Mathf.Lerp(aura, .94f, light));
```

Существующие `Rim`, `Rune`, `Socket`, `Lock` оставить ниже. Не трогать `UpdateVisuals` и `HoverRune` в этом цикле. В `tests/TranceAstralChecks.cs` заменить рефлексию от `var flashMethod` до конца локальной функции `Flash` на `float Flash(float t, bool reduced = false) => TranceAstral2DLayout.Flash(t, reduced);`. `G` → зелёный.

```bash
git commit --only -m "Light the clicked trance seal without deforming it" -- src/UI/Trance/TranceAstral2DView.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 3. Из какого слота и что можно выбрать

### 3.R. Положительные ID, дубли и нулевой список (3 мин)

В `tests/TranceInfoPanelChecks.cs`, в `Run` после `var mark = Method("SorceryUI", "RenderMark");`:

```csharp
check(Calls(Method("SorceryUI", "RenderSlot"), "TranceSlotFan", "CanOpen") &&
    Calls(Method("SorceryUI", "Render"), "TranceSlotFan", "CanOpen") &&
    Calls(Method("SorceryUI", "AssignChosenAbility"), "TranceSlotFan", "Number"),
    "Trance fan rechecks a real empty slot and rejects an empty selection list");
```

`P` → `FAIL: Trance fan rechecks a real empty slot and rejects an empty selection list`. После этого, до реализации, в конце `Run` после проверки `unknown ability and missing target…` вставить тесты ниже. Чтобы RED оставался исполнимым до появления класса, сначала использовать рефлексию:

```csharp
var fanType = typeof(TranceLayout).Assembly.GetType("ReddeqsUtilitySorcery.UI.TranceSlotFan");
check(fanType != null, "slot fan exposes its eligibility rules");
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
var book = new ReddeqsUtilitySorcery.Abilities.AbilityRegistry(_ => { });
var sight = new ReddeqsUtilitySorcery.Abilities.Clairvoyance.ClairvoyanceAbility();
book.Register(sight);
var state = new PlayerSorceryData();
state.slots.Add(new AbilitySlotState { id = 7, abilityId = sight.Definition.Id });
state.slots.Add(new AbilitySlotState { id = 42 });
int Number(int id) => (int)fanType.GetMethod("Number", flags).Invoke(null, new object[] { state, id });
bool Can(int id, string fromAbility = null) => (bool)fanType.GetMethod("CanOpen", flags)
    .Invoke(null, new object[] { book, state, id, fromAbility });
check(Number(42) == 2 && Number(7) == 0 && Number(-2) == 0 && Number(99) == 0 && !Can(42),
    "locked, occupied, missing and no-choice cases cannot arm a fan");
state.learnedAbilities.Add(new LearnedAbilityState { id = "unknown-to-registry" });
check(!Can(42), "unregistered save entries are not choices");
state.learnedAbilities.Add(new LearnedAbilityState { id = sight.Definition.Id });
var untouched = SorceryDataCodec.Serialize(state);
check(Can(42) && !Can(7), "a learned ability can be reused in a second slot");
check(!Can(42, sight.Definition.Id) && !Can(-2) && !Can(99) &&
    SorceryDataCodec.Serialize(state) == untouched,
    "checking a first click never writes or hijacks ability-first assignment");
state.slots[1].abilityId = sight.Definition.Id;
check(!Can(42), "a slot filled during picking cannot be overwritten by the fan");
```

Для наблюдения второго RED поместить первую IL-проверку **после** этого блока, не дублировать. `P` → `FAIL: slot fan exposes its eligibility rules`.

### 3.G1. Правила допуска (3 мин)

Создать `src/UI/Trance/TranceSlotFan.cs` (подхватит `src/**/*.cs` в `ReddeqsUtilitySorcery.csproj:25`):

```csharp
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class TranceSlotFan
    {
        // Zero means this saved ID cannot be filled by the empty-slot picker.
        internal static int Number(PlayerSorceryData data, int id)
        {
            if (data == null || id <= 0) return 0;
            for (int i = 0; i < data.slots.Count; i++)
                if (data.slots[i].id == id)
                    return data.slots[i].abilityId == null ? i + 1 : 0;
            return 0;
        }

        internal static bool CanOpen(AbilityRegistry registry, PlayerSorceryData data,
            int id, string fromAbility = null)
        {
            if (fromAbility != null || Number(data, id) == 0) return false;
            foreach (var key in registry.OrderedIds)
                if (SorceryProgression.FindAbility(data, key) != null) return true;
            return false;
        }
    }
}
```

В `tests/TranceInfoPanelChecks.cs` убрать три строки от `var fanType` до `var flags` включительно и заменить локальные `Number` и `Can`:

```csharp
int Number(int id) => TranceSlotFan.Number(state, id);
bool Can(int id, string fromAbility = null) => TranceSlotFan.CanOpen(book, state, id, fromAbility);
```

`P` → тесты данных зелёные, остаётся красная проверка подключения `Trance fan rechecks…`.

### 3.G2. Проверить доступность кнопки и валидность назначения (4 мин)

В `src/UI/SorceryUI.cs:456–462` в `RenderSlot` у существующей кнопки назначения пустого слота заменить завершающую строку `});` на:

```csharp
}, TranceSlotFan.CanOpen(registry, data, slot.id, assigningAbility));
```

Это только проверка доступности. До подключения отрисовки в шаге 5 не переносить обработку ввода. В 5.G2 заменить этот `else` и обработчик кнопки общим входом. Не менять кнопку очистки занятого слота.

В `Render` вместо проверки `if (assigningSlot.HasValue && !data.slots.Exists(...)) assigningSlot = null;`:

```csharp
if (assigningSlot.HasValue && !TranceSlotFan.CanOpen(registry, data, assigningSlot.Value))
{
    assigningSlot = null;
    status = null;
    astralHasSelection = slotPage.HasValue || astral?.HasExpandedGroup == true;
}
```

В `ShowInfo` заменить только выражение `SorceryLocalizationKeys.UI.TranceSlotTitle, assigningSlot.Value` на `SorceryLocalizationKeys.UI.TranceSlotTitle, TranceSlotFan.Number(data, assigningSlot.Value)`. В `AssignChosenAbility` после `var target = assigningSlot.Value;`, до записи:

```csharp
if (TranceSlotFan.Number(data, target) == 0 || !registry.TryGet(ability, out _))
{
    status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
    return true;
}
```

`G` → зелёный. Не менять `ProgressionService.AssignSlot` для остальных путей. При разрешении новый файл сначала проиндексировать:

```bash
git add -- src/UI/Trance/TranceSlotFan.cs
git commit --only -m "Validate empty trance slot selection by saved ID and learned choices" -- src/UI/Trance/TranceSlotFan.cs src/UI/SorceryUI.cs tests/TranceInfoPanelChecks.cs
```

## 4. Веер из одной точки: геометрия, отображение и наведение

### 4.R1. Проверка выезда и разных размеров (4 мин)

В `tests/TranceAstralChecks.cs` после создания `nodes` перед `check(TranceAstralLayout.IsRoot(nodes[0])`:

```csharp
var offsetMethod = typeof(TranceSlotFan).GetMethod("Offset",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
check(offsetMethod != null, "slot choices slide from the same origin");
Vector2 FanOffset(int i, int count, float scale, float progress) =>
    (Vector2)offsetMethod.Invoke(null, new object[] { i, count, scale, progress });
foreach (var canvas in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(3440, 1440) })
{
    float unit = TranceAstral2DLayout.Scale(canvas);
    float half = canvas.x * .5f + TranceAstral2DLayout.FieldCenter(canvas);
    float fanScale = Mathf.Min(1f, canvas.y / 960f);
    float radius = 34f * fanScale;
    for (int n = 1; n <= 5; n++)
    for (int side = -1; side <= 1; side++)
    {
        var anchor = new Vector2(side * (178f * .85f * unit + 25f),
            -(20f + .74f * 178f) * unit - 28f);
        for (int i = 0; i < n; i++)
        {
            var end = FanOffset(i, n, fanScale, 1f);
            var p = anchor + end;
            check(FanOffset(i, n, fanScale, 0f).sqrMagnitude == 0f &&
                Mathf.Abs(p.x) + radius < half && p.y - radius > -.39f * canvas.y + 21f &&
                -end.y > 36f + radius,
                "fan clears its slot, caption, dock and field edges");
            if (i > 0)
                check((FanOffset(i, n, fanScale, .84f) - FanOffset(i - 1, n, fanScale, .84f))
                    .sqrMagnitude > 4f * radius * radius, "fan targets separate before clicks are allowed");
        }
    }
}
```

`A` → `FAIL: slot choices slide from the same origin`. Значения 25/28 — запас на существующее движение слота, 21 — половина высоты подписи, а не новые координаты размещения.

### 4.G1. Одна дуга под выбранным слотом (3 мин)

В `src/UI/Trance/TranceSlotFan.cs` внутри класса после `CanOpen`:

```csharp
internal static float Scale(Vector2 size, int count)
{
    float half = size.x * .5f + TranceAstral2DLayout.FieldCenter(size);
    float edge = 178f * .85f * TranceAstral2DLayout.Scale(size) + 25f;
    float fit = Mathf.Max(0f, half - edge - 8f) / (44f * Mathf.Max(0, count - 1) + 34f);
    return Mathf.Min(Mathf.Min(1f, size.y / 960f), fit);
}

internal static Vector2 Offset(int index, int count, float scale, float progress)
{
    float column = index - (count - 1) * .5f;
    float arc = count > 1 ? 2f * column / (count - 1) : 0f;
    float drop = Mathf.Max(46f + 34f * scale, 104f * scale);
    return new Vector2(88f * column * scale, -drop - 12f * scale * (1f - arc * arc))
        * Mathf.Clamp01(progress);
}
```

В `tests/TranceAstralChecks.cs` вместо рефлексии с `offsetMethod` и локальной функцией поставить:

```csharp
Vector2 FanOffset(int i, int count, float scale, float progress) =>
    TranceSlotFan.Offset(i, count, scale, progress);
```

Перенести определения `fanScale` и `radius` в начало тела цикла `side`, заменить их на `float fanScale = TranceSlotFan.Scale(canvas, n);` и `float radius = 34f * fanScale;`. `A` → `Passed N checks.`. Не подключать пока клики к ещё не отрисованным целям.

### 4.R2. Показывать только настоящие варианты и не выбирать пересекающиеся значки (3 мин)

В `tests/TranceAstralChecks.cs` перед `var editedState =`:

```csharp
var hitMethod = typeof(TranceSlotFan).GetMethod("Hit",
    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
check(hitMethod != null, "fan hit testing waits for distinct targets");
bool FanHit(float t, float x) => (bool)hitMethod.Invoke(null,
    new object[] { new Vector2(x, 0f), 1f, t });
check(!FanHit(0f, 0f) && !FanHit(.10f, 0f) && FanHit(.15f, 0f) &&
    FanHit(.20f, 34f) && !FanHit(.20f, 35f), "fan hit follows the visible disc, not its aura");
```

В `tests/TranceAstralFunctionChecks.cs`:

```csharp
check(Calls(Method("TranceAstral2DView", "Sync"), "TranceAstral2DView", "SyncFan") &&
    Calls(Method("TranceAstral2DView", "Tick"), "TranceAstral2DView", "PositionFan") &&
    Calls(Method("TranceAstral2DView", "HoverRune"), "TranceAstral2DView", "HoverFan"),
    "trance fan uses live slot geometry and captures hover before the background");
```

`A` → `FAIL: fan hit testing waits for distinct targets`.

### 4.G2. Правила попадания и отбора (3 мин)

В `src/UI/Trance/TranceSlotFan.cs` внутри класса:

```csharp
internal static bool IsChoice(TranceAstralNode node) =>
    node != null && node.Kind == TranceAstralKind.Ability && node.Learned;

internal static float Travel(float elapsed) =>
    Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .20f));

internal static bool Hit(Vector2 delta, float scale, float elapsed)
{
    float radius = 34f * scale;
    return radius > 0f && Travel(elapsed) >= .84f && delta.sqrMagnitude <= radius * radius;
}
```

В `tests/TranceAstralChecks.cs` заменить участок от `var hitMethod` до конца функции `FanHit` на:

```csharp
bool FanHit(float t, float x) => TranceSlotFan.Hit(new Vector2(x, 0f), 1f, t);
var unknownRoot = new TranceAstralNode(TranceAstralKind.Ability, "locked", null, null,
    0, "locked", 0f, 0f, 112f, false, false);
check(TranceSlotFan.IsChoice(nodes[1]) && !TranceSlotFan.IsChoice(nodes[0]) &&
    !TranceSlotFan.IsChoice(nodes[2]) && !TranceSlotFan.IsChoice(nodes[3]) &&
    !TranceSlotFan.IsChoice(unknownRoot), "only learned ability roots enter the slot fan");
```

`A` → проверки отбора и попадания проходят, остался `FAIL: trance fan uses live slot geometry and captures hover before the background`.

### 4.G2a. Проверить привычный повтор на якоре и быстрый выбор (2 мин)

В `tests/TranceAstralChecks.cs` сразу после `fan hit follows the visible disc, not its aura` добавить регрессию. Вход — первый ЛКМ на якоре. Проверяем, что второй на том же месте не попадает ни в одну печать, а намеренный быстрый выбор доступен до конца обычного интервала двойного клика. Переиспользовать методы из 4.G1 и 4.G2; проверка уточняет контракт, уже покрытый красным тестом 4.R2.

```csharp
foreach (float elapsed in new[] { .05f, .15f, .20f, .33f })
for (int count = 1; count <= 5; count++)
for (int i = 0; i < count; i++)
{
    float scale = TranceSlotFan.Scale(new Vector2(1280f, 720f), count);
    var delta = TranceSlotFan.Offset(i, count, scale, TranceSlotFan.Travel(elapsed));
    check(!TranceSlotFan.Hit(-delta, scale, elapsed),
        "repeat on the empty slot cannot choose a sliding rune");
    if (elapsed >= .15f)
        check(TranceSlotFan.Hit(Vector2.zero, scale, elapsed),
            "a deliberate choice need not wait for the double-click timeout");
}
```

`A` → эти проверки зелёные, ещё `FAIL: trance fan uses live slot geometry and captures hover before the background`.

### 4.G3. Переиспользовать визуальные копии, не менять исходные узлы (5 мин)

В `src/UI/Trance/TranceAstral2DView.cs` рядом с `seals` добавить поля:

```csharp
private readonly List<int> fanNodes = new List<int>();
private readonly List<Seal> fanCopies = new List<Seal>();
private int fanAnchor = -1;
private int? fanId;
private float fanStarted, fanScale;
```

В `Sync` добавить **последний** параметр `int? picking = null` (временно необязательный до шага 5). После `if (!same) UpdateVisuals();` до `UpdateHighlights();` поставить `SyncFan(registry, picking, !same);`. Перед `HoverRune()` вставить:

```csharp
private void SyncFan(AbilityRegistry registry, int? picking, bool rebuilt)
{
    if (!picking.HasValue && !fanId.HasValue) return;
    bool reset = rebuilt || picking != fanId;
    fanId = picking;
    fanAnchor = -1;
    fanNodes.Clear();
    if (picking.HasValue)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Kind == TranceAstralKind.Slot && node.Slot == picking && node.Learned)
                fanAnchor = i;
            if (TranceSlotFan.IsChoice(node)) fanNodes.Add(i);
        }
    }
    if (fanAnchor < 0) fanNodes.Clear();
    for (int i = 0; i < fanNodes.Count; i++)
    {
        var node = nodes[fanNodes[i]];
        if (i == fanCopies.Count) fanCopies.Add(CreateSeal(node));
        var copy = fanCopies[i];
        copy.Rect.SetAsLastSibling();
        RefreshSeal(copy, node, registry);
    }
    for (int i = fanNodes.Count; i < fanCopies.Count; i++)
        fanCopies[i].Rect.gameObject.SetActive(false);
    hovered = -1;
    lastClickKey = null;
    lastClickIndex = -1;
    if (reset) fanStarted = Time.unscaledTime;
    PositionFan();
}
```

Копии не входят в `nodes`, `seals` или `DrawTethers`; их родитель — тот же `root`, который уничтожается вместе с overlay. На смене локализации обновить спрайты, но не перезапускать выезд. Довести до 4.G4 перед компиляцией, пока нет `PositionFan`.

### 4.G4. Перемещать копии из актуального центра слота (4 мин)

В том же файле рядом с `SyncFan`:

```csharp
private void PositionFan()
{
    if (fanAnchor < 0) return;
    var source = seals[fanAnchor];
    float progress = TranceSlotFan.Travel(Time.unscaledTime - fanStarted);
    fanScale = TranceSlotFan.Scale(size, fanNodes.Count);
    for (int i = 0; i < fanNodes.Count; i++)
    {
        var copy = fanCopies[i];
        copy.Position = source.Position + TranceSlotFan.Offset(i, fanNodes.Count, fanScale, progress);
        copy.Scale = 68f * fanScale / copy.Rect.sizeDelta.x;
        copy.Alpha = source.Alpha * progress;
        bool visible = source.Rect.gameObject.activeSelf && copy.Alpha > .01f;
        if (copy.Rect.gameObject.activeSelf != visible) copy.Rect.gameObject.SetActive(visible);
        if (!visible) continue;
        copy.Rect.anchoredPosition = copy.Position;
        copy.Rect.localScale = Vector3.one * copy.Scale;
    }
}

private int HoverFan(Vector2 mouse)
{
    float elapsed = Time.unscaledTime - fanStarted;
    for (int i = 0; i < fanNodes.Count; i++)
    {
        var copy = fanCopies[i];
        if (copy.Rect.gameObject.activeSelf && copy.Alpha >= .7f &&
            TranceSlotFan.Hit(mouse - copy.Position, fanScale, elapsed)) return fanNodes[i];
    }
    return -1;
}
```

В `Tick()` после `UpdateVisuals();` до расчёта `hovered` добавить `PositionFan();`. В `HoverRune()` непосредственно перед `float closest = float.MaxValue;` вставить `if (fanId.HasValue) return HoverFan(mouse);`. Возвращается индекс исходного узла **только** для получения `Name` и ID, а не для обычной навигации. `copy.Scale` постоянен при раскрытии, меняется лишь при изменении размеров экрана/числа вариантов. Это размер миниатюры, не эффект нажатия.

### 4.G5. Отделить подсветку миниатюры от большой руны (3 мин)

В `src/UI/Trance/TranceAstral2DView.cs` в `UpdateHighlights` вместо `bool hover = i == hovered;` поставить `bool hover = !fanId.HasValue && i == hovered;`. Сразу после обычного цикла внутри `UpdateHighlights`:

```csharp
for (int i = 0; i < fanNodes.Count; i++)
{
    var copy = fanCopies[i];
    if (!copy.Rect.gameObject.activeSelf) continue;
    bool hot = hovered == fanNodes[i];
    var hue = Color.Lerp(copy.Hue, Color.white, hot ? .32f : .06f);
    float a = copy.Alpha;
    copy.Aura.color = new Color(hue.r, hue.g, hue.b, a * (hot ? .78f : .30f));
    copy.Rim.color = copy.Rune.color = new Color(hue.r, hue.g, hue.b, a);
    copy.Socket.color = new Color(.82f, .79f, .77f, a * .82f);
}
```

`G` → две группы зелёные. До подключения в шаге 5 optional `picking` остаётся `null`, прежний интерфейс работает. Не деплоить промежуточную сборку.

```bash
git commit --only -m "Prepare a slot-anchored fan of learned rune copies and its hit testing" -- src/UI/Trance/TranceSlotFan.cs src/UI/Trance/TranceAstral2DView.cs tests/TranceAstralChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 5. Первый ЛКМ по пустому слоту открывает веер, первый ЛКМ по варианту назначает

### 5.R. Зафиксировать именно первый клик, а не только возможность открытия (4 мин)

В `tests/TranceInfoPanelChecks.cs` в `Run` **перед** проверкой `Trance: single-click ability fills…` добавить проверки. `Calls` здесь безопасен для отсутствующего метода. Условие `openAt < selectAt` исключает вариант, при котором сначала открывается пустая карточка:

```csharp
var selectOps = Method("SorceryUI", "SelectAstralNode").Body.Instructions.ToList();
int RouteIndex(string name) => selectOps.FindIndex(i => i.Operand is MethodReference call &&
    call.DeclaringType.Name == "SorceryUI" && call.Name == name);
int openAt = RouteIndex("BeginSlotAssignment");
int selectAt = RouteIndex("Select");
check(openAt >= 0 && openAt < selectAt && RouteIndex("AssignChosenAbility") >= 0 &&
    RouteIndex("AssignChosenAbility") < openAt &&
    !Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "BeginSlotAssignment") &&
    Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceSlotFan", "CanOpen") &&
    !Calls(Method("SorceryUI", "BeginSlotAssignment"), "ProgressionService", "AssignSlot"),
    "first empty-slot click opens the fan before selection without writing or waiting for a second click");
```

`P` → `FAIL: first empty-slot click opens the fan before selection without writing or waiting for a second click`. Сразу после этого теста вставить:

```csharp
check(Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceAstral2DView", "OpenMarkGroup") &&
    !Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceAstral2DView", "Back") &&
    !Calls(Method("SorceryUI", "SelectAstralNode"), "TranceAstral2DView", "Back") &&
    Calls(Method("SorceryUI", "AssignChosenAbility"), "TranceAstral2DView", "ConfirmSlot") &&
    Calls(Method("SorceryUI", "Update"), "SorceryUI", "CancelSlotAssignment") &&
    !Calls(Method("SorceryUI", "CancelSlotAssignment"), "ProgressionService", "AssignSlot"),
    "Trance fan keeps the Mark open on choice and cancels without a write");
```

Там же заменить старую составную проверку `tests/TranceInfoPanelChecks.cs:87–93` целиком, не оставлять утверждение `double-click slot still clears or arms assignment`:

```csharp
check(Calls(Method("SorceryUI", "RenderSlot"), "TranceInfoPanelView", "Action") &&
    Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "Select") &&
    Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "AssignChosenAbility") &&
    !Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "AssignChosenAbility") &&
    Calls(Method("SorceryUI", "ActivateAstralNode"), "ProgressionService", "AssignSlot") &&
    Calls(Method("SorceryUI", "AssignChosenAbility"), "ProgressionService", "AssignSlot"),
    "single clicks open and choose; double click still clears occupied slots or confirms ability-first assignment");
```

В `tests/TranceAstralFunctionChecks.cs`:

```csharp
var clickOps = Method("TranceAstral2DView", "TryClick").Body.Instructions;
int ClickCall(string name) => clickOps.ToList().FindIndex(i =>
    i.Operand is MethodReference call && call.Name == name);
check(ClickCall("TryFanChoice") >= 0 && ClickCall("TryFanChoice") < ClickCall("ClickKey") &&
    ClickCall("TryFanChoice") < ClickCall("Back") && ClickCall("TryFanChoice") < ClickCall("RootKey"),
    "slot choices bypass navigation and the ordinary double-click detector");
```

`P` → тот же первый RED про `first empty-slot click…`; `A` → `FAIL: slot choices bypass navigation and the ordinary double-click detector`. Успешные тесты на границы `IsDoubleClick` сохранить: два независимых одиночных клика не должны требовать паузы.

### 5.G1. Изолировать ввод и защитить от второго щелчка (5 мин)

В `src/UI/Trance/TranceAstral2DView.cs` рядом с `fanStarted` добавить:

```csharp
private float choiceAt = float.NegativeInfinity;
private Vector2 choicePosition;
```

Перед `TryClick` добавить:

```csharp
private bool TryFanChoice(Vector2 cursor, out string ability)
{
    ability = null;
    if (hovered < 0 || !fanNodes.Contains(hovered)) return false;
    ability = nodes[hovered].Ability;
    choiceAt = Time.unscaledTime;
    choicePosition = cursor;
    lastClickKey = null;
    return true;
}

internal void ConfirmSlot(int id)
{
    if (fanId == id) Light(fanAnchor);
}
```

В `TryClick` сразу после `if (!focus.ReadyForAim || !Application.isFocused) return false;` и **до** `var node = ...` вставить:

```csharp
var cursor = (Vector2)UnityEngine.Input.mousePosition;
if (IsDoubleClick(Time.unscaledTime - choiceAt,
    Vector2.Distance(cursor, choicePosition), true))
{
    choiceAt = float.NegativeInfinity;
    return false;
}
choiceAt = float.NegativeInfinity;
if (fanId.HasValue) return TryFanChoice(cursor, out ability);
```

Убрать прежнее объявление `var cursor = ...` после `var currentKey = ...`. Не дублировать. Остальные `out` уже инициализированы: `modifier = null`, `slot = null`, `doubleClick = false`. Этот фильтр поглощает только следующий близкий повтор по исчезнувшей миниатюре, не задерживает первый клик и не блокирует другой слот. В `SyncFan` перед `fanId = picking;` добавить `if (picking.HasValue && picking != fanId) choiceAt = float.NegativeInfinity;` — не стирать маркер на выходе. После `hovered = -1;` в `SyncFan` добавить `caption.text = "";`, чтобы имя старого варианта не оставалось до следующего кадра. `A` → зелёный; `P` пока красный. Важное различие: `choiceAt` устанавливается **только** при принятии варианта, не при открытии веера. На входе `SyncFan` уже сбрасывает `lastClickKey` и `hovered`, а `HoverFan` не отдаёт исходный слот. Поэтому второй клик на якоре безопасен, и блокировать весь ввод на 340 мс не нужно.

### 5.G2. Включить веер из обоих входов и возвращаться к слоту (4 мин)

В `src/UI/SorceryUI.cs:173` заменить вызов на:

```csharp
astral.Sync(registry, data, abilityPage, modifierPage, slotPage, assigningSlot);
```

В `src/UI/Trance/TranceAstral2DView.cs` сделать последний параметр `Sync` обязательным: `int? picking` без `= null`. В `src/UI/SorceryUI.cs` добавить оба метода перед `AssignChosenAbility`. `true` означает, что первый клик полностью обработан; `false` позволяет открыть обычную карточку. `OpenMarkGroup()` на уже раскрытой Метке не меняет `openedAt`.

```csharp
private bool BeginSlotAssignment(int id)
{
    var data = persistence.Snapshot(owner);
    if (!TranceSlotFan.CanOpen(registry, data, id, assigningAbility)) return false;
    abilityPage = modifierPage = status = null;
    assigningSlot = slotPage = id;
    astralHasSelection = true;
    astral?.OpenMarkGroup();
    return true;
}
```

В `RenderSlot` заменить весь `else` с кнопкой пустого слота из 3.G2. Оставить эту кнопку для карточки после отмены; не вводить дополнительный шаг на прямом пути:

```csharp
else
    info.Action(SorceryLocalizationKeys.UI.TranceAssign, () => BeginSlotAssignment(slot.id),
        TranceSlotFan.CanOpen(registry, data, slot.id, assigningAbility));
```

Второй метод для отмены:

```csharp
private void CancelSlotAssignment()
{
    if (!assigningSlot.HasValue) return;
    slotPage = assigningSlot;
    assigningSlot = null;
    abilityPage = modifierPage = status = null;
    astralHasSelection = true;
}
```

В `ShowInfo` заменить `info.Action(SorceryLocalizationKeys.UI.TranceCancel, () => assigningSlot = null);` на `info.Action(SorceryLocalizationKeys.UI.TranceCancel, CancelSlotAssignment);`. В `Update` в ветке ПКМ вместо `if (astral.Back())`:

```csharp
if (assigningSlot.HasValue) Invoke(CancelSlotAssignment);
else if (astral.Back())
```

Оставить блок со `Invoke(ReturnToMark)` только у `else if`. Не менять порядок `UpdateKeyBinding`, проверки фокуса, `info.ContainsPointer`, `Close` и `lastActionFrame`. Успех и отмена должны оставить `slotPage` положительным ID, `astralHasSelection = true` и `expandedGroup = "@mark"`.

### 5.G3. Перенести открытие в `SelectAstralNode` и подтвердить выбор после записи (4 мин)

В `src/UI/SorceryUI.cs` полностью заменить `AssignChosenAbility` и следующий `SelectAstralNode` до комментария `// Double clicking an unlocked rune`:

```csharp
private void AssignChosenAbility(string ability, string modifier, int? slot)
{
    if (!assigningSlot.HasValue) return;
    if (slot.HasValue || modifier != null || ability == null)
    {
        status = SorceryLocalizationKeys.UI.TranceChooseAbility;
        return;
    }
    int target = assigningSlot.Value;
    var data = persistence.Snapshot(owner);
    if (TranceSlotFan.Number(data, target) == 0 || !registry.TryGet(ability, out _) ||
        SorceryProgression.FindAbility(data, ability) == null ||
        !progression.AssignSlot(owner, target, ability))
    {
        status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
        return;
    }
    astral?.ConfirmSlot(target);
    assigningSlot = null;
    abilityPage = modifierPage = null;
    slotPage = target;
    astralHasSelection = true;
    status = SorceryLocalizationKeys.UI.TranceAssigned;
}

private void SelectAstralNode(string ability, string modifier, int? slot)
{
    if (assigningSlot.HasValue)
    {
        AssignChosenAbility(ability, modifier, slot);
        return;
    }
    astralHasSelection = astral?.HasExpandedGroup == true ||
        ability != null || modifier != null || slot.HasValue;
    if (assigningAbility != null && slot < 0)
    {
        status = SorceryLocalizationKeys.UI.TranceChooseSlot;
        return;
    }
    // A prepared ability already owns the slot click; never open a competing picker.
    if (assigningAbility == null && slot > 0 && BeginSlotAssignment(slot.Value)) return;
    Select(ability, modifier, slot);
}
```

`Invoke` сам вызывает `Render` после выхода из `SelectAstralNode`. Не вызывать `Select`, `ShowInfo`, `Render` или `Back` дополнительно при `true`. Первый кадр после ЛКМ уже должен соответствовать `assigningSlot`, а не карточке пустой позиции. Когда `assigningAbility != null`, `BeginSlotAssignment` не вызывается и прежняя история двойного щелчка остаётся целой.

### 5.G4. Убрать старый второй вход на двойном клике (3 мин)

Шаги 5.G3 и 5.G4 применить вместе до следующей сборки: `AssignChosenAbility` теперь возвращает `void`. В `src/UI/SorceryUI.cs:245–301` заменить `ActivateAstralNode` целиком с комментарием `// Double clicking an unlocked rune…`. В этом варианте больше нет старого блока `assigningSlot = target.id;` после очистки занятого слота:

```csharp
// A double click confirms ability-first assignment or clears an occupied slot.
// Opening an empty slot is handled by the first click in SelectAstralNode.
private void ActivateAstralNode(string ability, string modifier, int? slot)
{
    if (assigningSlot.HasValue) return;
    var data = persistence.Snapshot(owner);
    if (data == null) return;
    if (slot.HasValue)
    {
        if (slot.Value <= 0) return;
        var target = data.slots.Find(s => s.id == slot.Value);
        if (target == null) return;
        if (assigningAbility != null)
        {
            var success = progression.AssignSlot(owner, target.id, assigningAbility);
            if (success)
            {
                assigningAbility = null;
                assigningSlot = null;
                abilityPage = modifierPage = null;
                slotPage = target.id;
                status = SorceryLocalizationKeys.UI.TranceAssigned;
                astral?.Back();
            }
            else status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
            return;
        }
        if (target.abilityId != null)
        {
            var success = progression.AssignSlot(owner, target.id, null);
            abilityPage = modifierPage = null;
            slotPage = target.id;
            status = success ? SorceryLocalizationKeys.UI.TranceRemoved :
                SorceryLocalizationKeys.UI.ProgressionUnavailable;
        }
        return;
    }
    if (modifier != null)
    {
        if (assigningAbility == null && SorceryProgression.FindAbility(data, ability) != null &&
            SorceryProgression.ModifierLearned(data, ability, modifier))
            ToggleModifier(ability, modifier);
        return;
    }
    if (ability == null || SorceryProgression.FindAbility(data, ability) == null) return;
    BeginAbilityAssignment(ability);
}
```

Сохранённый здесь `astral?.Back()` относится **только** к подтверждению обратного пути «способность → слот», не к вееру. Пустая позиция вне этого режима не совершает действий на двойном клике.

`ConfirmSlot` отмечает время на старом объекте слота **после** успешной записи. Следующий `Invoke → Render → Sync` сохраняет тот же `Seal` при неизменной структуре, обновляет его цвет и спрайт, затем `UpdateHighlights` даёт вспышку нового знака. Не добавить второй `Render`, `Back` или новое сообщение поверх карточки.

`G` → зелёный. При разрешении:

```bash
git commit --only -m "Open the empty-slot fan on one click and assign a rune on the next" -- src/UI/SorceryUI.cs src/UI/Trance/TranceAstral2DView.cs tests/TranceInfoPanelChecks.cs tests/TranceAstralFunctionChecks.cs
```

## 6. Обратная связь кнопок и настроек в карточках

Этот блок независим от веера. Для отдельной работы над последним запросом достаточно раздела 0, этапа 6 и соответствующих проверок из 7. Если выполняется весь план — применять после шагов 1–5. Только `src/UI/Trance/TranceInfoPanelView.cs` и `tests/TranceInfoPanelChecks.cs`. Строки указаны по исходной базе. В тестовом `Run` используется существующий `check`; `Method(type, name)` и `Calls` уже определены вверху. Не создавать дополнительные обработчики `Input`, `EventTrigger`, `Update`, новые материалы, таймеры, анимации масштаба или синтетические клики.

### 6.1.R. Зафиксировать различимость состояний кнопки (4 мин)

В `tests/TranceInfoPanelChecks.cs`, внутри `Run` непосредственно **перед** `var perception = Method("TranceInfoPanelView", "PerceptionToggle").Body.Instructions;` вставить:

```csharp
var paletteMethod = typeof(TranceInfoPanelView).GetMethod("ControlColors",
    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
check(paletteMethod != null, "trance actions have a visible hover and pointer-down palette");
UnityEngine.UI.ColorBlock Palette(bool textured, bool reduced) =>
    (UnityEngine.UI.ColorBlock)paletteMethod.Invoke(null, new object[] { textured, reduced });
foreach (bool textured in new[] { true, false })
{
    var regular = Palette(textured, false);
    var quiet = Palette(textured, true);
    foreach (var palette in new[] { regular, quiet })
    {
        float peak = textured ? 104f / 255f : 1f;
        float hoverAlpha = peak * palette.highlightedColor.a;
        float downAlpha = peak * palette.pressedColor.a;
        check(palette.normalColor.a == 0f && palette.disabledColor.a == 0f &&
            palette.selectedColor.a == 0f && palette.colorMultiplier == 1f,
            "no idle, disabled or leftover selected backing in a trance card");
        check(hoverAlpha >= .12f && downAlpha >= hoverAlpha + .08f && downAlpha <= .40f &&
            palette.highlightedColor.g > palette.pressedColor.g && palette.fadeDuration == 0f,
            "hover shows a cool wash and pressing immediately deepens it");
    }
    check(quiet.highlightedColor.a < regular.highlightedColor.a &&
        quiet.pressedColor.a < regular.pressedColor.a,
        "reduced presentation remains readable without the full contact intensity");
}
```

`P` → `FAIL: trance actions have a visible hover and pointer-down palette`. Числа описывают предполагаемую альфу в центре рисунка **до** модификации родительским `CanvasGroup`, не измеренную яркость экрана. В этом же месте вслед за циклом добавить проверку подключения:

```csharp
var style = Method("TranceInfoPanelView", "StyleControl");
var actionButton = Method("TranceInfoPanelView", "ActionButton");
check(Calls(actionButton, "TranceInfoPanelView", "StyleControl") &&
    Calls(style, "TranceInfoPanelView", "ControlColors") &&
    Calls(style, "TranceAssetRegistry", "Get") &&
    Calls(style, "LocalPresentationSettings", "get_Reduced") &&
    Calls(style, "Selectable", "set_targetGraphic") && Calls(style, "Selectable", "set_colors") &&
    Calls(style, "Color", "get_white") &&
    style.Body.Instructions.Any(i => Equals(i.Operand, "effects/glow.png")) &&
    !Calls(actionButton, "Selectable", "set_targetGraphic"),
    "one nontransparent image receives the tint instead of darkening the button label");
check(Calls(actionButton, "TranceWidgets", "Button") &&
    Calls(Method("TranceWidgets", "Button"), "TranceWidgets", "AddClickSound") &&
    new[] { ".ctor", "Action", "DetailAction", "KeyboardBinding" }.All(name =>
        Calls(Method("TranceInfoPanelView", name), "TranceInfoPanelView", "ActionButton")) &&
    new[] { "Label", "Statistics", "Separator", "StyleText", "SetFragments" }.All(name =>
        !Calls(Method("TranceInfoPanelView", name), "TranceInfoPanelView", "StyleControl")),
    "only clickable actions, including Close and the shortcut value, opt into feedback");
```

### 6.1.G1. Одна палитра, без анимации геометрии (3 мин)

В `src/UI/Trance/TranceInfoPanelView.cs` перед `private Button ActionButton(...)` вставить:

```csharp
internal static ColorBlock ControlColors(bool textured, bool reduced)
{
    float hover = textured ? (reduced ? .46f : .62f) : (reduced ? .13f : .17f);
    float down = textured ? (reduced ? .74f : .94f) : (reduced ? .23f : .30f);
    return new ColorBlock
    {
        normalColor = Color.clear,
        selectedColor = Color.clear,
        disabledColor = Color.clear,
        highlightedColor = new Color(.06f, .52f, .64f, hover),
        pressedColor = new Color(.04f, .24f, .40f, down),
        colorMultiplier = 1f,
        fadeDuration = 0f
    };
}
```

`P` → числовые проверки зелёные, `FAIL: one nontransparent image receives the tint instead of darkening the button label`. Для обычного рисунка расчётная альфа по центру в обычном режиме ~0,25/0,38, в уменьшенном ~0,19/0,30. Нулевое время перехода намеренно: текст и кнопка часто пересоздаются в `Invoke → Render`; эффект на `onClick` или долгий fade рискует исчезнуть до показа.

### 6.1.G2. Применить к кнопкам и полям клавиш (4 мин)

В `src/UI/Trance/TranceInfoPanelView.cs` заменить **только** метод `ActionButton` следующим вспомогательным методом и новой версией `ActionButton`:

```csharp
private void StyleControl(Selectable control, Image surface, Text label)
{
    var glow = assets.Get("effects/glow.png");
    surface.sprite = glow;
    surface.color = Color.white;
    surface.raycastTarget = true;
    control.transition = Selectable.Transition.ColorTint;
    control.targetGraphic = surface;
    control.colors = ControlColors(glow != null,
        ReddeqsUtilitySorcery.Core.LocalPresentationSettings.Reduced);
    if (!control.interactable)
        label.color = label.color * new Color(.6f, .69f, .73f, .7f);
}

private Button ActionButton(Transform parent, string token, Action action, bool enabled)
{
    var button = TranceWidgets.Button(parent, token, action, enabled, null);
    var label = button.GetComponentInChildren<Text>();
    StyleText(label, true);
    StyleControl(button, button.GetComponent<Image>(), label);
    return button;
}
```

Не оставлять старые `hit.color = Color.clear`, `button.targetGraphic = label` или `colors.fadeDuration = .17f`. Белый базовый цвет изображения необходим: прозрачность в покое задаётся `normalColor`, не самим `Image`. Текст остаётся со своим материалом и `ReadableInk`. Для недоступных действий прежний приглушённый цвет применяется к свежей надписи один раз. Проверять локальное `control.interactable`, не временное состояние всего родительского `CanvasGroup` на входе. У `KeyboardBinding` не менять ни `row`, ни подпись слева: `ActionButton` справа уже является нужной областью. Изменения `rect.sizeDelta` для поля и закрытия автоматически относятся к их же корневым `Image`.

В `tests/TranceInfoPanelChecks.cs` заменить от `var paletteMethod =` до конца локальной функции `Palette` включительно на:

```csharp
UnityEngine.UI.ColorBlock Palette(bool textured, bool reduced) =>
    TranceInfoPanelView.ControlColors(textured, reduced);
```

`G` → две зелёные группы, нет изменений `TranceWidgets.cs`, `SorceryUI.Invoke` или игровых надписей. Если разрешены коммиты:

```bash
git commit --only -m "Show immediate hover and press feedback behind trance card actions" -- src/UI/Trance/TranceInfoPanelView.cs tests/TranceInfoPanelChecks.cs
```

### 6.2.R. Проверить обе настройки отдельно от отметки «включено» (3 мин)

В `tests/TranceInfoPanelChecks.cs` сразу после существующего `check` с сообщением `Trance perception: only the frame and fill…`, перед проверкой `SetFragments`, вставить:

```csharp
foreach (string toggleName in new[] { "PerceptionToggle", "VisibilityToggle" })
{
    var rowMethod = Method("TranceInfoPanelView", toggleName);
    var ops = rowMethod.Body.Instructions;
    check(Calls(rowMethod, "TranceInfoPanelView", "StyleControl") &&
        !Calls(rowMethod, "Selectable", "set_targetGraphic") &&
        ops.Any(i => i.Operand is GenericInstanceMethod add && add.Name == "AddComponent" &&
            add.GenericArguments.Any(t => t.FullName == "UnityEngine.UI.Image")),
        toggleName + ": one row surface takes hover and press, not the transparent checkbox");
    check(ops.Count(i => i.Operand is FieldReference field && field.DeclaringType.Name == "Toggle" &&
            field.Name == "graphic" && i.OpCode.Code == Mono.Cecil.Cil.Code.Stfld) == 1 &&
        ops.Count(i => i.Operand is MethodReference call && call.Name == "AddListener") == 1 &&
        ops.Count(i => i.Operand is MethodReference image && image.DeclaringType.Name == "TranceWidgets" &&
            image.Name == "Image") == 2,
        toggleName + ": retain one state mark, one callback and no duplicate category dot");
}
```

`P` → `FAIL: PerceptionToggle: one row surface takes hover and press, not the transparent checkbox`. Не удалять старый тест `imageCount == 2`: он проверяет рамку и единственный цветной индикатор категории. Корневая `Image` не создаётся через `TranceWidgets.Image` и не является вторым индикатором.

### 6.2.G1. Категории «Ясновидения» (2 мин)

В `src/UI/Trance/TranceInfoPanelView.cs:215–233`, только в `PerceptionToggle`, заменить строку от `var hit = row.gameObject.AddComponent<Image>();` до `hit.raycastTarget = true;` включительно на `var hit = row.gameObject.AddComponent<Image>();`. Заменить блок от `var toggle = row.gameObject.AddComponent<Toggle>();` до конца подписки на `onValueChanged`:

```csharp
var toggle = row.gameObject.AddComponent<Toggle>();
toggle.graphic = check;
toggle.navigation = new Navigation { mode = Navigation.Mode.None };
toggle.isOn = value;
StyleControl(toggle, hit, label);
toggle.onValueChanged.AddListener(v => invoke(() => changed(v)));
```

`P` → обе проверки `PerceptionToggle` проходят, теперь `FAIL: VisibilityToggle: one row surface takes hover and press, not the transparent checkbox`. Не менять цвет `check`, вертикальное смещение `0`, геометрию, логику маски и прокрутку.

### 6.2.G2. Видимость Метки (3 мин)

В `src/UI/Trance/TranceInfoPanelView.cs:235–256`, в `VisibilityToggle` после `actionRows.Add(row);` вставить `var hit = row.gameObject.AddComponent<Image>();`. Удалить `box.raycastTarget = true;` только здесь. Сама рамка остаётся прежней. Теперь вся строка 400×44 — одна область наведения и клика, включая прежний разрыв между флажком и текстом. Обработчик по-прежнему один на корневом `Toggle`, не добавлять обработчик на дочернюю надпись. Заменить блок от `var toggle = row.gameObject.AddComponent<Toggle>();` до `check.color = TranceFogWriting.AccentInk;` включительно:

```csharp
var toggle = row.gameObject.AddComponent<Toggle>();
toggle.graphic = check;
toggle.navigation = new Navigation { mode = Navigation.Mode.None };
toggle.interactable = enabled;
toggle.isOn = value;
check.color = TranceFogWriting.AccentInk;
StyleControl(toggle, hit, label);
toggle.onValueChanged.AddListener(visible => invoke(() => changed(visible)));
```

`G` → зелёный. У обеих настроек `graphic` управляет галочкой и только `targetGraphic` подсвечивает фон. Если разрешены коммиты:

```bash
git commit --only -m "Highlight interactive trance setting rows without retinting their check marks" -- src/UI/Trance/TranceInfoPanelView.cs tests/TranceInfoPanelChecks.cs
```

### 6.3.R. Бегунок: нажатие должно отличаться от наведения (2 мин)

Уже существующий `Scrollbar` — единственная отдельная интерактивная деталь панели. Не превращать дорожку в обычную кнопку и не добавлять ей фон. В `tests/TranceInfoPanelChecks.cs` после цикла по `toggleName` добавить:

```csharp
var panelCtor = Method("TranceInfoPanelView", ".ctor");
check(Calls(panelCtor, "TranceInfoPanelView", "ScrollColors"),
    "scroll handle has separate immediate hover and drag colors");
```

`P` → `FAIL: scroll handle has separate immediate hover and drag colors`.

### 6.3.G. Сохранить исходный вид покоя и выделять захват (3 мин)

В `src/UI/Trance/TranceInfoPanelView.cs` перед `ControlColors` вставить:

```csharp
internal static ColorBlock ScrollColors(ColorBlock colors)
{
    colors.normalColor = new Color(.21f, .4f, .47f, .7f);
    colors.selectedColor = colors.normalColor;
    colors.highlightedColor = new Color(.30f, .94f, 1f, 1f);
    colors.pressedColor = new Color(.09f, .24f, .40f, 1f);
    colors.fadeDuration = 0f;
    return colors;
}
```

В конструкторе в строках 75–79 заменить только участок `var colors = scrollbar.colors;` … `scrollbar.colors = colors;` одной строкой `scrollbar.colors = ScrollColors(scrollbar.colors);`. Не менять прямоугольник, цвет исходного `handle`, `targetGraphic = handle`, прозрачную дорожку, направление и связь со `ScrollRect`. В тесте за проверкой вызова `ScrollColors` добавить:

```csharp
var scrollTint = TranceInfoPanelView.ScrollColors(UnityEngine.UI.ColorBlock.defaultColorBlock);
check(scrollTint.normalColor.a == .7f && scrollTint.highlightedColor.a == 1f &&
    scrollTint.pressedColor.a == 1f && scrollTint.highlightedColor.g > scrollTint.pressedColor.g + .5f &&
    scrollTint.fadeDuration == 0f, "scrollbar keeps idle opacity and clearly distinguishes drag");
```

`G` → зелёный. Если разрешены коммиты:

```bash
git commit --only -m "Differentiate trance scrollbar hover and drag without changing its layout" -- src/UI/Trance/TranceInfoPanelView.cs tests/TranceInfoPanelChecks.cs
```

## 7. Проверка результата

### 7.1. Сборка и локальный Test (3 мин)

```bash
G && pwsh -NoProfile -File ./build-test.ps1 -Configuration Release
git status --short --branch
```

Ожидание: обе группы проходят, нет новых предупреждений; затем `SUCCESS: Test profile updated.` и путь к установленной DLL. `build-test.ps1:39–62` сам пропускает тесты, но ограничивает деплой Test и сверяет SHA-256. Отдельно указать, если сборка прошла, а деплой или сверка нет. Не менять другие профили. `git status` не должен показывать изменений исходников вне `src/UI/SorceryUI.cs`, `src/UI/Trance/{TranceSlotFan,TranceAstral2DView,TranceFogWriting,TranceInfoPanelView}.cs`, `tests/{TranceAstralChecks,TranceAstralFunctionChecks,TranceInfoPanelChecks}.cs`. Если нет разрешения на коммиты, новый `TranceSlotFan.cs` будет untracked: включить его в ручной обзор.

### 7.2. Игровая проверка при доступе к согласованной сессии (по 3–5 мин на строку)

Использовать тестового персонажа, не менять обычные сохранения и не тратить фрагменты на проверку. Не запускать игру самостоятельно. Автотесты геометрии и IL не доказывают качество рендера или субъективную отзывчивость.

| Проверка | Что должно произойти |
|---|---|
| Наведение без клика: описание → команда → следующая команда → пустая область | На интерактивной строке видна одна мягкая бирюзовая полоса по размеру цели. При движении предыдущая гаснет. Заголовок, параметры, описание, счётчик, недоступная покупка не светятся. Без нажатия состояние не меняется. |
| Удерживать ЛКМ на «Закрыть», вывести курсор и отпустить снаружи; затем нажать обычно | В момент нажатия подсветка темнее и насыщеннее, без перемещения текста. После отпускания снаружи нет залипания и закрытия; обычное нажатие закрывает ровно один раз. Разрешено удержание состояния Pressed до отпускания, как у штатной кнопки. |
| Детектор аномалий, включение модификатора, «Отмена» веера и кнопка в прокручиваемом списке | Проверить быстрый и медленный клик. Отклик виден до выполнения команды, одно действие и не более одного штатного звука. При перестройке старый слой больше не ловит ввод и не оставляет яркий прямоугольник. |
| «Ясновидение» и видимость Метки | Навести на текст, рамку и промежуток: один фон на всю строку без мерцания. Зажатие не меняет отметку. При отпускании внутри меняется одна настройка, не две. Цвет категории сохранён и не продублирован. Недоступная настройка не подсвечивается и не переключается. |
| Переназначение клавиш | Подпись слева не подсвечивается, правое поле реагирует на hover и ЛКМ. Начать и отменить захват, не меняя привязок. Щелчок по другому действию во время захвата лишь отменяет захват, не покупает и не назначает. |
| Длинная карточка, бегунок и край прокрутки | Hover и зажатие меняют только бегунок. Перетаскивание и колесо работают как прежде. Свет прокручиваемой строки не выходит за маску и не перекрывает нижние кнопки. Прокрутка с зажатой мышью не активирует настройку. |
| Обычные и уменьшенные эффекты, RU/EN, доступные разрешения | Дымка видна на светлом тумане и не мешает чтению. Уменьшенный режим различает наведение и нажатие без яркой вспышки. Проверить также при быстром переходе между карточками. Вариант без спрайта проверять численно или в готовой тестовой среде, не удалять игровые ресурсы. |
| Только один короткий ЛКМ по пустому левому, среднему и правому слоту | Сразу видно начало выезда из выбранной печати. Примерно через 200 мс все варианты на месте, не ждать порога 340 мс. Карточка выбора появилась без промежуточного экрана «Пусто», ничего не записано, Метка открыта. |
| Привычный быстрый 2×ЛКМ по центру пустой печати, затем ЛКМ по варианту | Веер открылся ровно один раз, повтор по якорю не схлопывает и не перезапускает его, слот пуст до выбора. Один целенаправленный клик по разделившейся руне, даже раньше 340 мс от открытия, назначает её. |
| ПКМ после открытия, затем кнопка назначения в карточке пустой позиции | Первый возврат закрывает только веер. Кнопка снова открывает тот же веер без записи. |
| Ноль, одна, три изученные способности; при готовом debug-профиле — пять | Нет пустого тупика; единственная не назначается сама. Ни заблокированных способностей, ни модификаторов. Фоновые корни не подсвечиваются вместе с миниатюрой. |
| ЛКМ по варианту; затем повтор с 2×ЛКМ по варианту | Одна запись. На месте исходного слота сразу новый глиф, локальный свет и соответствующая нить, справа название и `TranceAssigned`; повтор не закрывает Метку и не очищает слот. При новом входе назначение на месте. |
| ПКМ, «Отмена», Esc во время выезда; повторное открытие; обновление языка | ПКМ и кнопка отменяют только выбор, Esc закрывает весь транс. Нет записи, зависшей подсветки, старой подписи, двойного набора копий или самопроизвольного раскрытия. Обновление того же списка не переигрывает выезд. |
| Пропал целевой слот, отозвано изучение, отказ записи | Не заменять чужую способность, не показывать вспышку успеха. При актуальном слоте остаются доступные варианты и статус ошибки. Если варианты кончились или слот исчез — режим закрыт. Не имитировать успешную запись заглушкой. |
| Занятый слот и закрытая позиция в обычной навигации | Одиночный ЛКМ открывает карточку, а не веер. Двойной по занятому очищает только его, сохраняя дубликат, по закрытому ничего не покупает. |
| Сначала выбрать способность для назначения, затем пустую или занятую позицию | Первый клик по цели не открывает веер и не меняет содержимое. Второй по прежним правилам подтверждает назначение или замену. Проверить также модификаторы и режим привязки клавиши: без изменений. |
| 1280×720, 1920×1080, 3440×1440 по возможности | Проверить крайние позиции и движение мыши, не только центральный кадр. Диски не накрывают подпись, панель и чужие кнопки; наведение совпадает с видимым кругом. Знак не сжимается, нет белого кадра или пульсации всего экрана. |
| Несколько быстрых смен карточки, уменьшенные эффекты, при наличии — fallback без шейдера | Новый текст можно читать сразу. Старая страница не принимает клики, нет двух ярких заголовков. Обычный дрейф, камера и движение исходных рун не менялись. В уменьшенном режиме вспышка заметно слабее. |

## Риски и открытые решения

- Подсветка показывает доступность и контакт, а не успешную покупку. Первую пробу оценить на обычной яркости тумана: видна ли разница между покоем, наведением и зажатием, не теряется ли текст. Если щелчок целиком попал в один кадр, штатное состояние Pressed может не попасть на экран до перестройки карточки. Проверить это отдельно; не задерживать действие и не добавлять липкий слой поверх следующей страницы ради гарантированной длительности.
- Самое важное в первой пробе — понятно ли без чтения статуса, **куда** попала способность. Критерий: выбор закончен, Метка всё ещё раскрыта и нужная иконка видна на прежнем месте. Если этого недостаточно, обсудить короткий обратный полёт только выбранного знака. Не добавлять его заранее, не задерживать запись ради анимации.
- Диаметр 68, шаг 88, выезд 200 мс и свет 160 мс — стартовые параметры пробы, а не измерения игры. Модель тестирует поддерживаемые сейчас 1–5 вариантов. При новом масштабе интерфейса проверить читаемость миниатюр, не менять геометрию всей карты. Буквально разрезать рамку слота на две половины не требуется для этого прототипа.
- Правила для занятой печати намеренно не расширены. Если позже понадобится 2×ЛКМ для прямой замены, это отдельное решение о том, куда перенести нынешнюю очистку. Не назначать автоматически, не менять тексты самостоятельно.
- Изменение `PageInk` не ускоряет тяжёлую пересборку `Render`, если она сама вызывает пропуски кадров. При заметных фризах измерить отдельно, не включать переписывание карточек и эффектов в этот план.
