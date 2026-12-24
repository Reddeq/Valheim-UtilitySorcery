# «Утиное перо» — пассивная защита Телекинеза от Wet

## Цель

Пока «Утиное перо» резервирует 17 единиц концентрации, персонаж остаётся сухим, а при попытке наложить `Wet` по телу и экипировке проходит лёгкая голубая рябь, от которой в воздух разлетается и быстро рассеивается водяная пыль.

## Контекст и допущения

База: `main`, `046c2d9`, корень `D:/Projects/Valheim/UtilitySorcery`. Это план, не отчёт о выполнении. Все команды ниже — для этапа реализации, из корня в Git Bash. Сначала перечитать `AGENTS.md` и актуальные места правок. Не запускать Valheim, не публиковать, не менять профиль до зелёных проверок. Коммиты ниже — границы изменений; выполнять только с отдельным разрешением на коммиты.

- Внутренний ID `waterWard`, владелец `AbilityIds.Telekinesis`. Автор утвердил название **«Утиное перо»** и описание **«Магическое поле, постоянно отталкивающее влагу»**. Сохранить регистр, запятую и отсутствие точки. Согласовать только английский перевод. Не добавлять сообщения при срабатывании.
- Как у «Кошачьего глаза»: модификатор выпадает в аномалиях после получения родительской способности, по умолчанию выключен, включается в трансе, нужен любой занятый Телекинезом слот. Текущий слот, удержание предмета и остаток *текущей* концентрации значения не имеют. Никаких нажатий, XP, разового платежа, расхода в секунду и отката.
- Рабочее решение: **ровно 17 при любом навыке**, даже в сухом помещении. Это исключение из скидки в `src/Abilities/AbilityBalance.cs:78–81`; если автор подразумевает базовую цену со скидкой, согласовать до шага 2. При максимуме 20 останется 3. При остатке ёмкости меньше 17 не брать ничего и не защищать. Приоритет: пассивный Сдвиг → Возврат → Кошачий глаз → поле → Подвешивание. Последнее по своему контракту может отпустить лишние предметы FIFO. Выключение восстанавливает потолок, не наполняет шкалу.
- Включили на мокром персонаже — снять имеющийся `Wet` и показать волну; на сухом — не показывать. При отсутствии резерва не изменять уже действующие статусы. Не сушить после выключения и не восстанавливать старый таймер. Не трогать физику воды, плавание, утопление, `Tared`, `Cold`, `Freezing`, огонь, урон и проверки укрытий. Естественные последствия отсутствия `Wet` остаются.
- Проверено чтением установленной `assembly_valheim.dll`: `Character.UpdateWater` и `Player.UpdateEnvStatusEffects` вызывают `AddStatusEffect(int, …)` с `resetTime=true`. После проверки владельца и напрямую из `RPC_AddStatusEffect` выполняется приватный `Internal_AddStatusEffect`; он может обновить таймер и вернуть `null` без вызова объектной перегрузки. У `AddStatusEffect(StatusEffect, …)` собственный путь обновления. Оба источника могут срабатывать каждый физический тик. Постфикс по ненулевому результату недостаточен.

## Архитектура

В существующем пересчёте концентрации сохранить результат выделения полного резерва у владельца, оттуда же читать состояние в трансе. Два узких Harmony-префикса перехватывают только `Wet` до создания/обновления эффекта, удаляют старый экземпляр штатным способом и не дают новому успеть показать иконку или применить штраф. Волна и водяная пыль образуют один локальный эффект: проход полосы запускает короткие выбросы из одного переиспользуемого эмиттера `SorceryParticles`, а пересекающиеся запросы объединяются только визуально, без перезапуска, сетевых сообщений или влияния на защиту.

## Подготовка и общий цикл проверок

**0 · 3 мин.** Проверить базу и определить команды в одной сессии. Параметры `fc` отключают развёртывание и синхронизацию Unity в цикле тестов; `syncmod` обновляет только проект Unity. Пути ниже локальные, в исходники не переносить.

```bash
git status --short --branch && git rev-parse --short HEAD
export VALHEIM_INSTALL='D:/Program Files/Steam/steamapps/common/Valheim'
export BEPINEX_PATH='D:/Games/Gale/valheim/profiles/Test/BepInEx'
DN=.tools/dotnet/dotnet.exe
UNITY='D:/Program Files/Unity/Unity Hub/Editor/6000.0.61f1/Editor/Unity.exe'
fc() { "$DN" run --project tests/FrameworkChecks.csproj -c Release -p:TestProfilePluginPath= -p:AdditionalTestProfilePluginPaths= -p:UnityAssetProjectPath=disabled-for-ward-check -- "$@"; }
loc() { "$DN" run --project tools/LocalizationChecks/LocalizationChecks.csproj -c Release -- .; }
syncmod() { "$DN" build ReddeqsUtilitySorcery.csproj -c Release -p:TestProfilePluginPath= -p:AdditionalTestProfilePluginPaths=; }
glow() { pwsh -NoProfile -File tools/BuildSurfaceGlow.ps1 -UnityEditor "$UNITY" "$@"; }
fc --cats-eye && fc --balance && fc --anomalies && loc
```

Ожидание: исходно `main` без несвязанных правок, `Passed … checks.`, `Localization validation: 0 error(s), …`. Записать исходные предупреждения, не подавлять. Если база отличается, сохранить пользовательские изменения и сверить якоря. Для каждого шага сначала добавить **только** указанный тест, запустить указанную команду и увидеть именно ожидаемый `FAIL:`; ошибка сборки/зависимостей не считается RED. После минимальной правки повторить ту же команду, ожидать `Passed … checks.` и exit 0. После каждой зелёной группы — `git diff --check` (пусто), проверить `git status --short`, коммит только перечисленных файлов, если разрешён. Не запускать незарегистрированный флаг: `tests/Program.cs` иначе переходит к полному набору.

## 1. Контракт модификатора

**1 · 3 мин · RED баланса.** Создать `tests/WaterWardChecks.cs`:

```csharp
using System;
using System.Linq;
using System.Reflection;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;

internal static class WaterWardChecks
{
    private const string Id = "waterWard";
    internal static void Run(Action<bool, string> check)
    {
        const string tele = AbilityIds.Telekinesis;
        check(AbilityBalance.Supports(tele, Id) && !AbilityBalance.Supports(AbilityIds.Shift, Id)
            && !AbilityBalance.Supports(AbilityIds.Clairvoyance, Id), "Ward: Telekinesis only");
        foreach (float skill in new[] { 0f, 50f, 100f })
        {
            var v = AbilityBalance.Calculate(tele, Id, 0, skill);
            check(v.BaseReserve == 17 && v.Reserve == 17 && v.Cost == 0 && v.Drain == 0
                && v.Cooldown == 0, "Ward: fixed reserve at " + skill);
        }
    }
}
```

В `tests/Program.cs` перед `--cats-eye` вставить эти ветки, а в полном прогоне перед `CatsEyeChecks.Run(Check);` — отдельный `WaterWardChecks.Run(Check);`. Уже существующий полный вызов `InternalIdentifierChecks` не дублировать.

```csharp
if (args.Length == 1 && args[0] == "--water-ward")
{ WaterWardChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
if (args.Length == 1 && args[0] == "--identifiers")
{ InternalIdentifierChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
```

