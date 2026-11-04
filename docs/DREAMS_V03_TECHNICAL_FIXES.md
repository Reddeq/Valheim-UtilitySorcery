# Dreams v0.3: технические исправления

Ветка `dreams`, база `6e3838f`, Utility Sorcery 0.11.0. Исправлены технические пути рендеринга, сохранения и очистки. Генерация terrain, распределение декораций, palette, presets, награды, выбор следующего этажа, навыки и Концентрация не изменены. Форматы сохранений и контрольные суммы прежние. Видимые игровые строки не добавлялись.

## Подтверждённые причины

1. BeforeCamera вызывал RestoreCurrent для любой дополнительной камеры, а один camera/frame не учитывал вложенные main callbacks. Это могло завершить внешний render override раньше времени.
2. CacheWeather сравнивал ссылку массива, но не его элементы или cloud renderers. Обновление очищало общий список сохранённых forceRenderingOff, поэтому связывать кэш и активный снимок было небезопасно.
3. Клиентский Store проверял прежний archive, новый archive и его serialized round trip. Серверный AtomicWrite проверял новый journal, его round trip и прежний файл. При одной арене это шесть полных проверок на объединённый checkpoint. Encode/Decode сами геометрию не проверяли; Transaction добавлял сериализацию backup, но не ещё одну Validate.
4. Неуспешная PrepareArena выключала content без Destroy, а завершение Unity coroutine было единственным основанием для выполнения finally. Выключение MonoBehaviour само по себе не являлось явной отменой работы. Catalog.Prepare при ошибке вызывал Dispose и терял Current, затрудняя последующую попытку.

## Render scope

`DreamRenderScope<Camera>` хранит основную камеру, кадр и стек вложенных callbacks. Атмосферу начинает только main camera принятого локального сна. Вложенный рендер той же камеры не перезаписывает первоначальный снимок. Дополнительная камера временно получает исходный графический контекст, сохраняя внешний scope; после её завершения настройки арены возобновляются. Полное закрытие выполняется после внешнего main post callback.

Завершение родителя закрывает также вложенные камеры с потерянным post callback. Потерянный внешний post восстанавливается в следующем кадре: при следующем camera callback, Update контроллера либо перед EnvMan.Update/FixedUpdate. Эти guards проверяют номер кадра и не завершают законный вложенный render того же кадра.

Снимок берётся перед каждым новым внешним scope. RestoreValues восстанавливает fog/mode/density/color, ambient mode/light, reflection intensity, main-camera clear flags/background/far clip, цвет/интенсивность/поворот directional light, все изменяемые shader globals и forceRenderingOff живых Renderer. При исключении во время применения или возобновления вызывается полное восстановление. Force restore идемпотентен.

OnDisable/OnDestroy снимают subscriptions; повторная Prepare сначала освобождает прежний контекст. ResetWorld, BeginReturn и отмена телепортации явно закрывают scope. Обновление локального eligibility прекращает применение после смены run/revision, смерти и переходов. EnvMan weather selection/time/EnvSetup не изменяются.

## Погодный кэш

Проверка IL установленного EnvMan.SetEnv подтвердила: обычный Valheim переключает m_currentEnvObject через SetActive и присваивает m_currentPSystems из EnvSetup.m_psystems при смене ссылки. Cloud renderers обновляются через их materials. Сам этот метод не дополняет иерархии новыми Renderer, однако моды и другие runtime paths могут это делать.

Недорогая проверка перед внешним main render сравнивает EnvMan, environment object, ссылку массива, копию каждого элемента и три cloud renderer references. Уничтоженный ранее кэшированный Renderer также вызывает обновление. Полный GetComponentsInChildren выполняется при обнаруженной смене конфигурации и максимум раз в секунду для выявления добавленных компонентов/дочерних объектов внутри неизменных контейнеров. Полного обхода каждый кадр нет.

`weather` — обновляемый кэш; `renderWeather` и `hidden` — отдельный закреплённый снимок активного scope. CacheWeather их не очищает. Даже при замене контейнера старые живые Renderer сохраняют исходный forceRenderingOff для восстановления. Уничтоженные Renderer пропускаются без обращения к их native properties.

Ограничение: новый Renderer внутри прежней иерархии может обнаруживаться с задержкой до одного интервала опроса при продолжающемся рендеринге. Смена элементов массива/облаков или уничтожение известного Renderer обнаруживается при следующем внешнем scope. Обновление кэша не делается посреди вложенного render.

## Проверка планировки и защита кэша

