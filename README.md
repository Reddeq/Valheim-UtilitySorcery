[![Utility Sorcery — ability showcase / демонстрация способностей](https://img.youtube.com/vi/hF8Fx3GL0lE/hqdefault.jpg)](https://youtu.be/hF8Fx3GL0lE)

[![Discord](https://discord.com/api/guilds/1527331110999294033/widget.png?style=banner2)](https://discord.gg/DUbQYMvcnf)

# Utility Sorcery — English

## Early public release — active testing is underway

**Branch dreams: Dreams remains in local testing (local progression rework).** Floors 1–20 now use automatic dungeon/arena/boss progression: wave arenas at 5/15, Eikthyr at 10 and the Elder at 20. Fragments are manual enemy drops inside the dream and enter the permanent balance only after an accepted milestone awakening. Waves, deaths, pickups and inventory remain in the existing server journal. Loot and merchant stock use ten-floor biome tiers, with one rare next-tier roll on an ordinary floor. JSON tables and ordered mod-item patches configure loot, waves and bosses. See [progression, configuration and validation](docs/DREAMS_PROGRESSION.md). New procedural dungeons use generator 16 with cyclic ten-floor enemy counts; old floors retain their saved generators. Authored markers, the first-floor campfire and food/weapon guarantees remain in use. Native boss combat and multiplayer behavior still require the in-game acceptance checks described there.

**Utility magic for Valheim: teleport with Shift, lift objects with Telekinesis, and develop your abilities by hunting runic creatures.**

Your journey into sorcery begins with a Runic Antler, a weak dream potion and the first confirmed dream entry. Shift can take you onto a roof or behind an enemy, while Telekinesis lets you move a log, reposition a ship, or hurl a nearby object.

The current version includes two abilities with separate skills, eight modifiers, a permanent Sorcerer's Mark, two runic creatures, dream progression materials, and legacy Eitr food retained for save compatibility. English and Russian are supported.

The mod is in active development. Everything below describes the content currently available; all numbers assume the default settings.

## Getting started

### 1. Prepare a weak dream potion

Find a Runic Deer in the Meadows or Black Forest and obtain its guaranteed **Runic Antler**. At a level 1 workbench, turn **1 antler into 4 Trembling Dust**. In your ordinary inventory, combine **1 Trembling Dust + 1 Mushroom + 1 Honey** into a **Weak Dream Potion**; no crafting station is required.

**Hunting tip:** catch the Runic Deer unaware with a melee weapon strike. Its existing Shift evasions are unchanged.

### 2. Enter your first dream

Drink the potion and use a bed. A new dream starts with an empty inventory and no equipment. Your ordinary inventory is kept separately and restored on return; resuming a run restores its saved dream items.

The first server-confirmed entry permanently grants the **Sorcerer's Mark**, **Sorcery Trance**, **Shift**, and one free slot with Shift assigned. The Mark starts with **20 maximum Concentration and 1/s base regeneration**. Trance remains unavailable inside dreams.

### 3. Develop magic and unlock Telekinesis

Collect dream fragments and wake successfully at a completed milestone to credit your permanent balance. In the ordinary world, sit down and press **G** to open Trance. Modifiers cost **1 / 10 / 100 / 1000 fragments** in your chosen order, separately for each ability. Slots two and three cost **111 / 999**; assigning learned abilities is free.

The first confirmed victory over **dream Eikthyr on floor 10** unlocks Telekinesis permanently, without another slot or a native skill reward. Assign it yourself. Later Eikthyr victories in new runs, and every confirmed victory over another configured dream boss, grant exactly **+1 to one eligible native character skill**, capped at 100. Ordinary-world Eikthyr does not grant magic.

### 4. Practice and unlock modifiers

Shift and Telekinesis retain their separate native skills and existing combat balance. Learned modifiers must be activated separately. Permanent ability/modifier levels start at zero and cost the target level in fragments; maximum selected power follows a purchased level, while an intentionally lower selection stays unchanged. Mark capacity and regeneration share a price ladder of **2, 3, 4, …**, without a gameplay level cap.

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

**Shift is granted at the first confirmed dream entry.** Its modifiers cost 1/10/100/1000 fragments in your chosen order:

| Modifier | Learning cost | Effect |
| --- | --- | --- |
| **Air Shift** | by order | Allows airborne destinations. Hold Sneak while casting to move straight up by 3 + 0.12 × modifier power metres, ahead of Offensive Shift. Ceilings limit or block ascent; fall damage remains. Without Sneak, surface-first targeting is unchanged. |
| **Offensive Shift** | by order | Teleports you behind the aimed creature. A successful rear teleport grants +(1 + L)% damage to your next melee attack at modifier power L, for an additional (1 + L) Concentration before the skill discount. The buff lasts 3 seconds and is consumed even on a miss; refreshing it does not stack the bonus. |
| **Active Defensive Shift** | by order | Replaces the normal dodge with a short teleport of up to 3 m. Base Concentration cost is 5 + L, with 0.01 × L seconds of additional invulnerability. If you lack Concentration, you perform a normal dodge instead. |
| **Passive Defensive Shift** | by order | Automatically moves you 2–3 m away from an eligible hit if a safe destination is found. Reserves 10 + L Concentration before the skill discount; cooldown is max(0, 30 − 0.2 × L) s. |

Both defensive modifiers work while Shift is assigned to a slot and the modifier is enabled. Shift does not have to be your currently selected ability.

### Telekinesis

Captures a physical object under the crosshair and holds it in front of your character. Move it by looking around, adjust the distance with the mouse wheel, release it, or throw it with the interaction key.

You can control dropped items, fallen logs, carts, and ships. Mass matters: heavy objects, cargo, and passengers make handling harder. Creatures and players cannot be captured directly.

| Parameter | Skill 0 | Skill 100 |
| --- | --- | --- |
| Capture and hold range | 15 m | 15 m |
| Concentration drain at power 0 | 1/s | 0.8/s |
| Ordinary throw at power 0 | 5 | 4 |

Throws use native weapon damage, 55% native ammunition damage, or capped blunt damage based on unit weight. Each confirmed launch costs one durability or one consumable unit, including misses. Quick Throw launches one unit; ordinary throws move the whole stack. Quick Throw damage scales by 1 + 0.012 × modifier power. PvP and protected-area restrictions apply. See [damage, transactions and balance](docs/TELEKINESIS_THROW_DAMAGE_REWORK.md).

**Telekinesis is granted by the first confirmed dream Eikthyr victory.** Its modifiers cost **1/10/100/1000 fragments** in your chosen order, independently of Shift:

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

Upgrades use Fragments of Arcane Knowledge in the trance. Learned levels and selected power are saved separately; the cheaper power remains available. Abilities and modifiers, including Air Shift, start at learned level and selected power 0, with a fixed maximum of 100. The Mark has no gameplay level cap. Upgrades cost their target level; Mark upgrades use the shared Mark level plus one. Dreams supply gameplay fragments after successful milestone awakening; administrative test grants require DebugMode. Telekinesis range is 15 + 0.2L metres; ordinary reference-mass throw impulse is 18 + L m/s before the unchanged mass response. Maximum holding speed is 10 + 0.05L m/s and maximum control acceleration is 25 + 0.1L m/s² with default base settings; the existing mass response still applies. Holding control remains linear and has no angular-speed parameter. See [formulas, migration and validation](docs/PROGRESSION_ZERO_LEVEL.md).

## Items and recipes

| Item | How to obtain it | Purpose |
| --- | --- | --- |
| **Sorcery Dust** | Legacy item; recipe disabled | Preserved for old saves; cannot awaken magic. |
| **Runic Antler** | 1 from a Runic Deer, in addition to its normal drops | Crafting Trembling Dust. |
| **Runic Claw** | 1–5 from a Runic Bear, in addition to its normal drops | Existing material retained. |
| **Trembling Dust** | Workbench lvl. 1: 1 Runic Antler → 4 portions | Crafting a weak dream potion. |
| **Weak Dream Potion** | Inventory: 1 Trembling Dust + 1 Mushroom + 1 Honey → 1 potion | Enter a dream through the existing bed/status effect. |
| **Weightless Dust** | Legacy item; recipe disabled | Preserved for old saves; cannot teach magic. |
| **Trembling Neck Tail** | Legacy food; recipe disabled | Existing food and configured stats remain loadable. |

Permanent magic purchases use dream fragments. Legacy materials cannot bypass dream progression.

## Runic creatures

### Runic Deer

A rare creature of the Meadows and Black Forest with violet magical effects. When threatened, it uses Shift to escape and avoids damage from ordinary attacks. To obtain its antler, approach unnoticed and land a surprise melee weapon strike before it detects you. An obvious attack still will not hurt it even if it has nowhere to teleport.

The deer uses the normal spawning system: by default, each attempt has a 5% chance, with a 600 s interval and a cap of two nearby Runic Deer. This does not mean that every twentieth ordinary deer becomes runic.

### Runic Bear

A dangerous Black Forest bear variant with a cyan glow. It retains normal bear attacks and can also surround its target with stones before launching them toward the centre of the ring. Telekinetic bindings heavily slow the target during this attack.

By default, 25% of eligible natural bear spawns in the Black Forest are replaced with the runic variant. Defeating one rewards 1–5 Runic Claws for developing Telekinesis.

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

Магия начинается с рунного рога, слабого сонного зелья и первого подтверждённого входа в сон. Сдвиг поможет забраться на крышу или оказаться за спиной противника, а Телекинез — перенести бревно, сдвинуть корабль или метнуть лежащий рядом предмет.

В текущей версии есть две способности с отдельными навыками, восемь модификаторов, постоянная Метка колдуна, два рунных существа, материалы для входа в сон и старая еда с эйтром для совместимости сохранений. Поддерживаются русский и английский языки.

Мод активно развивается. Ниже описан доступный сейчас контент; все числовые значения приведены для настроек по умолчанию.

## Как начать

### 1. Приготовьте слабое сонное зелье

Получите гарантированный **Рунный рог** с Рунного оленя. На верстаке первого уровня превратите **1 рог в 4 Дрожащие пыли**. В обычном инвентаре соедините **1 Дрожащую пыль + 1 гриб + 1 мёд**: получится **Слабое сонное зелье**, станция не нужна.

Выпейте зелье и воспользуйтесь кроватью. Первый подтверждённый сервером вход навсегда открывает Транс, Сдвиг и первый бесплатный слот с назначенным Сдвигом. **Метка колдуна** даёт **20 максимальной Концентрации и базовую регенерацию 1/с**. Колдовская пыль больше не пробуждает магию.

### 2. Пройдите сновидение

Рунный олень встречается в Лугах и Чёрном лесу и оставляет **Рунный рог**. Рунный медведь обитает в Чёрном лесу и оставляет **Рунный коготь**.

Новый сон начинается с пустым инвентарём и без снаряжения. Обычные вещи сохраняются отдельно и восстанавливаются при возвращении. Возобновление забега возвращает сохранённый инвентарь сна. Первая подтверждённая победа над сонным Эйктюром на этаже 10 навсегда открывает Телекинез, без дополнительного слота и уровня обычного навыка. Обычный Эйктюр магию не открывает.

**Совет для охоты:** Рунного оленя нужно застать врасплох ударом оружия ближнего боя. Стрелы не помогут — от заметных атак он защищается Сдвигом.

### 3. Войдите в транс и изучите способность

В обычном мире сядьте и нажмите **G**. Внутри сновидения Транс недоступен. Назначайте уже изученные способности и покупайте модификаторы за фрагменты сна; пыль для изучения больше не используется.

Затем нажмите **«Назначить в слот»** и выберите центральную печать. Изначально открыт один слот.

### 4. Практикуйтесь и открывайте модификаторы

Встаньте, закройте транс и используйте способность. У Сдвига и Телекинеза **свои навыки от 0 до 100**. Они растут от успешного применения и снижают только расход и резервирование Концентрации — до 20%. Дальность, урон и другие утверждённые характеристики развиваются через отдельные уровни мощности.

Фрагменты сна тратятся на изучение модификаторов в трансе. Изученный модификатор нужно **отдельно активировать**; там же его можно выключить. Следите за Концентрацией: пассивные эффекты резервируют её ёмкость. Ванильные эйтр, еда и посохи не меняются.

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

**Сдвиг выдаётся при первом подтверждённом входе в сон.** Модификаторы стоят 1/10/100/1000 фрагментов в выбранном порядке:

| Модификатор | Стоимость изучения | Что меняется |
| --- | --- | --- |
| **Воздушный сдвиг** | по порядку | Разрешает прибыть в воздух. Удержание подкрадывания при применении переносит строго вверх на 3 + 0,12 × мощность модификатора метров с приоритетом над Атакующим сдвигом. Потолки сокращают или блокируют подъём; урон от падения сохраняется. Без подкрадывания прежний приоритет поверхностей не меняется. |
| **Атакующий сдвиг** | по порядку | При наведении на существо позволяет переместиться за его спину. При мощности L успешный перенос даёт +(1 + L)% урона следующей атаке ближнего боя за дополнительные (1 + L) Концентрации до скидки навыка. Баф действует 3 секунды и расходуется даже при промахе; повторное применение обновляет его без суммирования. |
| **Активный защитный сдвиг** | по порядку | Заменяет обычное уклонение короткой телепортацией до 3 м. Базовая стоимость — 5 + L Концентрации, дополнительная неуязвимость — 0,01 × L с. При нехватке Концентрации остаётся обычное уклонение. |
| **Пассивный защитный сдвиг** | по порядку | Автоматически уводит от подходящего удара на 2–3 м, если найдена безопасная точка. Резерв — 10 + L Концентрации до скидки навыка; перезарядка — max(0, 30 − 0,2 × L) с. |

Оба защитных модификатора работают, пока Сдвиг назначен в слот и сам модификатор включён. Выбирать Сдвиг текущей способностью для них не обязательно.

### Телекинез

Захватывает физический объект под прицелом и удерживает его перед персонажем. Перемещайте его взглядом, меняйте расстояние колесом мыши, отпускайте или бросайте клавишей взаимодействия.

Можно управлять выпавшими предметами, поваленными брёвнами, телегами и кораблями. Масса имеет значение: тяжёлый объект, груз и пассажиры затрудняют управление. Существ и игроков напрямую захватить нельзя.

| Параметр | Навык 0 | Навык 100 |
| --- | --- | --- |
| Дальность захвата и удержания | 15 м | 15 м |
| Расход Концентрации при мощности 0 | 1/с | 0,8/с |
| Обычный бросок при мощности 0 | 5 | 4 |

Бросок использует родной урон оружия, 55% родного урона боеприпаса либо ограниченный дробящий урон по массе единицы. Подтверждённый запуск стоит 1 прочности или 1 расходуемый предмет, включая промах. Быстрый бросок запускает одну единицу, обычный — всю стопку. Множитель урона Быстрого броска: 1 + 0,012 × мощность модификатора. Действуют ограничения PvP и защищённых территорий. Подробнее — [урон, транзакции и баланс](docs/TELEKINESIS_THROW_DAMAGE_REWORK.md).

**Телекинез открывается за первого подтверждённого сонного Эйктюра.** Модификаторы стоят **1/10/100/1000 фрагментов** в выбранном порядке, независимо от Сдвига:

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

Улучшения приобретаются в трансе за Фрагменты тайного знания. Изученный уровень и выбранная мощность сохраняются отдельно, дешёвая мощность остаётся доступной. Способности и модификаторы, включая Воздушный сдвиг, начинают с изученного уровня и мощности 0; фиксированный максимум — 100. У Метки нет игрового потолка. Улучшения стоят номер получаемого уровня; улучшения Метки — общий уровень Метки плюс один. Фрагменты собираются во сне и зачисляются при успешном пробуждении; отладочная выдача требует прав администратора и DebugMode. Дальность Телекинеза — 15 + 0,2L м; импульс обычного броска при опорной массе — 18 + L м/с до прежнего массового коэффициента. При стандартных базовых настройках предельная скорость удержания — 10 + 0,05L м/с, ускорение управления — 25 + 0,1L м/с²; прежний массовый коэффициент сохраняется. Управление удержанием остаётся линейным, параметра угловой скорости нет. См. [формулы, миграцию и проверки](docs/PROGRESSION_ZERO_LEVEL.md).

## Предметы и рецепты

| Предмет | Как получить | Для чего нужен |
| --- | --- | --- |
| **Колдовская пыль** | Старый предмет, рецепт отключён | Сохраняется в старых инвентарях, не пробуждает магию. |
| **Рунный рог** | 1 с Рунного оленя, дополнительно к обычной добыче | Изготовление Дрожащей пыли. |
| **Рунный коготь** | 1–5 с Рунного медведя, дополнительно к обычной добыче | Существующий материал сохранён. |
| **Дрожащая пыль** | Верстак ур. 1: 1 Рунный рог → 4 порции | Приготовление слабого сонного зелья. |
| **Слабое сонное зелье** | Инвентарь: 1 Дрожащая пыль + 1 гриб + 1 мёд → 1 зелье | Вход в сон через существующий эффект и кровать. |
| **Невесомая пыль** | Старый предмет, рецепт отключён | Сохраняется в старых инвентарях, не изучает магию. |
| **Дрожащий хвост никса** | Старая еда, рецепт отключён | Предмет и его настроенные пищевые характеристики сохранены. |

Постоянные покупки магии используют фрагменты сна. Модификаторы стоят 1/10/100/1000 по порядку изучения отдельно для каждой способности; слоты 2/3 — 111/999; уровни — номер получаемого уровня. Следующее улучшение вместимости или восстановления Метки стоит общий уровень Метки плюс один. Выбранный максимум мощности следует покупке; намеренно меньшая мощность сохраняется.

## Рунные существа

### Рунный олень

Редкий обитатель Лугов и Чёрного леса с фиолетовыми магическими эффектами. Чувствуя опасность, перемещается Сдвигом и избегает урона от обычных атак. Чтобы добыть рог, незаметно подойдите и нанесите внезапный удар оружием ближнего боя, пока олень вас не обнаружил. Даже если ему некуда телепортироваться, заметная атака не становится действенной.

Олень появляется через обычную систему спавна: по умолчанию шанс составляет 5% на попытку с интервалом 600 с, с ограничением в два рунных оленя поблизости. Это не означает, что каждый двадцатый обычный олень будет рунным.

### Рунный медведь

Опасная разновидность медведя Чёрного леса с голубым свечением. Сохраняет обычные медвежьи атаки и дополнительно окружает цель камнями, а затем направляет их к центру кольца. Во время приёма цель сильно замедляется телекинетическими оковами.

По умолчанию 25% подходящих естественных появлений медведя в Чёрном лесу заменяются рунной разновидностью. За победу можно получить 1–5 Рунных когтей для развития Телекинеза.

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