`fc --water-ward` → `FAIL: Ward: Telekinesis only`.

**2 · 2 мин · GREEN.** `src/Core/AbilityIds.cs`, внутри `ModifierIds`: `public const string WaterWard = "waterWard";`. В `src/Abilities/AbilityBalance.cs` дописать `|| modifier == ModifierIds.WaterWard` **внутри скобок ветки Телекинеза** в `Supports`, в его `switch` рядом с `Recall` вставить `case ModifierIds.WaterWard: result.BaseReserve = 17f; break;`. Заменить только присваивание `result.Reserve`:

```csharp
result.Reserve = ability == AbilityIds.Telekinesis && modifier == ModifierIds.WaterWard
    ? result.BaseReserve : result.BaseReserve * discount;
```

`fc --water-ward && fc --balance` → зелёные; не коммитить ID без сверки ассета на шаге 3.

**3 · 3 мин · печать и сериализация.** В `tests/InternalIdentifierChecks.cs:21` перед `=> AbilityIds.Telekinesis` добавить `or ModifierIds.WaterWard`. В конец `Run` в `tests/WaterWardChecks.cs` сразу добавить блок проверки ресурсов из шага 15. `fc --identifiers` → отсутствует соответствие/PNG нового ID; `fc --water-ward` → `FAIL: Ward: embedded ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.water_ward.png`. `src/Core/SorceryAssets.cs`: в `Modifiers` добавить `public const string WaterWard = "water_ward.png";`, в `ModifierTextureFile` — `case ModifierIds.WaterWard: return Modifiers.WaterWard;`. `src/UI/Trance/TranceAssetRegistry.cs:28`: в скобках предупреждения о пропавшей печати добавить `|| id == ModifierIds.WaterWard`.

**3а · 3 мин · эскиз и RED.** На печати **одно утиное перо, вокруг которого висит водяная пыль**. Изогнутый стержень выходит влево вниз, опахало направлено вправо вверх. Разрезы по краям отличают перо от листа. По обе стороны — асимметричные группы прозрачных микрокапель с несколькими яркими ядрами и мягкими краями. Между пером и каплями оставить просвет. Не рисовать рамку, правильное кольцо, звёзды, утку или фон. Пыль — часть статичной PNG, не второй игровой эмиттер. Цвет задаёт Телекинез в трансе, в PNG белый RGB и разная альфа.

В Git Bash определить разовую проверку и запустить **до** генерации. Она проверяет формат и опорные точки рисунка, но не подменяет визуальную приёмку.

```bash
sealcheck() {
  pwsh -NoProfile -Command '
    $ErrorActionPreference="Stop"
    Add-Type -AssemblyName System.Drawing
    $file="assets/ui/trance/modifiers/telekinesis/water_ward.png"
    if (!(Test-Path $file)) { throw "Ward: seal missing" }
    $b=[Drawing.Bitmap]::new((Resolve-Path $file).Path)
    try {
      if ($b.Width -ne 128 -or $b.Height -ne 128) { throw "Ward: size" }
      for ($y=0; $y -lt 128; $y++) { for ($x=0; $x -lt 128; $x++) {
        $c=$b.GetPixel($x,$y)
        if (!$c.A) { continue }
        if ($c.R -ne 255 -or $c.G -ne 255 -or $c.B -ne 255) { throw "Ward: baked tint" }
        if ($x -lt 4 -or $x -gt 123 -or $y -lt 4 -or $y -gt 123) { throw "Ward: clipped" }
      }}
      if ($b.GetPixel(24,108).A -lt 220 -or $b.GetPixel(100,16).A -lt 220) { throw "Ward: quill or tip" }
      foreach ($p in @(@(24,45),@(100,83),@(57,19),@(71,105))) {
        $a=$b.GetPixel($p[0],$p[1]).A
        if ($a -lt 80 -or $a -ge 255) { throw "Ward: missing translucent spray" }
      }
      "Ward: feather and suspended spray OK"
    } finally { $b.Dispose() }'
}
sealcheck
```

Ожидание RED: `Ward: seal missing`. Если ассет уже есть, сначала проверить владельца изменений и сам рисунок; не перезаписывать его автоматически.

**3б · 4 мин · GREEN.** В `tools/GenerateTranceAssets.ps1` рядом с `recall.png` вставить один блок. Использовать систему координат генератора 1024×1024, `-WhiteSymbol` сохраняет полупрозрачность. Пыль рисовать первой, стержень и опахало — поверх неё.

```powershell
Asset 'modifiers/telekinesis/water_ward.png' 128 128 -WhiteSymbol {
    param($g)
    foreach ($dot in @(
        @(192,360,26,202), @(140,430,14,132), @(229,281,13,150),
        @(338,192,18,168), @(456,152,24,190), @(518,101,12,120),
        @(894,327,16,148), @(868,449,25,206), @(913,516,12,116),
        @(800,664,26,210), @(737,727,14,144), @(644,796,12,130),
        @(568,840,23,186), @(462,871,13,128), @(142,614,17,158)
    )) {
        $x,$y,$r,$a = $dot
        foreach ($scale in @(2,1)) {
            $radius = $r * $scale
            $alpha = if ($scale -eq 2) { 38 } else { $a }
            $brush = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb($alpha,255,255,255))
            try { $g.FillEllipse($brush,($x-$radius),($y-$radius),(2*$radius),(2*$radius)) }
            finally { $brush.Dispose() }
        }
    }
    $p = Pen 255 255 255 255 40
    try {
        $p.StartCap = $p.EndCap = [Drawing.Drawing2D.LineCap]::Round
        $g.DrawBezier($p,192,864,343,692,533,438,716,240)
        $g.DrawBezier($p,319,705,268,623,286,522,354,422)
        $g.DrawLine($p,354,422,359,493)
        $g.DrawBezier($p,359,493,415,285,618,187,800,128)
        $g.DrawBezier($p,800,128,795,255,760,373,682,453)
        $g.DrawLine($p,682,453,586,483)
        $g.DrawLine($p,586,483,652,498)
        $g.DrawBezier($p,652,498,578,626,466,692,319,705)
    } finally { $p.Dispose() }
}
```

```bash
pwsh -NoProfile -File tools/GenerateTranceAssets.ps1 -Only modifiers/telekinesis/water_ward.png && sealcheck && fc --identifiers && fc --water-ward
git status --short -- assets/ui/trance
```

Ожидать `Ward: feather and suspended spray OK`, `modifier asset is actually embedded: waterWard` и сохранения ID с флагом после round-trip. Новый PNG только `assets/ui/trance/modifiers/telekinesis/water_ward.png`; wildcard уже в `ReddeqsUtilitySorcery.csproj:61`.

**3в · 2 мин · визуальная приёмка.** Получить сравнительный лист вне отслеживаемых ассетов. Строки — 32 и 48 px, столбцы — `impulse`, `water_ward`, `recall`. Светло-голубой оттенок только для предпросмотра, точный игровой цвет проверить на шаге 17.