`ValidateStructure` проверяет schema/kind/generator/preset, размеры, числовые значения, обязательные markers/anchors, bounds, perimeter, atmosphere, ограничение списков и каждый prefab/transform. Она не строит terrain и не создаёт Mesh. Все int seed допустимы, номер этажа должен быть положительным; соответствие seed/floor забегу проверяется отдельно.

`ValidateGeometry` выполняет прежнюю реконструкцию высот, slopes/winding/vertices, площадки, взаимные расстояния, protected approach и размещение декораций. Generate и прямая проверка layout при построении корня по-прежнему проходят полный путь. Алгоритмы и пороги этих проверок не ослаблены.

Регулярные ValidateRun сначала выполняют структурную проверку и вычисляют каноническое полное encoded содержимое layout. Ключ доверия дополнительно включает world, player, run ID, revision и floor. Сравнивается всё содержимое, включая seed, nested lists, атмосферу и геометрию; ссылки объекта или одного seed недостаточно. Новое/изменённое содержимое проходит полную проверку; неуспешная проверка не добавляет запись.

Кэш существует только в памяти процесса, ограничен 64 результатами. Срок доверия — 300 секунд; истёкшие записи удаляются при очередной валидации. ResetWorld очищает кэш. Ни клиент, ни сохранение не передают Validated-флаг. Известная точная копия ранее проверенных данных того же run/revision может повторно использовать результат после Decode; неизвестные данные, другой забег/мир/персонаж/ревизия, истечение срока или рестарт процесса требуют полной проверки. Checksum/envelope проверки и чтение прежнего файла AtomicWrite сохранены.

## Измерения checkpoint

Один и тот же чистый тест выполняет 30 checkpoints: production DreamCodec.Copy, чтение и Validate archive, PrepareArchive (тот же путь, который вызывает Store), serialized round trip, backup серверной Transaction и настоящий AtomicWrite с проверкой старого файла. Одно сохранённое Arena layout не меняется; счётчики снимаются после начальной записи.

| Показатель за 30 checkpoints | До | После |
| --- | ---: | ---: |
| Полные проверки | 180 | 0 |
| Повторно использованные результаты | 0 | 180 |
| Полная проверка, мс | 278,825 | 0 |
| Структурная проверка отдельно, мс | входила в полную | 3,243 |
| Сериализация Encode/Decode, мс | 300,731 | 314,417 |
| AtomicWrite, мс | 485,952 | 324,214 |

Это замеры .NET на этой машине с реальными данными и зависимостями, не Unity FPS. AtomicWrite включает его валидацию, сериализацию и дисковый flush; столбцы времени нельзя суммировать. Замер показывает устранение повторной геометрической работы; сериализация не ускоряется и дополнительно обслуживает content identity. Холодный layout в отдельном тесте вызвал одну полную проверку перед дальнейшим переиспользованием. Сетевая задержка и native Player.Save в этот workload не включены.

`DreamPersistenceMetrics` считает full_checks, reused, full_ms, structure_ms, serialization_ms и save_ms. При существующем `sorcery dream profile` клиентские/серверные checkpoints дополнительно пишут `[DreamCheckpoint] side=client/server ...` в том процессе, где включено профилирование. Это диагностические данные, не новые игровые настройки.

## Ресурсы и отмена подготовки

Корень хранит Coroutine и IEnumerator подготовки. OnDisable и OnDestroy явно вызывают StopCoroutine и Dispose итератора; finally освобождает дочерние этапы. До успешного окончания всех стадий Ready остаётся false.

Неуспешный content выключается и удаляется. Собственный Mesh отсоединяется от MeshCollider/MeshFilter и уничтожается идемпотентным ReleaseResources, который вызывается также из OnDestroy. Общие meshes/materials/templates каталога при удалении одной арены не уничтожаются. Catalog.Prepare при отказе удаляет свои частично созданные ресурсы, сохраняя сам каталог доступным для новой попытки.

Предыдущий этаж включается обратно только если подготовка действительно его скрыла. Перед принятием результата и откатом проверяется, не завершился ли уже более новый floor: устаревшая корутина не перекрывает его старой геометрией. Серверные правила переходов и rollback не менялись.

## Результаты тестов

Release 0.11.0 и полный запуск `build.ps1 -Configuration Release -RunChecks`: **21 659 проверок прошли**, 0 ошибок. Остались два прежних MSB3277 (System.Net.Http и System.IO.Compression); новых C# warnings нет. Локализация RU/EN: по 202 ключа, 0 ошибок/предупреждений.

Автоматически выполнены:

