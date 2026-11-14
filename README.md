[![Utility Sorcery — ability showcase / демонстрация способностей](https://img.youtube.com/vi/hF8Fx3GL0lE/hqdefault.jpg)](https://youtu.be/hF8Fx3GL0lE)

[![Discord](https://discord.com/api/guilds/1527331110999294033/widget.png?style=banner2)](https://discord.gg/DUbQYMvcnf)

# Utility Sorcery — English

## Early public release — active testing is underway

**Branch dreams: Dreams remains in local testing (mod 0.12.0).** Floors 1–20 now use automatic dungeon/arena/boss progression: wave arenas at 5/15, Eikthyr at 10 and the Elder at 20. Fragments are manual enemy drops inside the dream and enter the permanent balance only after an accepted milestone awakening. Waves, deaths, pickups and inventory remain in the existing server journal. Loot and merchant stock use ten-floor biome tiers, with one rare next-tier roll on an ordinary floor. JSON tables and ordered mod-item patches configure loot, waves and bosses. See [progression, configuration and validation](docs/DREAMS_PROGRESSION.md). Procedural dungeons retain generator 13/14, authored markers, the first-floor campfire and food/weapon guarantees. Native boss combat and multiplayer behavior still require the in-game acceptance checks described there.

**Utility magic for Valheim: teleport with Shift, lift objects with Telekinesis, and develop your abilities by hunting runic creatures.**

Your journey into sorcery begins in the Black Forest. Awaken your power with Sorcery Dust, enter a trance, and choose what to learn next. Shift can take you onto a roof or behind an enemy, while Telekinesis lets you move a log, reposition a ship, or hurl a nearby object.

The current version includes two abilities with separate skills, eight modifiers, a permanent Sorcerer's Mark, two runic creatures, materials for learning magic, and early-game Eitr food. English and Russian are supported.

The mod is in active development. Everything below describes the content currently available; all numbers assume the default settings.

## Getting started

### 1. Awaken your power

Obtain a **Greydwarf Shaman trophy** and turn it into **Sorcery Dust** at a level 1 workbench. Use one portion from your inventory.

The first use permanently awakens your character, unlocking Sorcery Trance, your first ability slot, and the **Sorcerer's Mark**, which grants **20 maximum Concentration and 1/s base regeneration**. You do not need to use the dust again for awakening; keep it for crafting.

### 2. Prepare the material for your first ability

The Runic Deer can be found in the Meadows and Black Forest and drops a **Runic Antler**. The Runic Bear lives in the Black Forest and drops a **Runic Claw**.

At a workbench, combine another portion of Sorcery Dust with an antler to make **Trembling Dust** for Shift, or with a claw to make **Weightless Dust** for Telekinesis. Learning either base ability takes one portion of its corresponding dust.

**Hunting tip:** catch the Runic Deer unaware with a melee weapon strike. Arrows will not help — it uses Shift to evade attacks it sees coming.

### 3. Enter a trance and learn an ability

Sit on the ground or in a chair and press **G**. In Sorcery Trance, select an ability rune and click **Learn**. Keep the required dust in your inventory.

Then click **Assign to slot** and choose the central seal. You start with one unlocked slot.

### 4. Practice and unlock modifiers

Stand up, close the trance, and use your ability. Shift and Telekinesis each have **their own skill from 0 to 100**. Successful use improves these native skills. Their only bonus is up to 20% less Concentration cost, drain and reservation. Range, damage and other approved characteristics grow with separately purchased power levels.

Spend more dust to learn modifiers in the trance. A learned modifier must be **activated separately**; you can also deactivate it there. Keep an eye on your Concentration: passive reserves reduce its available capacity. Vanilla Eitr, food and staves are unchanged.

## Controls

| Action | Default |
| --- | --- |
| Use the selected ability | **G** |
| Enter Sorcery Trance | **G**, while sitting |
| Cycle through occupied ability slots | **H** — if multiple abilities are assigned |
| Capture an object with Telekinesis / release the held object | Tap **G** |
| Move the held object closer / farther away | Mouse wheel |
| Throw the held object | Interaction key, usually **E** |
| Quick Throw, when the modifier is enabled | Hold **G** for at least **0.7 s**, with no object held |
| Suspend a held object / release your aimed suspended object | Hold the ability key for **0.7 s**, with Suspension enabled |
| Close the trance | **Esc** |

The ability and slot-switching keys can be changed in the configuration. With Quick Throw or Suspension enabled, a short press captures/releases an object when you release the key. A short press aimed directly at your suspended object within ordinary Telekinesis range reclaims it into normal holding and frees its reserved Concentration capacity, without refilling the current resource. A long hold prioritizes suspending the held object, then releasing your visible aimed suspension, then Quick Throw. Each hold performs one action.

## Abilities and modifiers

### Shift

Instantly teleports you in the direction you are looking. Land on the ground, a rock, a floor, or a roof — including through an opening such as a window. Solid walls block Shift, and there must be enough space for your character at the destination. If you aim slightly above a roof, the ability searches for a surface below the crosshair.

| Parameter | Skill 0 | Skill 100 |
| --- | --- | --- |
| Maximum range | 5 m | 5 m |
| Concentration cost | 5 | 4 |

This table uses power level 0. Each additional power level adds 0.5 m range and 1 base cost; skill discounts only the cost. Normal Shift has no separate cooldown by default.

**Learning Shift costs 1 Trembling Dust.** Its modifiers also cost Trembling Dust:

| Modifier | Learning cost | Effect |
| --- | --- | --- |
| **Air Shift** | 3 | Allows airborne destinations. Hold Sneak while casting to move straight up by 3 + 0.12 × modifier power metres, ahead of Offensive Shift. Ceilings limit or block ascent; fall damage remains. Without Sneak, surface-first targeting is unchanged. |
| **Offensive Shift** | 5 | Teleports you behind the aimed creature. A successful rear teleport grants +(1 + L)% damage to your next melee attack at modifier power L, for an additional (1 + L) Concentration before the skill discount. The buff lasts 3 seconds and is consumed even on a miss; refreshing it does not stack the bonus. |
| **Active Defensive Shift** | 5 | Replaces the normal dodge with a short teleport of up to 3 m. Base Concentration cost is 5 + L, with 0.01 × L seconds of additional invulnerability. If you lack Concentration, you perform a normal dodge instead. |
| **Passive Defensive Shift** | 5 | Automatically moves you 2–3 m away from an eligible hit if a safe destination is found. Reserves 10 + L Concentration before the skill discount; cooldown is max(0, 30 − 0.2 × L) s. |

Both defensive modifiers work while Shift is assigned to a slot and the modifier is enabled. Shift does not have to be your currently selected ability.

### Telekinesis

Captures a physical object under the crosshair and holds it in front of your character. Move it by looking around, adjust the distance with the mouse wheel, release it, or throw it with the interaction key.

You can control dropped items, fallen logs, carts, and ships. Mass matters: heavy objects, cargo, and passengers make handling harder. Creatures and players cannot be captured directly.

| Parameter | Skill 0 | Skill 100 |
| --- | --- | --- |
| Capture and hold range | 15 m | 15 m |
| Concentration drain at power 0 | 1/s | 0.8/s |
| Ordinary throw at power 0 | 5 | 4 |

Thrown objects can deal collision damage. Using equipment this way wears it down, and part of a stack of consumable items may be lost on impact. PvP and protected-area restrictions apply.

**Learning Telekinesis costs 1 Weightless Dust.** Each of its modifiers costs **5 Weightless Dust**:

| Modifier | Effect |
| --- | --- |
| **Quick Throw** | Holding G selects the nearest suitable visible object within 10 m and launches it toward the crosshair. Includes assistance when aiming at an enemy and a brief trajectory correction. At power 0, cost is 5 Concentration before the skill discount and launch speed is 30 m/s; each additional power level adds 1 to each. Ships and carts cannot be launched this way. |
| **Impulse** | Enhances physical weapon projectiles, such as arrows, bolts, and thrown spears. At power L, speed and direct damage gain (5 + L)%; base Concentration cost is 5 + L per projectile. Magic and area attacks are not enhanced. |
| **Recall** | Automatically returns supported thrown reusable weapons after they land. At power L, reserves 10 + L Concentration before the skill discount and returns at 10 + L m/s. You need room in your inventory to catch the item. |
| **Suspension** | Suspends any object supported by ordinary Telekinesis: dropped items (including stacks), fallen logs, carts and ships. Each follows your character at its captured height and horizontal offset, reserves 20 Concentration before the skill discount and frees ordinary Telekinesis. Power L permits 1 + floor(L / 10) objects, also limited by capacity. |

Suspensions remain active when you select another ability. Turning off the modifier, removing Telekinesis from slots, death, teleportation, ownership loss or leaving the world releases them. If Concentration capacity runs short, the oldest suspensions are released first; other passive reserves have priority. An object outside your current Telekinesis range warns at most once per second and is released after 10 continuous seconds. Suspended drops retain ordinary Telekinesis pickup and stack-merging locks until release. Follow forces preserve native collisions, cargo, water physics and container interaction. Live object and multiplayer acceptance is still required; see [Suspension implementation and checks](docs/TELEKINESIS_SUSPENSION.md).

Impulse and Recall require Telekinesis to be assigned to a slot and the modifier to be enabled. You do not have to keep that slot selected. Recall works with reusable weapons that become world items after a throw; arrows and bolts are not returned to your inventory.

When Quick Throw finds no suitable world object, it can launch one supported unequipped item from the bottom-right main inventory cell. Equipment launched this way can use Recall to return to that cell, or another empty cell, without being equipped. A full inventory leaves the item in the world. Server settings: `[QuickThrow] InventoryFallbackEnabled` and `[Recall] InventoryQuickThrowRecallEnabled`, both enabled by default. See [implementation and compatibility limits](docs/INVENTORY_QUICK_THROW_RECALL.md).

### The Mark, Concentration and level progression

The Sorcerer's Mark stays with an awakened character through death and logout. You do not need to craft it, carry it, or equip it. You can hide its appearance in the trance without losing Concentration, access to magic, or ability effects.

The Mark starts at level 1, with 20 Concentration and 1/s regeneration. Capacity upgrades add 1; regeneration upgrades add 0.05/s. Each purchase increases the single Mark level. Rested doubles regeneration and Resting triples it; only the highest multiplier applies. Holding an object pauses regeneration without an extra recovery delay. Passive protection, Recall and Suspension reserve capacity in that order; freeing a reserve does not refill the resource. US works with zero vanilla Eitr.

Upgrades use Fragments of Arcane Knowledge in the trance. Learned levels and selected power are saved separately; the cheaper power remains available. Abilities and modifiers, including Air Shift, start at learned level and selected power 0, with a fixed maximum of 100. The Mark has no gameplay level cap. The test economy uses configurable temporary prices. Dreams supply gameplay fragments after successful milestone awakening; administrative test grants require DebugMode. Telekinesis range is 15 + 0.2L metres; ordinary reference-mass throw impulse is 18 + L m/s before the unchanged mass response. Maximum holding speed is 10 + 0.05L m/s and maximum control acceleration is 25 + 0.1L m/s² with default base settings; the existing mass response still applies. Holding control remains linear and has no angular-speed parameter. See [formulas, migration and validation](docs/PROGRESSION_ZERO_LEVEL.md).

## Items and recipes

| Item | How to obtain it | Purpose |
| --- | --- | --- |
| **Sorcery Dust** | Workbench lvl. 1: 1 Greydwarf Shaman trophy → 1 portion | Permanent awakening and crafting the two types of learning dust. |
| **Runic Antler** | 1 from a Runic Deer, in addition to its normal drops | Crafting Trembling Dust. |
| **Runic Claw** | 1 from a Runic Bear, in addition to its normal drops | Crafting Weightless Dust. |
| **Trembling Dust** | Workbench lvl. 1: 1 Runic Antler + 1 Sorcery Dust → 1 portion | Learning Shift and its modifiers; cooking. |
| **Weightless Dust** | Workbench lvl. 1: 1 Runic Claw + 1 Sorcery Dust → 1 portion | Learning Telekinesis and its modifiers. |
| **Trembling Neck Tail** | Cauldron lvl. 1: 4 grilled neck tails + 1 Trembling Dust → 4 portions | Food: 35 health, 12 stamina, and 15 Eitr for 20 minutes. |

Trembling Dust and Weightless Dust are spent through the learning menu in the trance. They are not consumed for awakening.

## Runic creatures

### Runic Deer

A rare creature of the Meadows and Black Forest with violet magical effects. When threatened, it uses Shift to escape and avoids damage from ordinary attacks. To obtain its antler, approach unnoticed and land a surprise melee weapon strike before it detects you. An obvious attack still will not hurt it even if it has nowhere to teleport.

The deer uses the normal spawning system: by default, each attempt has a 5% chance, with a 600 s interval and a cap of two nearby Runic Deer. This does not mean that every twentieth ordinary deer becomes runic.

### Runic Bear

A dangerous Black Forest bear variant with a cyan glow. It retains normal bear attacks and can also surround its target with stones before launching them toward the centre of the ring. Telekinetic bindings heavily slow the target during this attack.

By default, 25% of eligible natural bear spawns in the Black Forest are replaced with the runic variant. Defeating one rewards a Runic Claw for developing Telekinesis.

## Installation and multiplayer

Requires **BepInExPack Valheim** and **Jötunn**. The package manifest lists BepInExPack **5.4.2351** and Jötunn **2.30.2** as dependencies.

When installing with a mod manager, dependencies are taken from the manifest. To install manually:

1. Install [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/).
2. Extract the archive's `BepInEx` contents into your game folder, preserving the directory structure.

The mod is required **on the server and for every player**.

## Configuration and support

After the first launch, settings are available in `BepInEx/config/reddeq.utilitysorcery.cfg`. You can change key bindings, ability balance, learning costs, food, creature spawns, audio, and visual effects. Gameplay settings marked as server settings are controlled by the server.

After editing the file, run `sorcery config reload` in the in-game console. Settings that require a restart will be listed in the BepInEx log. Explicit values in an existing configuration may differ from the defaults shown in this README.

Please report bugs in the mod's Discord.

---

# Utility Sorcery — Русский

## Это ранний публичный релиз мода. Идёт активное тестирование

**Прикладное колдовство для Valheim: перемещайтесь Сдвигом, поднимайте предметы силой мысли и развивайте способности через охоту на рунных существ.**

Магия начинается в Чёрном лесу. Пробудите силу с помощью Колдовской пыли, войдите в транс и выберите, чему учиться дальше. Сдвиг поможет забраться на крышу или оказаться за спиной противника, а Телекинез — перенести бревно, сдвинуть корабль или метнуть лежащий рядом предмет.

В текущей версии есть две способности с отдельными навыками, восемь модификаторов, постоянная Метка колдуна, два рунных существа, материалы для изучения магии и ранняя еда с эйтром. Поддерживаются русский и английский языки.

Мод активно развивается. Ниже описан доступный сейчас контент; все числовые значения приведены для настроек по умолчанию.

## Как начать

### 1. Пробудите силу

Добудьте **трофей шамана грейдворфов** и изготовьте из него **Колдовскую пыль** на верстаке первого уровня. Используйте одну порцию из инвентаря.

Первое употребление навсегда пробуждает персонажа: открывает Колдовской транс, первый слот способности и **Метку колдуна**, которая даёт **20 максимальной Концентрации и базовую регенерацию 1/с**. Повторно употреблять пыль не нужно: она ещё пригодится в рецептах.

### 2. Подготовьте материал для первой способности

Рунный олень встречается в Лугах и Чёрном лесу и оставляет **Рунный рог**. Рунный медведь обитает в Чёрном лесу и оставляет **Рунный коготь**.

На верстаке соедините ещё одну порцию Колдовской пыли с рогом, чтобы получить **Дрожащую пыль** для Сдвига, или с когтем — **Невесомую пыль** для Телекинеза. Для изучения самой способности достаточно одной порции соответствующей пыли.

**Совет для охоты:** Рунного оленя нужно застать врасплох ударом оружия ближнего боя. Стрелы не помогут — от заметных атак он защищается Сдвигом.

### 3. Войдите в транс и изучите способность

Сядьте на землю или на стул и нажмите **G**. В Колдовском трансе выберите руну способности и нажмите **«Изучить»**. Нужная пыль должна лежать в инвентаре.

Затем нажмите **«Назначить в слот»** и выберите центральную печать. Изначально открыт один слот.

### 4. Практикуйтесь и открывайте модификаторы

Встаньте, закройте транс и используйте способность. У Сдвига и Телекинеза **свои навыки от 0 до 100**. Они растут от успешного применения и снижают только расход и резервирование Концентрации — до 20%. Дальность, урон и другие утверждённые характеристики развиваются через отдельные уровни мощности.

Новые порции пыли тратятся на изучение модификаторов в трансе. Изученный модификатор нужно **отдельно активировать**; там же его можно выключить. Следите за Концентрацией: пассивные эффекты резервируют её ёмкость. Ванильные эйтр, еда и посохи не меняются.

## Управление

| Действие | По умолчанию |
| --- | --- |
| Использовать выбранную способность | **G** |
| Открыть Колдовской транс | **G**, сидя |
| Переключить заполненный слот способности | **H** — если назначено несколько способностей |
| Захватить предмет Телекинезом / отпустить удерживаемый | Короткое нажатие **G** |
| Приблизить / отдалить удерживаемый предмет | Колесо мыши |
| Метнуть удерживаемый предмет | Клавиша взаимодействия, обычно **E** |
| Быстрый бросок, если модификатор включён | Удерживать **G** не менее **0,7 с**, без захваченного предмета |
| Подвесить удерживаемый объект / снять собственную подвеску под прицелом | Удерживать клавишу способности **0,7 с** при включённой Подвеске |
| Закрыть транс | **Esc** |

Клавиши использования и переключения можно изменить в конфигурации. При включённых Быстром броске или Подвеске короткое нажатие для обычного захвата/отпускания срабатывает после отпускания клавиши. Короткое нажатие при наведении прямо на собственную подвеску в пределах обычной дальности Телекинеза переводит её в обычное удержание и освобождает резерв Концентрации, не пополняя текущий запас. Удержание сначала подвешивает удерживаемый объект, затем снимает собственную видимую подвеску под прицелом, иначе выполняет Быстрый бросок. Одно удержание выполняет одно действие.

## Способности и модификаторы

### Сдвиг

Мгновенная телепортация в направлении взгляда. Можно переместиться на землю, скалу, пол или крышу, в том числе через отверстие вроде окна. Сплошные стены блокируют Сдвиг, а в точке прибытия должно хватать места для персонажа. Если прицел проходит немного выше крыши, способность ищет поверхность под ним.

| Параметр | Навык 0 | Навык 100 |
| --- | --- | --- |
| Максимальная дальность | 5 м | 5 м |
| Расход Концентрации | 5 | 4 |

Таблица соответствует мощности 0. Каждый следующий уровень мощности добавляет 0,5 м дальности и 1 базовой стоимости; навык снижает только стоимость. У обычного Сдвига по умолчанию нет отдельной перезарядки.

**Изучение Сдвига: 1 Дрожащая пыль.** Его модификаторы также изучаются за Дрожащую пыль:

| Модификатор | Стоимость изучения | Что меняется |
| --- | --- | --- |
| **Воздушный сдвиг** | 3 | Разрешает прибыть в воздух. Удержание подкрадывания при применении переносит строго вверх на 3 + 0,12 × мощность модификатора метров с приоритетом над Атакующим сдвигом. Потолки сокращают или блокируют подъём; урон от падения сохраняется. Без подкрадывания прежний приоритет поверхностей не меняется. |
| **Атакующий сдвиг** | 5 | При наведении на существо позволяет переместиться за его спину. При мощности L успешный перенос даёт +(1 + L)% урона следующей атаке ближнего боя за дополнительные (1 + L) Концентрации до скидки навыка. Баф действует 3 секунды и расходуется даже при промахе; повторное применение обновляет его без суммирования. |
| **Активный защитный сдвиг** | 5 | Заменяет обычное уклонение короткой телепортацией до 3 м. Базовая стоимость — 5 + L Концентрации, дополнительная неуязвимость — 0,01 × L с. При нехватке Концентрации остаётся обычное уклонение. |
| **Пассивный защитный сдвиг** | 5 | Автоматически уводит от подходящего удара на 2–3 м, если найдена безопасная точка. Резерв — 10 + L Концентрации до скидки навыка; перезарядка — max(0, 30 − 0,2 × L) с. |

Оба защитных модификатора работают, пока Сдвиг назначен в слот и сам модификатор включён. Выбирать Сдвиг текущей способностью для них не обязательно.

### Телекинез

Захватывает физический объект под прицелом и удерживает его перед персонажем. Перемещайте его взглядом, меняйте расстояние колесом мыши, отпускайте или бросайте клавишей взаимодействия.

Можно управлять выпавшими предметами, поваленными брёвнами, телегами и кораблями. Масса имеет значение: тяжёлый объект, груз и пассажиры затрудняют управление. Существ и игроков напрямую захватить нельзя.

| Параметр | Навык 0 | Навык 100 |
| --- | --- | --- |
| Дальность захвата и удержания | 15 м | 15 м |
| Расход Концентрации при мощности 0 | 1/с | 0,8/с |
| Обычный бросок при мощности 0 | 5 | 4 |

Брошенные объекты могут наносить урон при столкновении. Такое применение снаряжения изнашивает его, а часть стопки расходных предметов может потеряться при попадании. Действуют ограничения PvP и защищённых территорий.

**Изучение Телекинеза: 1 Невесомая пыль.** Каждый его модификатор стоит **5 Невесомой пыли**:

| Модификатор | Что меняется |
| --- | --- |
| **Быстрый бросок** | Удержание G подбирает ближайший подходящий видимый предмет в радиусе 10 м и метает его в направлении прицела. Есть помощь в наведении на противника и короткая коррекция полёта. При мощности 0 стоимость — 5 Концентрации до скидки навыка, скорость — 30 м/с; каждый следующий уровень добавляет по 1 к обоим значениям. Корабли и телеги этим способом не бросаются. |
| **Импульс** | Усиливает физические снаряды оружия: например, стрелы, болты и метательные копья. При мощности L скорость и прямой урон получают +(5 + L)%; базовая стоимость — 5 + L Концентрации за снаряд. Магические и площадные атаки не усиливаются. |
| **Возврат** | Автоматически возвращает поддерживаемое брошенное многоразовое оружие после его приземления. При мощности L резервирует 10 + L Концентрации до скидки навыка; скорость возврата — 10 + L м/с. Для приёма предмета нужно место в инвентаре. |
| **Подвеска** | Подвешивает все объекты обычного Телекинеза: выпавшие предметы (включая стопки), поваленные брёвна, тележки и корабли. Объект следует за персонажем с сохранением установленной высоты и горизонтального смещения, резервирует 20 Концентрации до скидки навыка и освобождает обычный Телекинез. Мощность L допускает 1 + floor(L / 10) объектов в пределах доступной ёмкости. |

Подвески продолжают работать при выборе другой способности. При нехватке ёмкости Концентрации первыми освобождаются старые подвески, а резервы других эффектов имеют приоритет. За пределами текущей дальности Телекинеза общий сигнал звучит не чаще раза в секунду, объект освобождается через 10 непрерывных секунд. Выключение модификатора, снятие способности со слотов, смерть, телепортация, потеря владельца и выход из мира освобождают объекты. Подвешенные предметы сохраняют блокировку подбора и слияния стопок до освобождения. Физика использует штатные столкновения, груз, воду и контейнеры. Игровая и сетевая приёмка ещё требуется: [реализация и проверки Подвески](docs/TELEKINESIS_SUSPENSION.md).

Импульс и Возврат требуют, чтобы Телекинез был назначен в слот, а модификатор включён. Постоянно держать этот слот выбранным не требуется. Возврат работает с многоразовым оружием, которое после броска становится предметом в мире; стрелы и болты обратно в инвентарь не возвращаются.

Если Быстрый бросок не нашёл подходящий объект в мире, он может метнуть одну поддерживаемую неэкипированную вещь из правой нижней ячейки основного инвентаря. Такое снаряжение может вернуться через Возврат в исходную либо другую свободную ячейку без экипировки. При полном инвентаре предмет остаётся в мире. Серверные параметры `[QuickThrow] InventoryFallbackEnabled` и `[Recall] InventoryQuickThrowRecallEnabled` по умолчанию включены. Подробнее — [реализация и ограничения совместимости](docs/INVENTORY_QUICK_THROW_RECALL.md).

### Метка, Концентрация и уровни

Метка колдуна остаётся с пробуждённым персонажем после смерти и перезахода. Её не нужно изготавливать, носить в инвентаре или экипировать. В трансе можно скрыть её отображение — Концентрация, доступ к магии и эффекты способностей сохранятся.

Метка начинает с уровня 1, ёмкости 20 и регенерации 1/с. Улучшение ёмкости даёт +1, регенерации — +0,05/с; каждая покупка повышает один общий уровень Метки. Отдохнувший даёт ×2, Отдыхающий — ×3, применяется только наибольший множитель. Удержание приостанавливает восстановление без дополнительной задержки после завершения. Приоритет резервов: пассивная защита → Возврат → Подвеска. Освобождение ёмкости не пополняет запас. Колдовство US работает при нулевом ванильном эйтре.

Улучшения приобретаются в трансе за Фрагменты тайного знания. Изученный уровень и выбранная мощность сохраняются отдельно, дешёвая мощность остаётся доступной. Способности и модификаторы, включая Воздушный сдвиг, начинают с изученного уровня и мощности 0; фиксированный максимум — 100. У Метки нет игрового потолка. Тестовая экономика использует настраиваемые временные цены. Игровых источников Фрагментов пока нет; тестовая выдача доступна администратору при DebugMode. Дальность Телекинеза — 15 + 0,2L м; импульс обычного броска при опорной массе — 18 + L м/с до прежнего массового коэффициента. При стандартных базовых настройках предельная скорость удержания — 10 + 0,05L м/с, ускорение управления — 25 + 0,1L м/с²; прежний массовый коэффициент сохраняется. Управление удержанием остаётся линейным, параметра угловой скорости нет. См. [формулы, миграцию и проверки](docs/PROGRESSION_ZERO_LEVEL.md).

## Предметы и рецепты

| Предмет | Как получить | Для чего нужен |
| --- | --- | --- |
| **Колдовская пыль** | Верстак ур. 1: 1 трофей шамана грейдворфов → 1 порция | Однократное пробуждение и изготовление двух видов пыли для изучения магии. |
| **Рунный рог** | 1 с Рунного оленя, дополнительно к обычной добыче | Изготовление Дрожащей пыли. |
| **Рунный коготь** | 1 с Рунного медведя, дополнительно к обычной добыче | Изготовление Невесомой пыли. |
| **Дрожащая пыль** | Верстак ур. 1: 1 Рунный рог + 1 Колдовская пыль → 1 порция | Изучение Сдвига и его модификаторов; приготовление еды. |
| **Невесомая пыль** | Верстак ур. 1: 1 Рунный коготь + 1 Колдовская пыль → 1 порция | Изучение Телекинеза и его модификаторов. |
| **Дрожащий хвост никса** | Котёл ур. 1: 4 жареных хвоста никса + 1 Дрожащая пыль → 4 порции | Еда: как жареный хвост никса — 25 здоровья, 8 выносливости, плюс 25 эйтра на 20 минут; лечение 2 HP/10 с, вес 0,5. |

Дрожащая и Невесомая пыль расходуются через меню изучения в трансе. Употреблять их для пробуждения не нужно.

## Рунные существа

### Рунный олень

Редкий обитатель Лугов и Чёрного леса с фиолетовыми магическими эффектами. Чувствуя опасность, перемещается Сдвигом и избегает урона от обычных атак. Чтобы добыть рог, незаметно подойдите и нанесите внезапный удар оружием ближнего боя, пока олень вас не обнаружил. Даже если ему некуда телепортироваться, заметная атака не становится действенной.

Олень появляется через обычную систему спавна: по умолчанию шанс составляет 5% на попытку с интервалом 600 с, с ограничением в два рунных оленя поблизости. Это не означает, что каждый двадцатый обычный олень будет рунным.

### Рунный медведь

Опасная разновидность медведя Чёрного леса с голубым свечением. Сохраняет обычные медвежьи атаки и дополнительно окружает цель камнями, а затем направляет их к центру кольца. Во время приёма цель сильно замедляется телекинетическими оковами.

По умолчанию 25% подходящих естественных появлений медведя в Чёрном лесу заменяются рунной разновидностью. За победу можно получить Рунный коготь для развития Телекинеза.

## Установка и совместная игра

Необходимы **BepInExPack Valheim** и **Jötunn**. В манифесте пакета указаны зависимости BepInExPack **5.4.2351** и Jötunn **2.30.2**.

При установке через менеджер модов зависимости берутся из манифеста. Для ручной установки:

1. Установите [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) и [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/).
2. Распакуйте содержимое `BepInEx` из архива мода в папку игры с сохранением структуры каталогов.

Мод требуется **на сервере и у всех игроков**.

## Настройки и помощь

После первого запуска настройки находятся в `BepInEx/config/reddeq.utilitysorcery.cfg`. Можно изменить клавиши, баланс способностей, стоимость изучения, еду, появление существ, звуки и визуальные эффекты. Игровые значения, помеченные как серверные, задаёт сервер.

После правки файла выполните в игровой консоли `sorcery config reload`. Настройки, требующие перезапуска, будут перечислены в журнале BepInEx. Существующие явно заданные значения конфигурации могут отличаться от значений по умолчанию в этом README.

Обо всех ошибках сообщайте в Discord мода.

## Музыка сновидений

**The Northern Path — Alexander Nakarada — CC BY 4.0**.
[Композиция на CreatorChords](https://creatorchords.com/music/the-northern-path/),
[лицензия Creative Commons Attribution 4.0 International](https://creativecommons.org/licenses/by/4.0/).
Для мода официальный MP3 преобразован в Ogg Vorbis; тихие края обрезаны, громкость воспроизведения снижена на 25%.
Музыка поставляется вместе с модом и не требует интернета во время игры.