```bash
pwsh -NoProfile -Command '
  $ErrorActionPreference="Stop"; Add-Type -AssemblyName System.Drawing
  $sheet=[Drawing.Bitmap]::new(240,144); $g=[Drawing.Graphics]::FromImage($sheet)
  $attrs=[Drawing.Imaging.ImageAttributes]::new()
  try {
    $g.Clear([Drawing.Color]::FromArgb(20,29,44))
    $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $m=[Drawing.Imaging.ColorMatrix]::new(); $m.Matrix00=0.48; $m.Matrix11=0.84; $attrs.SetColorMatrix($m)
    $x=40
    foreach ($name in @("impulse","water_ward","recall")) {
      $img=[Drawing.Bitmap]::new((Resolve-Path "assets/ui/trance/modifiers/telekinesis/$name.png").Path)
      try {
        foreach ($size in @(32,48)) {
          $top=if ($size -eq 32) { 16 } else { 80 }
          $rect=[Drawing.Rectangle]::new(($x-$size/2),$top,$size,$size)
          $g.DrawImage($img,$rect,0,0,$img.Width,$img.Height,[Drawing.GraphicsUnit]::Pixel,$attrs)
        }
      } finally { $img.Dispose() }
      $x+=80
    }
    $g.Flush(); $sheet.Save((Join-Path $PWD ".tools/ward-seals.png"),[Drawing.Imaging.ImageFormat]::Png)
  } finally { $attrs.Dispose(); $g.Dispose(); $sheet.Dispose() }'
```

Открыть `.tools/ward-seals.png` при 100% масштабе. На 32 px читаются выступающий стержень, асимметричное опахало и отдельные капельки с обеих сторон; на 48 px заметна разная плотность водяной пыли. Если получается лист, усилить вырезы, если пыль пропала — увеличить только крупные ядра, а не заливать фон. После корректировки повторить 3б–3в, синхронизировать точки проверки с утверждённой геометрией без ослабления критериев. Лист не коммитить. Граница коммита: `Define fixed Water Ward reserve and feather seal with suspended spray`.

**4 · 3 мин · получение.** `tests/AnomalyChecks.cs:359`: заменить `12` на `13`, `twelve` на `thirteen` в сообщении, после проверки добавить:

```csharp
check(SorceryProgression.ModifierLearned(data, AbilityIds.Telekinesis, ModifierIds.WaterWard)
    && !SorceryProgression.Parameter(data, AbilityIds.Telekinesis, ModifierIds.WaterWard),
    "Ward: anomalies unlock the modifier without enabling it");
```

`fc --anomalies` → ожидаем провал общего числа. В `src/Anomalies/AnomalyRules.cs:82` добавить запятую после `CatsEye` и **в конец** массива `AnomalyRewardService.Modifiers` — `(AbilityIds.Telekinesis, ModifierIds.WaterWard)`. Это ручной каталог, не результат регистрации в балансе. Не менять `RollKind`, сохранённые награды, версию данных, цену слотов или выдачу при пробуждении. `fc --anomalies` → 13 изученных, поле выключено. Этот шаг и следующий выпускать вместе.

**5 · 3 мин · карточка.** В конец `Run` в `tests/WaterWardChecks.cs` после проверки ресурсов из шага 15:

```csharp
check(new TelekinesisAbility(null).Definition.Parameters.Count(p => p.Id == Id) == 1,
    "Ward: one Telekinesis seal");
using var ruWard = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(
    System.IO.Path.Combine(root.FullName, "Translations", "Russian", "abilities.json")));
check(ruWard.RootElement.TryGetProperty("reddequs_modifier_water_ward_name", out var wardName)
    && wardName.GetString() == "Утиное перо"
    && ruWard.RootElement.TryGetProperty("reddequs_modifier_water_ward_description", out var wardText)
    && wardText.GetString() == "Магическое поле, постоянно отталкивающее влагу", "Ward: approved Russian copy");
```

`fc --water-ward` → `FAIL: Ward: one Telekinesis seal`. В `src/Localization/SorceryLocalizationKeys.cs`, класс `Modifiers`:

```csharp
public const string WaterWardName = "$reddequs_modifier_water_ward_name";
public const string WaterWardDescription = "$reddequs_modifier_water_ward_description";
```

В `src/Abilities/Telekinesis/TelekinesisAbility.cs:15` заменить последнюю строку списка на:

```csharp
new AbilityParameterDefinition(ModifierIds.Pull, SorceryLocalizationKeys.Modifiers.PullName, SorceryLocalizationKeys.Modifiers.PullDescription),
new AbilityParameterDefinition(ModifierIds.WaterWard, SorceryLocalizationKeys.Modifiers.WaterWardName,
    SorceryLocalizationKeys.Modifiers.WaterWardDescription));
```

**5а · 2 мин · локализация.** После регистрации `fc --water-ward` → `FAIL: Ward: approved Russian copy`; `loc` → отсутствуют два ключа в каждом языке. В `Translations/Russian/abilities.json` перед `reddequs_modifier_cats_eye_name` вставить дословно:

```json
  "reddequs_modifier_water_ward_name": "Утиное перо",
  "reddequs_modifier_water_ward_description": "Магическое поле, постоянно отталкивающее влагу",
```

В `Translations/English/abilities.json` на том же месте — **предложение на согласование**, не добавлять до одобрения английского текста:

```json
  "reddequs_modifier_water_ward_name": "Duck Feather",
  "reddequs_modifier_water_ward_description": "A magical field that constantly repels moisture",
```

Это фрагменты внутри существующих JSON-объектов. В файлах ключи без `$`. Русский текст повторно не согласовывать. `fc --water-ward` → `PASS: Ward: approved Russian copy`; после EN `loc && fc --astral-trance && fc --anomalies` → 0 ошибок. Раскладка в `src/UI/Trance/TranceAstralLayout.cs:146` уже зависит от числа детей. Граница: `Expose Water Ward through anomalies and trance`.

## 2. Резерв и состояние

**6 · 4 мин · доступность.** Добавить в `tests/WaterWardChecks.cs` внутри `Run` (после GREEN можно заменить reflection прямым вызовом):

```csharp
var ward = typeof(TelekinesisAbility).Assembly.GetType(typeof(TelekinesisAbility).Namespace + ".WaterWard");
var claim = ward?.GetMethod("Claim", BindingFlags.NonPublic | BindingFlags.Static);
check(claim != null, "Ward: capacity policy");
foreach (var (capacity, assigned, enabled, left, state) in new[] {
    (20f,false,true,20f,0), (20f,true,false,20f,0), (16.99f,true,true,16.99f,1),
    (17f,true,true,0f,2), (20f,true,true,3f,2) })
{
    object[] args = { capacity, 17f, assigned, enabled, 0 };
    check((float)claim.Invoke(null, args) == left && (int)args[4] == state, "Ward: claim " + capacity + "/" + state);
}
var pool = new ConcentrationPool(20);
pool.Configure(20, 1, 17);
check(pool.Current == 3 && pool.TrySpend(3) && pool.Current == 0 && pool.Reserved == 17, "Ward: empty still reserved");
pool.Tick(1, false, false);
pool.Configure(20, 1, 0);
check(pool.AvailableMaximum == 20 && pool.Current == 1, "Ward: normal regen, no refill");
```

`fc --water-ward` → `FAIL: Ward: capacity policy`. Создать `src/Abilities/Telekinesis/WaterWard.cs`, используя уже проверенное правило `RecallRules.Reserve`, не копируя арифметику и не связывая пассив с Возвратом как способностью:

```csharp
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class WaterWard
    {
        internal static WaterWard Current { get; set; }
        private readonly SorceryPersistence progression;
        private readonly TelekinesisConfig config;
        private Player owner;
        private int state;
        internal WaterWard(SorceryPersistence progression, TelekinesisConfig config)
        { this.progression = progression; this.config = config; }
        internal int StateFor(Player player) => player && player == owner ? state : 0;
        internal static float Claim(float capacity, float cost, bool assigned, bool enabled, out int result)
        {
            bool selected = assigned && enabled;
            float left = RecallRules.Reserve(capacity, cost, selected, out bool paid);
            result = !selected ? 0 : paid ? 2 : 1;
            return left;
        }
        internal void Apply(Player player, ref float capacity)
        {
            const string tele = AbilityIds.Telekinesis;
            owner = player;
            capacity = Claim(capacity, AbilityBalanceRuntime.Get(player, tele, ModifierIds.WaterWard).Reserve,
                progression.AbilityAssigned(player, tele),
                config.Enabled.Value && progression.ModifierEnabled(player, tele, ModifierIds.WaterWard), out state);
        }
    }
}
```

`fc --water-ward` → GREEN. `ModifierEnabled` уже проверяет изучение; `ConcentrationService.Get` требует пробуждения и локального владельца.

**7 · 4 мин · проводка, приоритет.** `tests/WaterWardChecks.cs`, в `Run` добавить проверку с реальной IL сборки, не вызывая Unity:

```csharp
using var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(TelekinesisAbility).Assembly.Location);
var plugin = asm.MainModule.GetType("ReddeqsUtilitySorcery.Plugin");
var chain = plugin.NestedTypes.Append(plugin).SelectMany(t => t.Methods).Where(m => m.HasBody)
    .Select(m => m.Body.Instructions.Select(i => i.Operand).OfType<Mono.Cecil.MethodReference>()
        .Where(c => c.Name == "ApplyReserve" || c.Name == "Apply" || c.Name == "Configure")
        .Select(c => c.DeclaringType.Name).ToArray())
    .Single(c => c.Contains("CatsEyeReserve") && c.Contains("ConcentrationPool"));
check(chain.SequenceEqual(new[] { "DefensiveShiftService", "RecallService", "CatsEyeReserve", "WaterWard",
    "SuspensionService", "ConcentrationPool" }), "Ward: granted before Suspension, one final clamp");
```

`fc --water-ward` → `FAIL: Ward: granted before Suspension, one final clamp`. `src/Plugin.cs`: сразу после создания `telekinesisConfig` добавить `var ward = WaterWard.Current = new WaterWard(progression, telekinesisConfig);`; между `catsEye.Apply` и `if (suspension)` — `ward.Apply(player, ref available);`. В начале `Shutdown` сбросить `WaterWard.Current = null;`. Сохранить единственный `pool.Configure(...)`. Не менять `ConcentrationService.FixedUpdate`, `SaveKey`, ZDO или `AbilityController`. `fc --water-ward && fc --concentration && fc --suspension && fc --cats-eye` → зелёные.

**8 · 3 мин · строка резерва.** В `tests/AbilityStatsChecks.cs:111` после `var label = …`:

```csharp
var row = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.WaterWard, 100, label).Rows;
check(row.Count == 1 && row[0].Label == K.StatsReserve && row[0].Value == 17
    && row[0].Unit == AbilityStatUnit.Concentration && row[0].State == label, "Ward: live reserve state " + state);
```

`fc --ability-stats` → `FAIL: Ward: live reserve state 0`. В `src/UI/AbilityStatsProvider.cs` в `Get` перед проверкой Cat’s Eye вне блока ZDO и в `Calculate` в ветке Telekinesis перед `Recall` соответственно:

```csharp
if (ability == AbilityIds.Telekinesis && modifier == ModifierIds.WaterWard)
    reserveState = ReserveState(WaterWard.Current?.StateFor(player) ?? 0);
```
```csharp
else if (modifier == ModifierIds.WaterWard)
    Add(K.StatsReserve, values.Reserve, AbilityStatUnit.Concentration, reserveState);
```

`fc --ability-stats && fc --water-ward` → три состояния с ценой 17. Граница: `Reserve Water Ward capacity before suspension and display grant state`.

## 3. Защита от Wet

**9 · 4 мин · политика владельца и снятие старого эффекта.** В `tests/WaterWardChecks.cs` после объявления `ward` и проверок `Claim` добавить:

```csharp
var gate = ward.GetMethod("Protects", BindingFlags.Static | BindingFlags.NonPublic);
check(gate != null, "Ward: owner gate");
for (int mask = 0; mask < 16; ++mask)
    foreach (int status in new[] { 0, 1, 2 })
    {
        object[] flags = { status, (mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0 };
        check((bool)gate.Invoke(null, flags) == (mask == 15 && status == 2), "Ward: gate " + mask + "/" + status);
    }
```

`fc --water-ward` → `FAIL: Ward: owner gate`. В `src/Abilities/Telekinesis/WaterWard.cs` добавить `using ReddeqsUtilitySorcery.Concentration;` и внутрь класса:

```csharp
private bool pendingWave;
internal static bool Protects(int grant, bool local, bool sameManager, bool ready, bool living) =>
    grant == 2 && local && sameManager && ready && living;
private bool Active(Player p, SEMan manager) => p && manager != null &&
    Protects(StateFor(p), PlayerAuthority.IsLocalOwner(p), ReferenceEquals(p.GetSEMan(), manager),
        PlayerAuthority.IsWorldReady, !p.IsDead() && !p.IsTeleporting()) && progression.IsAwakened(p);
internal void AfterConfigure(Player p)
{
    if (StateFor(p) != 2) { pendingWave = false; return; }
    var manager = p.GetSEMan();
    if (Active(p, manager) && manager.RemoveStatusEffect(SEMan.s_statusEffectWet, quiet: true))
        pendingWave = true;
}
```

В начале `Apply`, перед `owner = player;`, добавить `if (owner != player) pendingWave = false;`. В `src/Plugin.cs` **сразу после** `pool.Configure(...)` вставить `ward.AfterConfigure(player);`. Это проверка при пересчёте, не опрос каждого кадра; повторный пересчёт на сухом персонаже не даёт волны. Не звать из `AfterConfigure` повторно `Get`/`Recalculate`. `fc --water-ward` → GREEN.

**10 · 5 мин · перехват двух перегрузок.** `tests/WaterWardChecks.cs` в `Run` после открытия `asm` добавить:

```csharp
foreach (var (method, first, hook) in new[] {
    ("Internal_AddStatusEffect", typeof(int), "WetByHash"),
    ("AddStatusEffect", typeof(StatusEffect), "WetByEffect") })
{
    var signature = new[] { first, typeof(bool), typeof(int), typeof(float), typeof(short) };
    var native = typeof(SEMan).GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        null, signature, null);
    check(native?.ReturnType == typeof(StatusEffect), "Ward: native " + method);
    var patch = asm.MainModule.GetType(typeof(TelekinesisAbility).Namespace + "." + hook);
    check(patch != null && patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPatch"
        && a.ConstructorArguments.Count >= 2 && (string)a.ConstructorArguments[1].Value == method)
        && patch.Methods.Any(m => m.Name == "Prefix" && m.ReturnType.FullName == "System.Boolean"
            && m.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference c && c.Name == "Allow")),
        "Ward: installed patch definition " + hook);
}
```