- Производственная state machine: main/post; main/auxiliary/post; auxiliary до main; повторный main; несколько вложенных камер; потерянный дочерний post; принудительное и двойное закрытие; устаревший кадр; callbacks прежней арены.
- Weather stamp: неизменная конфигурация, новый массив, заменённый элемент прежнего массива, удалённый контейнер, заменённые clouds/environment и периодический rescan. IL проверяет независимость кэша от активных renderer snapshots.
- IL проверяет пары подписок/отписок, все категории RestoreValues, hooks завершения, явные StopCoroutine/Dispose/Destroy, освобождение instance Mesh и отсутствие Dispose общего каталога из instance cleanup.
- Холодная и повторная валидация, мутации вложенной геометрии/seed/списков, неизвестная версия/prefab, NaN и повреждённый perimeter, изоляция по всем полям контекста, capacity/expiration/reset и production journal restart recovery.
- Прежние 100 arena seed, dungeon generator 4 и исторические fixtures 1–3, переходы и rollback, временный inventory, навыки, Концентрация, progression, смерть/пробуждение, authority и region allocation.

Использованы реальные assemblies; игровых заглушек нет. State machine tests не выполняют Unity Camera.Render, native Renderer setters, PhysX или GPU. Проверки ресурсов по IL подтверждают подключённые пути очистки, но не являются измерением native memory после уничтожения сцены.

DeployToTestProfile выполнен. DLL сверена с Release по SHA-256: `91FBD43AA0350FDB78D6C612C4C150BB8B8450DBE675B60452C3E04E0044154F`. Все 12 translation JSON сверялись; после финальной пересборки переводов не меняли. Настройки, saves, зависимости и Build.local.props сохранены.

Локальные логи (не в Git): `.tools/dream-fixes-before.log`, `.tools/dream-fixes-after.log`, `.tools/dream-fixes-render.log`, `.tools/dream-fixes-validation.log`, `.tools/dream-fixes-final.log`.

## Обязательная ручная приёмка

Игра и dedicated server в этой работе не запускались. Нужно проверить:

1. Обычный main render, затем reflection/mod camera до main, внутри main и после него. Проверить собственное окружение auxiliary и возобновление тумана main. Повторить с main → auxiliary → main и несколькими уровнями Camera.Render.
2. Пропустить внешний/внутренний post callback тестовым инструментом; вызвать исключение при частично применённых настройках. Проверить восстановление всех RenderSettings, camera/light/shader properties и weather flags, включая следующий кадр и повторный restore.
3. Заменить m_currentPSystems и элемент того же массива, сменить m_currentEnvObject/clouds, добавить Renderer в старый контейнер и уничтожить Renderer во время активного override. Живые ранее скрытые Renderer должны получить прежний forceRenderingOff; новые — обнаружиться в пределах интервала опроса.
4. Arena → Dungeon, Arena → Arena, wake, death, disconnect/world switch, уничтожение/выключение контроллера и корня, отмена телепортации. Не должно оставаться тумана/изменённого света или subscriptions.
5. Прерывать подготовку после Mesh, collider stage, пакета decorations, traversal и регистрации атмосферы. В Unity Profiler проверить отсутствие оставшихся GameObject/Mesh/material, отсутствие Ready, возврат прежней геометрии и одну копию новой арены при повторной попытке. Проверить отказ и последующее успешное Prepare каталога.
6. На двух клиентах и dedicated подтвердить обычные checkpoints/resume/server restart и interrupted-transition rollback; сравнить inventory, навыки и Концентрацию. При включённом профилировании проверить фактические checkpoint counters и frame time.

Известные границы: один основной camera-контекст, синхронный порядок Unity camera callbacks, восстановление пропущенного внешнего post в следующем кадре, ограниченный polling новых внутренних Renderer. Совместимость со сторонними render pipelines/модами, которые сами меняют тот же графический контекст посреди render, без игровой приёмки не заявляется.

## Коммиты

- `4d807aa` — вложенные render scopes, актуальность weather cache, отмена teleport и lifecycle tests.
- `5913b5e` — структурная/полная валидация, scoped content cache, diagnostics и checkpoint benchmark.
- `3d2d678` — явная отмена подготовки, удаление временной геометрии, собственный Mesh и retry каталога.
- `d4b1787` — удаление истёкших результатов и уточнение lifecycle tests.
- Финальный документационный коммит `Document Dreams technical fixes and checkpoint measurements` — этот отчёт и ссылка из Dreams v0.3; hash приведён в ответе.

Merge в main/progression и push не выполнялись.