`fc --water-ward` → `FAIL: Ward: installed patch definition WetByHash`. В `src/Abilities/Telekinesis/WaterWard.cs` в класс добавить:

```csharp
internal static bool Allow(SEMan manager, int hash, ref StatusEffect result)
{
    var ward = Current;
    if (hash != SEMan.s_statusEffectWet || ward == null) return true;
    var p = Player.m_localPlayer;
    if (!p || !ReferenceEquals(manager, p.GetSEMan()) || !PlayerAuthority.IsLocalOwner(p)) return true;
    var service = ConcentrationService.Current;
    if (!service || service.Get(p) == null || !ward.Active(p, manager)) return true;
    manager.RemoveStatusEffect(hash, quiet: true);
    ward.pendingWave = true;
    result = null;
    return false;
}
```

`Get` при первом запросе создаёт пул и пересчитывает резерв; отказ при нечитаемом пуле обязателен. `src/Abilities/Telekinesis/WaterWardHooks.cs` — новый файл целиком:

```csharp
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    [HarmonyPatch(typeof(SEMan), "Internal_AddStatusEffect",
        new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) })]
    internal static class WetByHash
    {
        private static bool Prefix(SEMan __instance, int __0, ref StatusEffect __result) =>
            WaterWard.Allow(__instance, __0, ref __result);
    }

    [HarmonyPatch(typeof(SEMan), nameof(SEMan.AddStatusEffect),
        new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) })]
    internal static class WetByEffect
    {
        private static bool Prefix(SEMan __instance, StatusEffect __0, ref StatusEffect __result) =>
            !__0 || WaterWard.Allow(__instance, __0.NameHash(), ref __result);
    }
}
```

`src/Progression/SorceryPlayerHooks.cs:23–28` уже сканирует классы. Не патчить дополнительно `RPC`, `Player.UpdateEnvStatusEffects`, `Character.UpdateWater` и публичный int-вход: иначе можно обойти проверку владения или задвоить событие. `fc --water-ward && fc --concentration` → GREEN. Managed-проверка подтверждает сигнатуры и проводку, не живой detour. Граница: `Suppress Wet applications and clear existing Wet only for funded local owner`.

## 4. Рябь на движущейся модели и водяная пыль

**11 · 4 мин · RED на видеокарте.** Закрыть только проект ассетов, если открыт автором — попросить его освободить проект. `syncmod` → `CopyToUnity: synchronized …`. В `unity/Reddeq-UtilitySorceryAssets/Assets/Editor/SurfaceGlowPreview.cs` после существующей проверки `stronger`, до `var center`, вставить:

```csharp
if (!overlay.HasProperty("_WaveWidth") || !overlay.HasProperty("_WaveY"))
    throw new InvalidOperationException("Ward: missing wave controls");
properties.SetFloat("_WaveWidth", .24f);
properties.SetFloat("_WaveY", -.5f);
var low = Render("ward-low", .22f);
properties.SetFloat("_WaveY", .5f);
var high = Render("ward-high", .22f);
int Blue(Color32[] frame, int y) => frame[y * 256 + 128].b - baseline[y * 256 + 128].b;
if (Blue(low, 85) <= 2 || Blue(high, 171) <= 2 || Math.Abs(Blue(low, 171)) > 1 || Math.Abs(Blue(high, 85)) > 1)
    throw new InvalidOperationException("Ward: band did not travel");
properties.SetFloat("_WaveWidth", 0f);
if (Difference(glow, Render("ward-disabled", .16f)) != 0)
    throw new InvalidOperationException("Ward: default glow changed");
```

`glow -Verify` → ненулевой выход и `Ward: missing wave controls` в `.tools/surfaceglow-render.log`. Если не дошло до этой строки, сначала устранить проблему окружения. Проверяется собранный bundle, не материал открытого проекта.

**12 · 3 мин · GREEN шейдера.** В `unity/Reddeq-UtilitySorceryAssets/Assets/SurfaceGlow/SurfaceGlow.shader` после `_Pulse` в `Properties`:

```hlsl
_WaveY ("Wave height", Float) = 0
_WaveWidth ("Wave half width", Float) = 0
```

В `struct v2f` перед `};` внести `float worldY : TEXCOORD2;`, после объявления `_Pulse` в `CGPROGRAM` — `float _WaveY, _WaveWidth;`, перед `return o;` — `o.worldY = worldPosition.y;`. Заменить `return fixed4` во фрагменте:

```hlsl
float band = _WaveWidth > 0 ? 1 - smoothstep(0, max(.0001, _WaveWidth), abs(i.worldY - _WaveY)) : 1;
return fixed4(_Color.rgb * _Intensity * pulse * (0.8 + 1.2 * rim), _Opacity * (0.4 + 0.6 * rim) * band);
```

Не менять глубину, очередь, смешивание, прежние значения материалов. `glow && syncmod && glow -Verify && fc --surface-glow` → `Surface Glow bundle built successfully.`, `Surface Glow render checks passed.`, GREEN. Посмотреть `.tools/SurfaceGlowPreview/ward-low.png` и `ward-high.png`: одна узкая полоса на разных высотах. Включить в изменения исходник и `assets/vfx/surfaceglow`, не `.tools/`, `Library` или импортированные DLL. Граница: `Add opt-in traveling band to Surface Glow with GPU checks`.

**13 · 5 мин · живой контур без следа.** В `tests/WaterWardChecks.cs` после открытия `asm`:

```csharp
var fx = asm.MainModule.GetType(typeof(SpectralShiftVfx).FullName);
var wave = fx.Methods.SingleOrDefault(m => m.Name == "PlayWetWave");
check(wave != null, "Ward: live wave entry");
var calls = wave.Body.Instructions.Select(i => i.Operand).OfType<Mono.Cecil.MethodReference>().Select(m => m.Name).ToArray();
check(calls.Contains("Collect") && calls.Contains("AttachArrival") && !calls.Contains("Bake") && !calls.Contains("Play"),
    "Ward: live contour only");
```

`fc --water-ward` → `FAIL: Ward: live wave entry`. В `src/Effects/SpectralShiftVfx.cs` изменить условие `Play` на `if (!previous.wetWave && previous.owner == player) previous.ClearArrival();`. Добавить к классу:

```csharp
private bool wetWave;
internal static void PlayWetWave(Player player)
{
    if (!player) return;
    foreach (var old in Active)
        if (old.wetWave && old.owner == player) return;
    var gear = player.GetComponentInChildren<VisEquipment>(true);
    var body = gear ? gear.m_bodyModel : null;
    if (!PlayerVisualCollector.Visible(body) || !body.sharedMesh) return;
    var shader = SurfaceGlowSystem.Current?.RimShader;
    if (!shader) return;
    var sources = new List<Renderer>();
    PlayerVisualCollector.Collect(player, gear, body, sources);
    if (sources.Count == 0) return;
    var root = new GameObject("Water Ward ripple");
    SpectralShiftVfx fx = null;
    bool keep = false;
    try
    {
        fx = root.AddComponent<SpectralShiftVfx>();
        fx.owner = player;
        fx.wetWave = true;
        fx.arrival = CreateTint(shader, new Color(.40f, .80f, 1f));
        if (!fx.arrival.HasProperty("_WaveWidth") || !fx.arrival.HasProperty("_WaveY")) return;
        fx.arrival.SetFloat("_WaveWidth", .24f);
        fx.arrival.SetFloat("_Opacity", .22f);
        fx.started = Time.unscaledTime;
        fx.SetOpacity(0f);
        foreach (var source in sources)
        {
            var mesh = PlayerVisualCollector.SourceMesh(source);
            if (mesh && mesh.subMeshCount > 0) fx.AttachArrival(source, mesh.subMeshCount);
        }
        if (fx.live.Count == 0) return;
        Active.Add(fx);
        keep = true;
    }
    finally { if (!keep) { if (fx) fx.Stop(); else Release(root); } }
}
```

Перед `if (stationary)` в `SetOpacity` добавить ранний выход (у волны нет `departure`):

```csharp
if (wetWave)
{
    arrival.SetFloat("_WaveY", owner.transform.position.y + Mathf.Lerp(-.25f, 2.35f, elapsed / ArrivalDuration));
    return;
}
```

В начале `LateUpdate` добавить `if (wetWave && !owner) { Stop(); return; }`. `stationary` для поля остаётся `false`, используется существующая `ArrivalDuration = .5f`. Оставить имя дочерних оболочек `Shift moving contour`: `src/Effects/PlayerVisualCollector.cs:67` так исключает рекурсивное копирование. Видимость, кости, blend shapes и очистку не дублировать. `fc --water-ward && fc --vertical-shift` → GREEN. Не вызывать `Play` или `BakeDepartureEcho` для поля.

**14 · 4 мин · подключение сигнала.** В `tests/WaterWardChecks.cs` после `var plugin = …`:

```csharp
check(plugin.Methods.Any(m => m.Name == "LateUpdate" && m.Body.Instructions.Any(i =>
    i.Operand is Mono.Cecil.MethodReference c && c.Name == "FlushWave")), "Ward: render request outside SEMan");
var wardType = asm.MainModule.GetType(ward.FullName);
check(wardType.Methods.Any(m => m.Name == "FlushWave" && m.Body.Instructions.Any(i =>
    i.Operand is Mono.Cecil.MethodReference c && c.Name == "PlayWetWave")), "Ward: request reaches contour");
```

`fc --water-ward` → `FAIL: Ward: render request outside SEMan`. В `src/Plugin.cs` рядом с `Update`: `private void LateUpdate() => WaterWard.Current?.FlushWave();`. В `src/Abilities/Telekinesis/WaterWard.cs` добавить `using ReddeqsUtilitySorcery.Effects;` и метод:

```csharp
internal void FlushWave()
{
    if (!pendingWave) return;
    pendingWave = false;
    if (!owner || !Active(owner, owner.GetSEMan()) || ShiftVfxSystem.Headless) return;
    SpectralShiftVfx.PlayWetWave(owner);
}
```

`fc --water-ward && fc --surface-glow` → GREEN. Нет обхода рендереров до проверки `Active` в `PlayWetWave`, нет общей паузы на защиту. Сухой кадр — одна проверка флага. При постоянном дожде следующая попытка после завершения волны начинает новую; попытки во время прохода видны как продолжающаяся рябь, а не очередь вспышек после выхода из воды. Ошибка графики не должна отменять отказ в наложении Wet. Граница: `Render owner-local Water Ward ripple on live equipment`.

### Водяная пыль — обязательная часть каждого прохода

Художественная цель: на переднем крае полосы влага словно ударяется о невидимую поверхность, дробится на мелкие капли и остаётся в воздухе лёгкой взвесью. Сначала короткий разлёт наружу, затем мягкое исчезновение. Не делать кольцо на земле, плотный дым, сверкающие искры, сплошной туман вокруг героя или постоянный след при беге. Никаких изменений освещения, `RenderSettings.fog`, тумана транса, погоды или звука.

**14а · 3 мин · ритм выбросов.** В `tests/WaterWardChecks.cs` после проверки `wave` в `Run`:

```csharp
var burstCount = typeof(SpectralShiftVfx).GetMethod("MistBurstsDue", BindingFlags.NonPublic | BindingFlags.Static);
check(burstCount != null, "Ward: mist follows wave phase");
int Due(float phase) => (int)burstCount.Invoke(null, new object[] { phase });
check(Due(0) == 0 && Due(.19f) == 0 && Due(.20f) == 1 && Due(.44f) == 1
    && Due(.45f) == 2 && Due(.71f) == 2 && Due(.72f) == 3 && Due(1) == 3,
    "Ward: feet, waist, shoulders");
foreach (var phases in new[] { new[] { 0f, .22f, .22f, .46f, .73f, .95f }, new[] { .12f, .83f } })
{
    int sent = 0;
    foreach (var phase in phases) sent += Math.Max(0, Due(phase) - sent);
    check(sent == 3, "Ward: repeated frames and skipped thresholds do not multiply spray");
}
```

`fc --water-ward` → `FAIL: Ward: mist follows wave phase`. В `src/Effects/SpectralShiftVfx.cs` рядом с `wetWave` добавить:

```csharp
private static readonly float[] MistPhases = { .20f, .45f, .72f };
internal static int MistBurstsDue(float phase)
{
    int due = 0;
    while (due < MistPhases.Length && phase >= MistPhases[due]) ++due;
    return due;
}
```

`fc --water-ward` → GREEN. После первого GREEN заменить reflection прямым `int Due(float phase) => SpectralShiftVfx.MistBurstsDue(phase);` и повторить тест. Временная шкала одна с рябью: три выброса на проход, не на каждый вызов Harmony.

**14б · 5 мин · проверить настоящие частицы в Unity до реализации.** `src/Effects/SorceryParticles.cs:52–129` уже создаёт мягкую радиальную текстуру, прозрачный материал с тестом глубины, затухание, ручную эмиссию в мировых координатах и лимит 128. Не менять эту фабрику. В `unity/Reddeq-UtilitySorceryAssets/Assets/Editor/SurfaceGlowPreview.cs` после проверки `ward-disabled` шага 11, до `var center`, вставить проверку с настоящей фабрикой из синхронизированной DLL. Камера уже направлена на начало координат; временно скрыть сферу и вернуть её независимо от результата. В тесте не вызывать `SorceryParticles.Dispose` в Edit Mode: он пользуется отложенным Destroy, поэтому приватные ресурсы фикстуры освободить явно.

```csharp
var emitWard = mod.GetType("ReddeqsUtilitySorcery.Effects.SorceryEffectSystem", true)
    .GetMethod("EmitWardSpray", BindingFlags.NonPublic | BindingFlags.Static);
if (emitWard == null) throw new InvalidOperationException("Ward: missing spray");
var factoryType = mod.GetType("ReddeqsUtilitySorcery.Effects.SorceryParticles", true);
var factory = Activator.CreateInstance(factoryType, BindingFlags.Instance | BindingFlags.NonPublic,
    null, new object[] { null }, null);
var anchor = new GameObject("Ward spray fixture");
target.SetActive(false);
try
{
    var dry = Render("ward-dry", 0);
    var spray = (ParticleSystem)factoryType.GetMethod("Create", BindingFlags.Instance | BindingFlags.NonPublic)
        .Invoke(factory, new object[] { anchor.transform, "Ward spray" });
    if (!spray || spray.main.simulationSpace != ParticleSystemSimulationSpace.World || spray.emission.enabled)
        throw new InvalidOperationException("Ward: emitter must be manual and world-space");
    emitWard.Invoke(null, new object[] { spray, Vector3.zero, 0 });
    spray.Simulate(.05f, false, false, false);
    var sample = new ParticleSystem.Particle[32];
    int n = spray.GetParticles(sample);
    if (n != 10 || sample.Take(n).Count(p => p.startSize > .1f) != 4
        || sample.Take(n).Any(p => Vector3.Dot(p.position, p.velocity) <= 0f))
        throw new InvalidOperationException("Ward: expected six droplets and four outward puffs");
    var visible = Render("ward-spray", 0);
    if (Difference(dry, visible) < 30) throw new InvalidOperationException("Ward: spray invisible");
    anchor.transform.position = Vector3.right * 5f;
    if (Difference(visible, Render("ward-detached", 0)) > 8)
        throw new InvalidOperationException("Ward: spray dragged by emitter");
    spray.Simulate(.30f, false, false, false);
    if (spray.particleCount != 0 || Difference(dry, Render("ward-clear", 0)) != 0)
        throw new InvalidOperationException("Ward: spray did not dissipate");
}
finally
{
    target.SetActive(true);
    UnityEngine.Object.DestroyImmediate(anchor);
    foreach (var field in new[] { "material", "texture" })
        UnityEngine.Object.DestroyImmediate((UnityEngine.Object)factoryType.GetField(field,
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(factory));
}
```

`syncmod && glow -Verify` → `Ward: missing spray` в `.tools/surfaceglow-render.log`. Одна лишь проверка наличия метода не считается проверкой рендера.

**14в · 3 мин · разлёт.** В `src/Effects/SorceryEffectSystem.cs` перед `Shutdown` добавить метод. На выброс — шесть светлых капель и четыре более крупных полупрозрачных пятна. Распределять неравномерно, смещать угол между высотами, не менять случайную последовательность игры. `center` — мировая точка на оси персонажа на высоте фронта волны. Радиусы приближают силуэт, не требуют чтения вершин или физических запросов.

```csharp
internal static void EmitWardSpray(ParticleSystem emitter, Vector3 center, int band)
{
    float radius = band == 0 ? .24f : band == 1 ? .33f : .38f;
    for (int i = 0; i < 10; ++i)
    {
        bool mist = i >= 6;
        float angle = i * 2.40f + band * .85f;
        var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        float jitter = Mathf.Sin(3.7f * i + band);
        var origin = center + outward * (radius + .035f * jitter) + Vector3.up * (.055f * jitter);
        var velocity = outward * (mist ? .58f : 1.25f + .30f * jitter)
            + Vector3.up * (mist ? .32f : .15f + .25f * jitter);
        SorceryParticles.Emit(emitter, origin, velocity,
            new Color(.76f, .91f, 1f, mist ? .18f : .55f),
            mist ? .28f : .16f, mist ? .32f + .05f * jitter : .049f + .01f * jitter);
    }
}
```

`syncmod && glow -Verify` → `Surface Glow render checks passed.` Проверить `.tools/SurfaceGlowPreview/ward-spray.png`, `ward-detached.png`, `ward-clear.png`: видны полупрозрачные брызги, после переноса эмиттера они не смещаются и исчезают без остатка. Этот тест проверяет частицы отдельно; он не доказывает совпадение со снаряжением в игре.

**14г · 4 мин · единственный эмиттер клиента.** В `tests/WaterWardChecks.cs` после объявления `asm` добавить:

```csharp
var systemType = asm.MainModule.GetType(typeof(SorceryEffectSystem).FullName);
bool CallsWard(Mono.Cecil.TypeDefinition type, string from, string to) => type.Methods.Any(m =>
    m.Name == from && m.HasBody && m.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference c && c.Name == to));
check(CallsWard(systemType, "WardSpray", "Create") && CallsWard(systemType, "WardSpray", "EmitWardSpray")
    && CallsWard(systemType, "Shutdown", "Release"), "Ward: reuse client particle pool and release on shutdown");
```

`fc --water-ward` → `FAIL: Ward: reuse client particle pool and release on shutdown`. В `src/Effects/SorceryEffectSystem.cs` рядом с `particles` добавить `private ParticleSystem wardSpray;`, перед `EmitWardSpray`:

```csharp
internal void WardSpray(Vector3 center, int band)
{
    if (particles == null || config == null || config.Particles.Value <= 0f) return;
    if (!wardSpray) wardSpray = particles.Create(transform, "Water Ward spray");
    if (wardSpray) EmitWardSpray(wardSpray, center, band);
}
```

В `Shutdown` непосредственно перед `particles?.Dispose(); particles = null;` вставить:

```csharp
if (wardSpray) particles?.Release(wardSpray);
wardSpray = null;
```

`fc --water-ward` → GREEN. Не прикреплять эмиттер к волне: последним каплям нужно дожить после удаления контура. Один эмиттер на клиент, не на попытку и не на меш. За один проход максимум 30 частиц, последние исчезают примерно к 0,64 с от старта при нормальном ходе времени. Сбой создания эмиттера не отменяет полосу или защиту.

**14д · 4 мин · синхронизация.** В `tests/WaterWardChecks.cs` ниже определений `fx` и `CallsWard` добавить:

```csharp
check(CallsWard(fx, "SetOpacity", "MistBurstsDue") && CallsWard(fx, "SetOpacity", "WardSpray")
    && !CallsWard(wardType, "Allow", "WardSpray"), "Ward: phase-driven spray, not per Wet call");
```

`fc --water-ward` → `FAIL: Ward: phase-driven spray, not per Wet call`. В `src/Effects/SpectralShiftVfx.cs` добавить поле экземпляра `private int sentMist;` и метод `private static float WaveHeight(float phase) => Mathf.Lerp(-.25f, 2.35f, phase);`. В `SetOpacity` заменить только ветку `if (wetWave)` из шага 13:

```csharp
if (wetWave)
{
    float phase = elapsed / ArrivalDuration;
    Vector3 feet = owner.transform.position;
    arrival.SetFloat("_WaveY", feet.y + WaveHeight(phase));
    int due = MistBurstsDue(phase);
    while (sentMist < due)
    {
        int band = sentMist++;
        var effects = SorceryEffectSystem.Current;
        if (effects) effects.WardSpray(feet + Vector3.up * WaveHeight(MistPhases[band]), band);
    }
    return;
}
```

При старте `SetOpacity(0)` ничего не испускает. При пропуске нескольких порогов за кадр каждый срабатывает на своей высоте; после истечения волны не догонять пропуски. Обычный Сдвиг никогда не попадает в эту ветку. `fc --water-ward && fc --vertical-shift && syncmod && glow -Verify && git diff --check` → GREEN, без новых предупреждений. Граница: `Scatter short-lived water spray along the Duck Feather ripple`.

## 5. Финальная проверка

**15 · 4 мин · точное содержимое DLL.** Блок для `tests/WaterWardChecks.cs` ниже вносится один раз на шаге 3, до генерации PNG. Здесь повторно прогнать его уже с итоговым bundle и убедиться, что оба вложения побайтно совпадают с проверенными файлами.

```csharp
var root = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
check(root != null, "Ward: repository root");
foreach (var (resource, file) in new[] {
    ("ReddeqsUtilitySorcery.Assets.surfaceglow", "assets/vfx/surfaceglow"),
    ("ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.water_ward.png", "assets/ui/trance/modifiers/telekinesis/water_ward.png") })
{
    using var stream = typeof(TelekinesisAbility).Assembly.GetManifestResourceStream(resource);
    check(stream != null, "Ward: embedded " + resource);
    using var bytes = new System.IO.MemoryStream();
    stream.CopyTo(bytes);
    check(bytes.ToArray().SequenceEqual(System.IO.File.ReadAllBytes(System.IO.Path.Combine(root.FullName, file))),
        "Ward: exact payload " + resource);
}
```

```bash
fc --water-ward && loc && fc && syncmod && glow -Verify && git diff --check
git status --short
```

Ожидание: `Passed … checks.` полного прогона, 0 ошибок локализации, GPU-проверка пройдена, нет новых предупреждений, лишних файлов или изменения чужих переводов. `fc` без аргументов — один полный прогон перед поставкой, так как изменены Harmony и общий шейдер. Отдельно проверить, что есть `PASS: Ward: exact payload` для обоих ресурсов. Если шаги 4–5 заблокированы текстами, не считать фичу готовой.

**16 · 2 мин · только Test после GREEN.** Сохранить `Build.local.props` без правок. Использовать `build-test.ps1` (не запускает тесты, но вызывает `DeployToTestProfile` и сравнивает SHA-256); отдельно сверить оба перевода:

```bash
pwsh -NoProfile -File build-test.ps1 -TestBepInEx "$BEPINEX_PATH" && \
python3 -B -c 'from pathlib import Path; import os; dst=Path(os.environ["BEPINEX_PATH"])/"plugins/Reddeq-UtilitySorcery/UtilitySorcery"; files=[Path("Translations")/lang/"abilities.json" for lang in ("Russian","English")]; assert all(p.read_bytes()==(dst/p).read_bytes() for p in files); print("Ward RU/EN: identical")'
```

Ожидать `SUCCESS: Test profile updated.` и `Ward RU/EN: identical`. Ошибку копирования не выдавать за ошибку компиляции. Ничего не отправлять в другие профили.

**17 · по 2–5 мин на сценарий · ручная приёмка с разрешения автора.** Проверки D3D11 на сфере не доказывают правильную работу Harmony, живой брони и мультиплеера. Игру автоматически не запускать. Перед испытаниями записать максимум, предыдущие резервы и активные эффекты. Сравнить один и тот же источник с выключенным и включённым полем.

| Действия | Наблюдаемый результат |
|---|---|
| Изучить, открыть Телекинез в трансе, навести и нажать седьмую печать, сменить активный слот, потом снять все назначения | На изученной печати различимы перо и взвесь капель вокруг него в обычном, подсвеченном и включённом состояниях. Окраска соответствует соседним печатям, без рамки, обрезки или заглушки; видна цена 17. Смена активного слота не отключает поле, снятие последнего назначения освобождает резерв. |
| Выделить полю ровно 17, затем оставить меньше предыдущими резервами; вернуть ёмкость, проверить FIFO с подвесками | При 17 защита работает даже на пустой шкале. При нехватке — недоступно, нет частичного резерва или защиты. Нет двойного списания или мгновенного пополнения. |
| Намокнуть, войти под крышу и включить поле; повторить переключение сухим | Старый `Wet` исчезает немедленно с одной волной и брызгами. Сухое включение не создаёт ни волны, ни пыли. Под крышей без новых попыток поле невидимо. |
| Проверить при дневном свете и в сумерках, стоя и на бегу, в лёгкой и тяжёлой броне. Снять проход сбоку и спереди, просмотреть замедленно | От полосы у ног, пояса и плеч отлетают мелкие капли, за ними остаётся едва заметная взвесь. Пыль не приклеивается к герою, не закрывает лицо, не видна через стену и исчезает быстрее секунды после последнего прохода. При необходимости подстроить только радиусы, альфу и размеры в `EmitWardSpray`, затем повторить `syncmod && glow -Verify`. |
| В течение 30 секунд одновременно находиться под дождём и в воде; выйти под крышу, сделать обычный Сдвиг, выйти из мира | В Unity Profiler при доступности — не более одного активного `Water Ward spray` на клиент; нет роста количества эмиттеров и отложенных выбросов. Сдвиг сам не вызывает брызги. На dedicated и у наблюдателя чужой пыли нет. |
| Выйти под дождь, проплыть в воде под дождём 30 секунд, выйти под крышу; выключить и снова войти в воду | Нет иконки/штрафа Wet ни на кадр и спама сообщений. Голубая полоса доходит от ног до головы, не застревает и не накапливается. После последней волны свечение исчезает; после отключения возвращается ванильный Wet. |
| Повернуться, бежать, сменить броню, сделать Сдвиг посреди волны, проверить за стеной и после смерти/релога | Полоса совпадает с видимым телом и бронёй, не просвечивает стену. Не создаёт неподвижный двойник, не стирает Сдвиг. Нет оставшихся оболочек/материалов, старого владельца или повторного резерва. |
| Проверить смолу, мороз и плавание; два клиента с разными переключателями, один хозяин мира и затем dedicated | Смола и прочие статусы не удаляются, нет иммунитета к утоплению. Сухой только оплативший поле, волна видна ему одному; сервер без графики, дополнительных RPC и ошибок. |

## Риски и решения автора

1. **Тексты** — русский вариант утверждён дословно. До поставки подтвердить только английский вариант из шага 5а. Число уже отображается строкой резерва, не дублировать в описании.
2. **Баланс** — постоянный резерв трактуется как фиксированные 17, не базовые 17 со скидкой. Если выбран обычный множитель навыка, убрать исключение в шаге 2, изменить ожидания цены в шагах 1 и 8; один источник значения остаётся `AbilityBalance`.
3. **Частота и видимость** — защита обрабатывает каждую попытку. Отдельные вспышки на каждый физический тик неразличимы и могут заблокировать движение полосы; предложено объединение только пересекающихся волн. Видимость для других клиентов — отдельное сетевое требование, в объём не входит.
4. **Совместимость** — skip до `StatusEffect.Setup` намеренный: не спавнить ванильные эффекты каждый тик. `quiet: true` не гарантирует отсутствия stop-VFX у уже существующего Wet. Другие моды, напрямую меняющие список эффектов или таймер (в том числе refresh уже существующего статуса в `Character.RPC_Damage`), вне гарантии двух входов. Не патчить весь урон ради гипотетического случая. Если обновление Valheim меняет приватную сигнатуру, остановить выпуск и повторить IL-проверку, не переходить на опрос статусов в `Update`.
5. **Графика** — сборка bundle под Windows D3D11/Vulkan не равна проверке на обеих API: `glow -Verify` проверяет D3D11. Если на непрерывном дожде профилировщик показывает заметные выделения при каждом новом проходе, сначала измерить частоту `Collect` и освобождения оболочек; не вводить постоянный кэш экипировки без доказательств. В финальном отчёте раздельно отметить сборку, managed-тесты, GPU, Test и не пройденные живые сценарии.
